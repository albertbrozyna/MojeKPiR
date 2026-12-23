using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Wydruki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Wydruk pisma w jego języku, z wyglądem firmy (kolor, logo, stopka).</summary>
internal sealed class PdfPismaService(IPdfRenderer renderer, PdfFakturyService wspolne, IFirmaRepository firmy, ITranslator translator)
{
    public async Task<PlikPdfDto> GenerujAsync(PismoWindykacyjne p, CancellationToken ct)
    {
        var wyglad = await wspolne.WygladAsync(ct).ConfigureAwait(false);
        var t = translator.ForLanguage(p.Jezyk);
        var firma = await firmy.GetAsync(ct).ConfigureAwait(false);
        var wierzyciel = firma is null ? null : FakturySupport.Sprzedawca(FirmaProfilDto.Z(firma));
        var rachunek = await wspolne.RachunekAsync(p.Waluta, ct).ConfigureAwait(false);
        var logo = wyglad.LogoZalacznikId is { } l && await wspolne.LogoAsync(l, ct).ConfigureAwait(false) is { IsSuccess: true } plik ? plik.Value : null;
        string Kwota(decimal k) => $"{k.ToString("N2", t.Culture)} {p.Waluta}";

        List<BlokWydruku> bloki =
        [
            new BlokNaglowka($"{t.T($"windykacja.rodzaj.{p.Rodzaj}")} {p.Numer}", p.Anulowane ? t.T("windykacja.wydruk.anulowane") : null, logo),
            new BlokPol([new(t.T("windykacja.pole.data_wystawienia"), Data(p.DataWystawienia)), new(t.T("windykacja.pole.termin_zaplaty"), Data(p.TerminZaplaty), true)]),
            new BlokKolumn(
            [
                new(t.T("windykacja.wydruk.wierzyciel"), Linie(wierzyciel?.Nazwa ?? firma?.NazwaPelna, wierzyciel?.AdresL1, wierzyciel?.AdresL2, Nip(firma?.Nip))),
                new(t.T("windykacja.wydruk.dluznik"), Linie([p.DluznikNazwa, .. (p.DluznikAdres ?? string.Empty).Split('\n'), Nip(p.DluznikNip)])),
            ]),
            new BlokTekstu(null, p.Tresc),
            new BlokTabeli(
                t.T("windykacja.wydruk.naleznosci"),
                [
                    new(t.T("rozrachunek.pole.numer"), 2f), new(t.T("rozrachunek.pole.data_dokumentu"), 1.3f), new(t.T("rozrachunek.pole.termin"), 1.3f),
                    new(t.T("rozrachunek.pole.kwota"), 1.4f, true), new(t.T("windykacja.pole.zaleglosc"), 1.4f, true),
                ],
                [.. p.Pozycje.Select(x => (IReadOnlyList<string>)[x.Numer, Data(x.DataDokumentu), Data(x.Termin), Kwota(x.Kwota), Kwota(x.Saldo)])]),
        ];
        if (p.Pozycje.Any(x => x.Okresy.Count > 0))
        {
            bloki.Add(new BlokTabeli(
                t.T("windykacja.wydruk.odsetki"),
                [
                    new(t.T("rozrachunek.pole.numer"), 2f), new(t.T("windykacja.wydruk.okres"), 2.2f), new(t.T("windykacja.wydruk.dni"), 0.7f, true), new(t.T("windykacja.pole.zaleglosc"), 1.4f, true),
                    new(t.T("windykacja.wydruk.stopa"), 1f, true), new(t.T("windykacja.pole.odsetki"), 1.3f, true),
                ],
                [
                    .. p.Pozycje.SelectMany(x => x.Okresy.Select(o => (IReadOnlyList<string>)
                        [x.Numer, $"{Data(o.Od)} – {Data(o.Do)}", o.Dni.ToString(CultureInfo.InvariantCulture), Kwota(o.Zaleglosc), o.Procent.ToString("0.##", t.Culture) + "%", Kwota(o.Odsetki)])),
                ]));
        }

        if (p.Pozycje.Any(x => x.Rekompensata is not null))
        {
            bloki.Add(new BlokTabeli(
                t.T("windykacja.wydruk.rekompensata"),
                [
                    new(t.T("rozrachunek.pole.numer"), 2f), new("EUR", 1f, true), new(t.T("windykacja.wydruk.kurs"), 1f, true), new(t.T("roznica_kursowa.pole.tabela_nbp"), 2f),
                    new(t.T("rozrachunek.pole.kwota"), 1.3f, true),
                ],
                [
                    .. p.Pozycje.Where(x => x.Rekompensata is not null).Select(x => (IReadOnlyList<string>)
                        [x.Numer, x.Rekompensata!.Euro.ToString("N2", t.Culture), x.Rekompensata.Kurs.ToString("0.0000##", t.Culture), $"{x.Rekompensata.TabelaNbp} ({Data(x.Rekompensata.DataTabeli)})", Kwota(x.Rekompensata.Kwota)]),
                ]));
        }

        List<PoleWydruku> sumy = [];
        if (!p.NaliczaObciazenie)
        {
            sumy.Add(new(t.T("windykacja.pole.zaleglosc"), Kwota(p.Zaleglosc)));
        }

        sumy.AddRange(new[] { ("windykacja.pole.odsetki", p.Odsetki), ("windykacja.pole.rekompensata", p.Rekompensata) }.Where(x => x.Item2 != 0m).Select(x => new PoleWydruku(t.T(x.Item1), Kwota(x.Item2))));
        sumy.Add(new(t.T("windykacja.pole.razem"), Kwota(p.Razem), true));
        if (rachunek is not null)
        {
            sumy.Add(new(t.T("windykacja.wydruk.rachunek"), $"{rachunek.Iban} {rachunek.NazwaBanku}".Trim()));
        }

        sumy.Add(new(t.T("windykacja.wydruk.tytul_przelewu"), p.Numer));
        bloki.Add(new BlokPol(sumy));
        var stopka = string.IsNullOrWhiteSpace(wyglad.Stopka) ? null : t.Label(wyglad.Stopka);
        var wydruk = new Wydruk(
            p.Numer, t.Language, wyglad.Kolor ?? Wydruk.KolorDomyslny, p.UtworzonoO, bloki, stopka, t.T("wydruk.strona"));
        return new PlikPdfDto(renderer.Renderuj(wydruk), new string([.. p.Numer.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]) + ".pdf");

        string? Nip(string? nip) => nip is null ? null : $"{t.T("windykacja.wydruk.nip")} {nip}";
    }

    private static string Data(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string> Linie(params string?[] linie) => [.. linie.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!)];
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record PobierzPdfPisma(Guid Id) : IQuery<PlikPdfDto>, ITenantScoped;

internal sealed class PobierzPdfPismaHandler(IWindykacjaRepository pisma, PdfPismaService pdf) : IRequestHandler<PobierzPdfPisma, Result<PlikPdfDto>>
{
    public async Task<Result<PlikPdfDto>> Handle(PobierzPdfPisma request, CancellationToken cancellationToken) =>
        await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? await pdf.GenerujAsync(p, cancellationToken).ConfigureAwait(false)
            : WindykacjaSupport.NieIstnieje;
}

/// <summary>Wartości początkowe wiadomości: adres z kartoteki, temat i treść w języku pisma.</summary>
[RequiresPermission("windykacja.edycja")]
public sealed record PropozycjaWysylkiPisma(Guid Id) : IQuery<WysylkaFakturyDane>, ITenantScoped;

internal sealed class PropozycjaWysylkiPismaHandler(IWindykacjaRepository pisma, IKontrahentRepository kontrahenci, IFirmaRepository firmy, ITranslator translator)
    : IRequestHandler<PropozycjaWysylkiPisma, Result<WysylkaFakturyDane>>
{
    public async Task<Result<WysylkaFakturyDane>> Handle(PropozycjaWysylkiPisma request, CancellationToken cancellationToken)
    {
        if (await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return WindykacjaSupport.NieIstnieje;
        }

        var t = translator.ForLanguage(p.Jezyk);
        var kontrahent = p.KontrahentId is { } k ? await kontrahenci.GetAsync(new KontrahentId(k), cancellationToken).ConfigureAwait(false) : null;
        var firma = (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NazwaPelna;
        var nazwa = t.T($"windykacja.rodzaj.{p.Rodzaj}");
        return new WysylkaFakturyDane(
            kontrahent?.Email, t.T("windykacja.email.temat", nazwa, p.Numer),
            t.T(
                "windykacja.email.tresc", nazwa, p.Numer, $"{p.Razem.ToString("N2", t.Culture)} {p.Waluta}", p.TerminZaplaty.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), firma),
            p.Jezyk);
    }
}

[RequiresPermission("windykacja.edycja")]
public sealed record WyslijPismo(Guid Id, WysylkaFakturyDane Dane) : ICommand<IReadOnlyList<WysylkaFakturyDto>>, ITenantScoped, IAuditSubject, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => WindykacjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class WyslijPismoValidator() : WysylkaDaneValidator<WyslijPismo>(x => x.Dane);

internal sealed class WyslijPismoHandler(IWindykacjaRepository pisma, IEmailSender poczta, ITranslator translator, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<WyslijPismo, Result<IReadOnlyList<WysylkaFakturyDto>>>
{
    public async Task<Result<IReadOnlyList<WysylkaFakturyDto>>> Handle(WyslijPismo request, CancellationToken cancellationToken)
    {
        if (await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return WindykacjaSupport.NieIstnieje;
        }

        if (!poczta.IsConfigured)
        {
            return WysylkaSupport.Nieskonfigurowana;
        }

        var wynik = new List<WysylkaFakturyDto>();
        foreach (var adres in WysylkaSupport.Adresy(request.Dane.Adresy))
        {
            var w = WysylkaPisma.Zlec(new WysylkaPismaId(ids.NewId()), p, adres, request.Dane.Temat!.Trim(), request.Dane.Tresc!.Trim(), time.GetUtcNow());
            if (w.IsFailure)
            {
                return w.Error;
            }

            pisma.Add(w.Value);
            wynik.Add(Dto(w.Value, p, translator));
        }

        return wynik;
    }

    internal static WysylkaFakturyDto Dto(WysylkaPisma w, PismoWindykacyjne p, ITranslator t) =>
        new(w.Id.Value, w.Adres, w.Temat, p.Jezyk, w.Status.ToString(), w.ZleconoO, w.ZakonczonoO, w.KodBledu is { } kod ? t.T(kod) : null);
}

[RequiresPermission("rozrachunki.odczyt")]
public sealed record WysylkiPisma(Guid Id) : IQuery<IReadOnlyList<WysylkaFakturyDto>>, ITenantScoped;

internal sealed class WysylkiPismaHandler(IWindykacjaRepository pisma, ITranslator translator) : IRequestHandler<WysylkiPisma, Result<IReadOnlyList<WysylkaFakturyDto>>>
{
    private const int Limit = 100;

    public async Task<Result<IReadOnlyList<WysylkaFakturyDto>>> Handle(WysylkiPisma request, CancellationToken cancellationToken) =>
        await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? Result<IReadOnlyList<WysylkaFakturyDto>>.Success(
                [.. (await pisma.WysylkiAsync(p.Id, Limit, cancellationToken).ConfigureAwait(false)).Select(w => WyslijPismoHandler.Dto(w, p, translator))])
            : WindykacjaSupport.NieIstnieje;
}

/// <summary>Wysyła zleconą wiadomość — zasady ponawiania jak w <see cref="WysylkaFakturyHandler"/>.</summary>
internal sealed partial class WysylkaPismaHandler(
    ITenantContext tenant, IWindykacjaRepository pisma, IFirmaRepository firmy, PdfPismaService pdf, IEmailSender poczta, TimeProvider time, ILogger<WysylkaPismaHandler> logger)
    : IEventHandler<WysylkaPismaZlecona>
{
    public async Task Handle(WysylkaPismaZlecona domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await pisma.WysylkaAsync(new WysylkaPismaId(domainEvent.WysylkaId), cancellationToken).ConfigureAwait(false) is not { Status: StatusWysylki.Oczekuje } w)
        {
            return;
        }

        if (!poczta.IsConfigured)
        {
            w.Zakoncz(WysylkaSupport.Nieskonfigurowana.Code, time.GetUtcNow());
            return;
        }

        var p = await pisma.PismoAsync(w.PismoId, cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Wysyłka wskazuje pismo, którego nie ma.");
        if (p.Anulowane)
        {
            w.Zakoncz("windykacja.anulowane", time.GetUtcNow());
            return;
        }

        var plik = await pdf.GenerujAsync(p, cancellationToken).ConfigureAwait(false);
        try
        {
            await poczta.SendAsync(
                new EmailMessage(w.Adres, w.Temat, w.Tresc)
                {
                    ReplyTo = (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Email,
                    Attachments = [new EmailAttachment(plik.NazwaPliku, "application/pdf", plik.Tresc)],
                },
                cancellationToken).ConfigureAwait(false);
            w.Zakoncz(null, time.GetUtcNow());
        }
        catch (Exception ex) when (ex is not OperationCanceledException && time.GetUtcNow() - w.ZleconoO >= WysylkaFakturyHandler.CzasPonawiania)
        {
            LogNieudana(ex.GetType().Name, w.Id.Value.ToString("D", CultureInfo.InvariantCulture));
            w.Zakoncz("faktura.wysylka_blad", time.GetUtcNow());
        }
    }

    // Bez treści wyjątku: odpowiedź serwera poczty zwykle zawiera adres odbiorcy.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Wysyłka pisma {WysylkaId} nie powiodła się ({Blad}).")]
    private partial void LogNieudana(string blad, string wysylkaId);
}
