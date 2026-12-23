using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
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
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>
/// Rodzaj pisma do dłużnika — rejestr (także z pluginu). Nazwa: <c>windykacja.rodzaj.&lt;kod&gt;</c>, treść początkowa: <c>windykacja.tresc.&lt;kod&gt;</c>.
/// <see cref="NaliczaObciazenie"/> — pismo tworzy nowy dług (odsetki i rekompensata) zamiast przypominać o zaległości.
/// </summary>
public sealed record RodzajPisma(string Kod, string TypDokumentu, bool NaliczaObciazenie, int Kolejnosc);

/// <summary>Typ dokumentu do numeracji pism; serię numeracji zakłada użytkownik.</summary>
internal abstract class PismoTypDokumentu(string kod) : IDocumentTypeDefinition
{
    public const string Agregatem = "PismoWindykacyjne";

    public string Kod => kod;

    public string NazwaKlucz => $"dokument.typ.{kod}";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => Agregatem;

    public bool CzyKsef => false;

    public bool CzyKsiegowany => false;
}

internal sealed class NotaOdsetkowaTypDokumentu() : PismoTypDokumentu(KodTypu)
{
    public const string KodTypu = "NO";
}

internal sealed class WezwanieTypDokumentu() : PismoTypDokumentu(KodTypu)
{
    public const string KodTypu = "WZ";
}

/// <summary>
/// Dane pisma. Bez <see cref="RodzajOdsetek"/> program wybiera go sam: kontrahent z NIP — transakcja handlowa, bez NIP — odsetki ustawowe; <c>brak</c> — bez odsetek.
/// </summary>
public sealed record PismoDane(
    string? Rodzaj, IReadOnlyList<Guid>? Rozrachunki, string? RodzajOdsetek, bool Rekompensata, DateOnly? TerminZaplaty, string? Jezyk, string? Tresc);

public sealed record OkresOdsetekDto(DateOnly Od, DateOnly Do, int Dni, decimal Zaleglosc, decimal Procent, decimal Odsetki);

public sealed record RekompensataDto(decimal Euro, decimal Kurs, string TabelaNbp, DateOnly DataTabeli, decimal Kwota);

public sealed record PozycjaPismaDto(
    Guid RozrachunekId, string Numer, DateOnly DataDokumentu, DateOnly Termin, decimal Kwota, decimal Saldo, decimal Odsetki, IReadOnlyList<OkresOdsetekDto> Okresy, RekompensataDto? Rekompensata)
{
    internal static PozycjaPismaDto Z(PozycjaPisma p) => new(
        p.RozrachunekId, p.Numer, p.DataDokumentu, p.Termin, p.Kwota, p.Saldo, p.Odsetki,
        [.. p.Okresy.Select(o => new OkresOdsetekDto(o.Od, o.Do, o.Dni, o.Zaleglosc, o.Procent, o.Odsetki))],
        p.Rekompensata is { } r ? new RekompensataDto(r.Euro, r.Kurs, r.TabelaNbp, r.DataTabeli, r.Kwota) : null);
}

public sealed record PismoDto(
    Guid Id, string Rodzaj, string Numer, KontrahentRozrachunkuDto Dluznik, string? DluznikAdres, DateOnly DataWystawienia, DateOnly TerminZaplaty, string Waluta, string? RodzajOdsetek, string Jezyk,
    string Tresc, decimal Zaleglosc, decimal Odsetki, decimal Rekompensata, decimal Razem, bool Anulowane, string? PowodAnulowania, DateTimeOffset UtworzonoO, IReadOnlyList<PozycjaPismaDto> Pozycje)
{
    internal static PismoDto Z(PismoWindykacyjne p) => new(
        p.Id.Value, p.Rodzaj, p.Numer, new KontrahentRozrachunkuDto(p.KontrahentId, p.DluznikNazwa, p.DluznikNip), p.DluznikAdres, p.DataWystawienia, p.TerminZaplaty, p.Waluta, p.RodzajOdsetek,
        p.Jezyk, p.Tresc, p.Zaleglosc, p.Odsetki, p.Rekompensata, p.Razem, p.Anulowane, p.PowodAnulowania, p.UtworzonoO, [.. p.Pozycje.Select(PozycjaPismaDto.Z)]);
}

public sealed record KryteriaPism(string? Fraza, string? Rodzaj, Guid? KontrahentId, bool? Anulowane, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

public interface IWindykacjaRepository
{
    void Add(PismoWindykacyjne pismo);

    void Add(WysylkaPisma wysylka);

    Task<PismoWindykacyjne?> PismoAsync(PismoWindykacyjneId id, CancellationToken cancellationToken);

    /// <summary>Obowiązujące noty kontrahenta (z kartoteki albo o tej samej nazwie).</summary>
    Task<IReadOnlyList<PismoWindykacyjne>> NotyAsync(Guid? kontrahentId, string? nazwa, CancellationToken cancellationToken);

    Task<IReadOnlyList<PismoWindykacyjne>> SzukajAsync(KryteriaPism kryteria, CancellationToken cancellationToken);

    Task<WysylkaPisma?> WysylkaAsync(WysylkaPismaId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WysylkaPisma>> WysylkiAsync(PismoWindykacyjneId pismo, int limit, CancellationToken cancellationToken);
}

public static class WindykacjaSupport
{
    public const string TypZasobu = "pismo-windykacyjne";
    public static readonly Error NieIstnieje = Error.NotFound("windykacja.nie_istnieje", "Pismo nie istnieje.");
}

public sealed class PismoDaneValidator : AbstractValidator<PismoDane>
{
    public PismoDaneValidator()
    {
        RuleFor(x => x.Rozrachunki).NotEmpty().Must(r => r is null || r.Count <= PismoWindykacyjne.MaksymalnieNaleznosci);
        RuleFor(x => x.Tresc).MaximumLength(PismoWindykacyjne.MaksymalnaDlugoscTresci);
        RuleFor(x => x.Jezyk).MaximumLength(16);
    }
}

/// <summary>Składa pismo z danych użytkownika — wspólne dla podglądu i wystawienia, więc kwoty są zawsze takie same.</summary>
internal sealed class SkladaniePism(
    IRozrachunkiRepository rozrachunki, IWindykacjaRepository pisma, IKontrahentRepository kontrahenci, IFirmaRepository firmy, NaliczanieWindykacji naliczanie, IEnumerable<RodzajPisma> rodzaje,
    IEnumerable<RodzajOdsetek> odsetki, PdfFakturyService pdf, ITranslator translator, IBusinessCalendar kalendarz)
{
    private const int DomyslnyTerminDni = 7;

    public RodzajPisma? Rodzaj(string? kod) => rodzaje.FirstOrDefault(r => r.Kod == kod);

    public async Task<Result<DanePisma>> ZlozAsync(PismoDane d, string numer, CancellationToken ct)
    {
        if (Rodzaj(d.Rodzaj) is not { } rodzaj)
        {
            return Pole("rodzaj", "Nieznany rodzaj pisma.");
        }

        var dzis = kalendarz.Today();
        var ids = d.Rozrachunki!.Distinct().ToList();
        var naleznosci = (await rozrachunki.RozrachunkiAsync([.. ids.Select(i => new RozrachunekId(i))], ct).ConfigureAwait(false)).OrderBy(r => r.Termin).ThenBy(r => r.Numer, StringComparer.Ordinal).ToList();
        if (naleznosci.Count != ids.Count)
        {
            return RozrachunkiSupport.NieIstnieje;
        }

        var pierwsza = naleznosci[0];
        if (naleznosci.Exists(r => r.Rodzaj != RodzajRozrachunku.Naleznosc || r.Anulowany || r.Termin is not { } t || t >= dzis || (r.Saldo <= 0m && !rodzaj.NaliczaObciazenie)))
        {
            return Pole("rozrachunki", "Wskaż należności po terminie.");
        }

        if (naleznosci.Exists(r => r.KontrahentId != pierwsza.KontrahentId || (r.KontrahentId is null && r.KontrahentNazwa != pierwsza.KontrahentNazwa) || r.Waluta != pierwsza.Waluta))
        {
            return Pole("rozrachunki", "Jedno pismo obejmuje należności jednego kontrahenta w jednej walucie.");
        }

        if (FakturySupport.Sprzedawca(await firmy.GetAsync(ct).ConfigureAwait(false) is { } firma ? FirmaProfilDto.Z(firma) : null) is not { } wierzyciel)
        {
            return Error.BusinessRule("windykacja.brak_danych_firmy", "Uzupełnij nazwę i adres firmy — bez nich pismo nie ma wierzyciela.");
        }

        var stopa = StopaDla(d.RodzajOdsetek, pierwsza);
        if (stopa.IsFailure)
        {
            return stopa.Error;
        }

        var wyglad = await pdf.WygladAsync(ct).ConfigureAwait(false);
        if (d.Jezyk is { Length: > 0 } && !pdf.JezykObslugiwany(d.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        var jezyk = pdf.Jezyk(d.Jezyk, wyglad);
        var noty = await pisma.NotyAsync(pierwsza.KontrahentId, pierwsza.KontrahentNazwa, ct).ConfigureAwait(false);
        var pozycje = await naliczanie.PozycjeAsync(naleznosci, noty, stopa.Value.Rodzaj, d.Rekompensata, dzis, ct).ConfigureAwait(false);
        if (pozycje.IsFailure)
        {
            return pozycje.Error;
        }

        var adres = pierwsza.KontrahentId is { } k ? (await kontrahenci.GetAsync(new KontrahentId(k), ct).ConfigureAwait(false))?.Adres : null;
        return new DanePisma(
            rodzaj.Kod, rodzaj.NaliczaObciazenie, numer, new StronaPisma(wierzyciel.Nazwa, wierzyciel.Nip, Adres(wierzyciel.AdresL1, wierzyciel.AdresL2)), pierwsza.KontrahentId, pierwsza.KontrahentNazwa ?? string.Empty, pierwsza.KontrahentNip,
            adres is null
                ? null
                : Adres(FakturySupport.Adres1(adres.Ulica, adres.NrBudynku, adres.NrLokalu, adres.Miejscowosc), FakturySupport.Adres2(adres.KodPocztowy, adres.Miejscowosc)),
            dzis, d.TerminZaplaty ?? dzis.AddDays(DomyslnyTerminDni), pierwsza.Waluta, stopa.Value.Rodzaj?.Kod,
            string.IsNullOrWhiteSpace(d.Tresc) ? translator.ForLanguage(jezyk).T($"windykacja.tresc.{rodzaj.Kod}") : d.Tresc, jezyk, pozycje.Value);
    }

    private Result<(RodzajOdsetek? Rodzaj, bool _)> StopaDla(string? kod, Rozrachunek r)
    {
        if (kod == RodzajOdsetek.Brak)
        {
            return (null, false);
        }

        if (r.Waluta != Faktura.WalutaKrajowa)
        {
            // Stopy ustawowe dotyczą złotych; odsetki w innej walucie wynikają z umowy albo obcego prawa.
            return string.IsNullOrEmpty(kod) ? (null, false) : Pole("rodzajOdsetek", "Odsetki ustawowe program liczy tylko dla złotych.");
        }

        var szukany = string.IsNullOrEmpty(kod) ? r.KontrahentNip is null ? RodzajOdsetek.Ustawowe : RodzajOdsetek.Handlowe : kod;
        return odsetki.FirstOrDefault(o => o.Kod == szukany) is { } znaleziony ? (znaleziony, false) : Pole("rodzajOdsetek", "Nieznany rodzaj odsetek.");
    }

    private static string Adres(params string?[] linie) => string.Join('\n', linie.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static Error Pole(string pole, string opis) => Error.Validation("windykacja.nieprawidlowe", "Dane pisma są nieprawidłowe.", new Dictionary<string, string[]> { [pole] = [opis] });
}

public sealed record PodgladPismaDto(
    DateOnly DataWystawienia, DateOnly TerminZaplaty, string Waluta, string? RodzajOdsetek, string Tresc, decimal Zaleglosc, decimal Odsetki, decimal Rekompensata, decimal Razem,
    IReadOnlyList<PozycjaPismaDto> Pozycje);

/// <summary>Wyliczenie pisma na dziś bez zapisywania.</summary>
[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record PodgladPisma(PismoDane Dane) : IQuery<PodgladPismaDto>, ITenantScoped;

public sealed class PodgladPismaValidator : AbstractValidator<PodgladPisma>
{
    public PodgladPismaValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PismoDaneValidator());
}

internal sealed class PodgladPismaHandler(SkladaniePism skladanie) : IRequestHandler<PodgladPisma, Result<PodgladPismaDto>>
{
    public async Task<Result<PodgladPismaDto>> Handle(PodgladPisma request, CancellationToken cancellationToken)
    {
        var dane = await skladanie.ZlozAsync(request.Dane, string.Empty, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var d = dane.Value;
        var (zaleglosc, odsetki, rekompensata) = PismoWindykacyjne.Sumy(d.Pozycje);
        return new PodgladPismaDto(
            d.DataWystawienia, d.TerminZaplaty, d.Waluta, d.RodzajOdsetek, d.Tresc, zaleglosc, odsetki, rekompensata, odsetki + rekompensata + (d.NaliczaObciazenie ? 0m : zaleglosc),
            [.. d.Pozycje.Select(PozycjaPismaDto.Z)]);
    }
}

[RequiresPermission("windykacja.edycja")]
[AllowApiKey]
public sealed record WystawPismo(PismoDane Dane) : ICommand<PismoDto>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class WystawPismoValidator : AbstractValidator<WystawPismo>
{
    public WystawPismoValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PismoDaneValidator());
}

internal sealed class WystawPismoHandler(
    SkladaniePism skladanie, IWindykacjaRepository pisma, IRozrachunkiRepository rozrachunki, INumeracjaService numeracja, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz,
    TimeProvider time) : IRequestHandler<WystawPismo, Result<PismoDto>>
{
    public async Task<Result<PismoDto>> Handle(WystawPismo request, CancellationToken cancellationToken)
    {
        if (skladanie.Rodzaj(request.Dane.Rodzaj) is not { } rodzaj)
        {
            return Error.Validation("windykacja.nieprawidlowe", "Dane pisma są nieprawidłowe.", new Dictionary<string, string[]> { ["rodzaj"] = ["Nieznany rodzaj pisma."] });
        }

        // Numer przed wyliczeniem: blokada licznika ustawia równoległe noty w kolejce, więc druga widzi już okres ujęty w pierwszej. Przy błędzie numer wraca razem z transakcją.
        var numer = await numeracja.NadajNumerAsync(rodzaj.TypDokumentu, kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (numer.IsFailure)
        {
            return numer.Error;
        }

        var dane = await skladanie.ZlozAsync(request.Dane, numer.Value, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var p = PismoWindykacyjne.Wystaw(new PismoWindykacyjneId(ids.NewId()), tenant.Current!.Value, dane.Value, time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        pisma.Add(p.Value);
        if (p.Value is { NaliczaObciazenie: true } nota)
        {
            var r = Rozrachunek.Utworz(
                new RozrachunekId(ids.NewId()), nota.TenantId,
                new DaneRozrachunku(
                    RodzajRozrachunku.Naleznosc, ZrodloRozrachunku.Nota, nota.Id.Value, nota.Numer, nota.KontrahentId, nota.DluznikNazwa, nota.DluznikNip, nota.DataWystawienia, nota.TerminZaplaty,
                    nota.Waluta, nota.Razem),
                time.GetUtcNow());
            if (r.IsFailure)
            {
                return r.Error;
            }

            rozrachunki.Add(r.Value);
        }

        return PismoDto.Z(p.Value);
    }
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record SzukajPism(string? Fraza, string? Rodzaj, Guid? KontrahentId, bool? Anulowane, string? Sort, int? Limit, string? Kursor) : IQuery<CursorPage<PismoDto>>, ITenantScoped;

public sealed class SzukajPismValidator : AbstractValidator<SzukajPism>
{
    public SzukajPismValidator() => RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
}

internal sealed class SzukajPismHandler(IWindykacjaRepository pisma, ICursorCodec cursors) : IRequestHandler<SzukajPism, Result<CursorPage<PismoDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataWystawienia", "terminZaplaty", "razem"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<PismoDto>>> Handle(SzukajPism request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("dataWystawienia", true), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var (pole, przesuniecie, s) = strona.Value;
        var wiersze = await pisma.SzukajAsync(
            new KryteriaPism(request.Fraza?.Trim(), request.Rodzaj, request.KontrahentId, request.Anulowane, pole.Name, pole.Descending, przesuniecie, s.Limit), cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, PismoDto.Z);
    }
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record PobierzPismo(Guid Id) : IQuery<PismoDto>, ITenantScoped;

internal sealed class PobierzPismoHandler(IWindykacjaRepository pisma) : IRequestHandler<PobierzPismo, Result<PismoDto>>
{
    public async Task<Result<PismoDto>> Handle(PobierzPismo request, CancellationToken cancellationToken) =>
        await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is { } p ? PismoDto.Z(p) : WindykacjaSupport.NieIstnieje;
}

/// <summary>Anuluje pismo; anulowana nota przestaje być należnością, a jej okres odsetek można naliczyć ponownie.</summary>
[RequiresPermission("windykacja.edycja")]
[AllowApiKey]
public sealed record AnulujPismo(Guid Id, string? Powod) : ICommand<PismoDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => WindykacjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class AnulujPismoValidator : AbstractValidator<AnulujPismo>
{
    public AnulujPismoValidator() => RuleFor(x => x.Powod).NotEmpty().MaximumLength(PismoWindykacyjne.MaksymalnaDlugoscPowodu);
}

internal sealed class AnulujPismoHandler(IWindykacjaRepository pisma, IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz) : IRequestHandler<AnulujPismo, Result<PismoDto>>
{
    public async Task<Result<PismoDto>> Handle(AnulujPismo request, CancellationToken cancellationToken)
    {
        if (await pisma.PismoAsync(new PismoWindykacyjneId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return WindykacjaSupport.NieIstnieje;
        }

        if (p.NaliczaObciazenie && !p.Anulowane)
        {
            var objete = p.Pozycje.Select(x => x.RozrachunekId).ToHashSet();
            if ((await pisma.NotyAsync(p.KontrahentId, p.DluznikNazwa, cancellationToken).ConfigureAwait(false))
                .Any(n => n.Id != p.Id && n.UtworzonoO > p.UtworzonoO && n.Pozycje.Any(x => objete.Contains(x.RozrachunekId))))
            {
                return Error.BusinessRule("windykacja.nowsza_nota", "Najpierw anuluj nowszą notę do tej samej należności.");
            }

            if (await rozrachunki.DokumentuAsync(p.Id.Value, cancellationToken).ConfigureAwait(false) is { } r)
            {
                if (r.Rozliczono != 0m)
                {
                    return Error.BusinessRule("rozrachunek.ma_zaplaty", "Najpierw cofnij przypisane płatności.");
                }

                r.Anuluj(kalendarz.Today());
            }
        }

        var wynik = p.Anuluj(request.Powod!);
        return wynik.IsFailure ? wynik.Error : PismoDto.Z(p);
    }
}
