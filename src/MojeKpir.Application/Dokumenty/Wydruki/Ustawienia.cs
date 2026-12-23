using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty.Wydruki;

/// <summary>Element do wyboru w ustawieniach (sekcja, kolumna, pole własne) z etykietą w języku użytkownika.</summary>
public sealed record ElementWydrukuDto(string Kod, string Etykieta, bool Wymagany);

/// <summary><c>null</c> w <see cref="Sekcje"/> i <see cref="Kolumny"/> nie występuje — odpowiedź zawsze podaje kolejność, która naprawdę obowiązuje.</summary>
public sealed record UstawieniaWydrukowDto(
    int Wersja, DateTimeOffset? ZmienionoO, string? Jezyk, string Kolor, Guid? LogoZalacznikId, string? Stopka, IReadOnlyList<string> Sekcje, IReadOnlyList<string> Kolumny,
    IReadOnlyList<string> PolaWlasne, string? EmailTemat, string? EmailTresc, IReadOnlyList<ElementWydrukuDto> DostepneSekcje, IReadOnlyList<ElementWydrukuDto> DostepneKolumny,
    IReadOnlyList<ElementWydrukuDto> DostepnePolaWlasne);

/// <summary><see cref="Wersja"/> — wersja, na podstawie której użytkownik edytował; inna niż obowiązująca oznacza cudzą zmianę w międzyczasie.</summary>
public sealed record UstawieniaWydrukowDane(
    string? Jezyk, string? Kolor, Guid? LogoZalacznikId, string? Stopka, IReadOnlyList<string>? Sekcje, IReadOnlyList<string>? Kolumny, IReadOnlyList<string>? PolaWlasne,
    string? EmailTemat, string? EmailTresc, int? Wersja = null)
{
    internal WygladWydruku Wyglad() => new(Pusty(Jezyk), Pusty(Kolor), LogoZalacznikId, Pusty(Stopka), Sekcje, Kolumny, PolaWlasne, Pusty(EmailTemat), Pusty(EmailTresc));

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class UstawieniaWydrukowDaneValidator : AbstractValidator<UstawieniaWydrukowDane>
{
    private const int MaksymalnieElementow = 50;

    public UstawieniaWydrukowDaneValidator()
    {
        RuleFor(x => x.Jezyk).MaximumLength(16);
        RuleFor(x => x.Kolor).Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Kolor w postaci #RRGGBB.").When(x => !string.IsNullOrWhiteSpace(x.Kolor));
        RuleFor(x => x.Stopka).MaximumLength(UstawieniaWydrukow.MaksymalnaDlugoscStopki);
        RuleFor(x => x.EmailTemat).MaximumLength(UstawieniaWydrukow.MaksymalnaDlugoscTematu);
        RuleFor(x => x.EmailTresc).MaximumLength(UstawieniaWydrukow.MaksymalnaDlugoscTresci);
        RuleFor(x => x.Sekcje!.Count).LessThanOrEqualTo(MaksymalnieElementow).When(x => x.Sekcje is not null).OverridePropertyName("sekcje");
        RuleFor(x => x.Kolumny!.Count).LessThanOrEqualTo(MaksymalnieElementow).When(x => x.Kolumny is not null).OverridePropertyName("kolumny");
        RuleFor(x => x.PolaWlasne!.Count).LessThanOrEqualTo(MaksymalnieElementow).When(x => x.PolaWlasne is not null).OverridePropertyName("polaWlasne");
    }
}

/// <summary>Odczyt i kontrola ustawień wydruków — wspólne dla zapisu, przywracania i podglądu.</summary>
internal sealed class UstawieniaWydrukowService(
    IUstawieniaWydrukowRepository ustawienia, RejestrWydrukuFaktury rejestr, ICustomFieldsService polaWlasne, PdfFakturyService pdf, ITranslator translator, ITenantContext tenant,
    IIdGenerator ids, TimeProvider time)
{
    public async Task<UstawieniaWydrukowDto> DtoAsync(UstawieniaWydrukow? u, CancellationToken ct)
    {
        var w = u?.Wyglad ?? WygladWydruku.Domyslny;
        await polaWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, ct).ConfigureAwait(false);
        var pola = polaWlasne.Loaded(FakturaPolaWlasne.EntityType).Where(d => !d.Wrazliwe).ToList();
        return new UstawieniaWydrukowDto(
            u?.Wersja ?? 0, u?.UtworzonoO, w.Jezyk, w.Kolor ?? Application.Wydruki.Wydruk.KolorDomyslny, w.LogoZalacznikId, w.Stopka,
            [.. RejestrWydrukuFaktury.Wybierz(rejestr.Sekcje, w.Sekcje, s => s.Kod, s => s.Wymagana).Select(s => s.Kod)],
            [.. RejestrWydrukuFaktury.Wybierz(rejestr.Kolumny, w.Kolumny, k => k.Kod, k => k.Wymagana).Select(k => k.Kod)],
            [.. (w.PolaWlasne ?? []).Where(k => pola.Exists(d => d.Klucz == k))], w.EmailTemat, w.EmailTresc,
            [.. rejestr.Sekcje.Select(s => new ElementWydrukuDto(s.Kod, translator.T($"wydruk.sekcja.{s.Kod}"), s.Wymagana))],
            [.. rejestr.Kolumny.Select(k => new ElementWydrukuDto(k.Kod, translator.T($"wydruk.kolumna.{k.Kod}"), k.Wymagana))],
            [.. pola.Select(d => new ElementWydrukuDto(d.Klucz, translator.Label(d.Etykieta), false))]);
    }

    public async Task<Result> SprawdzAsync(WygladWydruku w, CancellationToken ct)
    {
        if (w.Jezyk is not null && !pdf.JezykObslugiwany(w.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        await polaWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, ct).ConfigureAwait(false);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        Sprawdz("sekcje", w.Sekcje, rejestr.Sekcje.Select(s => (s.Kod, s.Wymagana)));
        Sprawdz("kolumny", w.Kolumny, rejestr.Kolumny.Select(k => (k.Kod, k.Wymagana)));

        // Pole wrażliwe jest szyfrowane i pokazywane tylko uprawnionym — nie może wyjść na wydruku do kontrahenta.
        Sprawdz("polaWlasne", w.PolaWlasne, polaWlasne.Loaded(FakturaPolaWlasne.EntityType).Where(d => !d.Wrazliwe).Select(d => (d.Klucz, false)));
        if (bledy.Count > 0)
        {
            return Error.Validation("wydruki.elementy", "Lista sekcji, kolumn lub pól jest nieprawidłowa.", bledy);
        }

        if (w.LogoZalacznikId is { } logo && await pdf.LogoAsync(logo, ct).ConfigureAwait(false) is { IsFailure: true } l)
        {
            return l.Error;
        }

        return Result.Success();

        void Sprawdz(string pole, IReadOnlyList<string>? kody, IEnumerable<(string Kod, bool Wymagany)> dostepne)
        {
            if (kody is null)
            {
                return;
            }

            var lista = dostepne.ToList();
            List<string> opisy =
            [
                .. kody.Where(k => lista.TrueForAll(d => d.Kod != k)).Select(k => $"Nieznany element: {k}."),
                .. kody.GroupBy(k => k, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"Element podany więcej niż raz: {g.Key}."),
                .. lista.Where(d => d.Wymagany && !kody.Contains(d.Kod, StringComparer.Ordinal)).Select(d => $"Element wymagany na fakturze: {d.Kod}."),
            ];
            if (opisy.Count > 0)
            {
                bledy[pole] = [.. opisy];
            }
        }
    }

    public async Task<Result<UstawieniaWydrukowDto>> ZapiszAsync(WygladWydruku w, int? oczekiwanaWersja, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var ostatnie = await ustawienia.OstatnieAsync(ct).ConfigureAwait(false);
        if (oczekiwanaWersja is { } o && o != (ostatnie?.Wersja ?? 0))
        {
            return Error.Conflict("wydruki.zmienione", "Ustawienia zmieniły się w międzyczasie — wczytaj je ponownie.");
        }

        var kontrola = await SprawdzAsync(w, ct).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var nowe = UstawieniaWydrukow.Utworz(new UstawieniaWydrukowId(ids.NewId()), tenantId, ostatnie?.Wersja ?? 0, w, time.GetUtcNow());
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        ustawienia.Add(nowe.Value);
        return await DtoAsync(nowe.Value, ct).ConfigureAwait(false);
    }
}

[RequiresPermission("firma.odczyt")]
public sealed record PobierzUstawieniaWydrukow : IQuery<UstawieniaWydrukowDto>, ITenantScoped;

internal sealed class PobierzUstawieniaWydrukowHandler(IUstawieniaWydrukowRepository ustawienia, UstawieniaWydrukowService service)
    : IRequestHandler<PobierzUstawieniaWydrukow, Result<UstawieniaWydrukowDto>>
{
    public async Task<Result<UstawieniaWydrukowDto>> Handle(PobierzUstawieniaWydrukow request, CancellationToken cancellationToken) =>
        await service.DtoAsync(await ustawienia.OstatnieAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
}

[RequiresPermission("firma.edycja")]
public sealed record ZapiszUstawieniaWydrukow(UstawieniaWydrukowDane Dane) : ICommand<UstawieniaWydrukowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => WydrukiSupport.TypZasobu;

    string IAuditSubject.ResourceId => "faktura";
}

public sealed class ZapiszUstawieniaWydrukowValidator : AbstractValidator<ZapiszUstawieniaWydrukow>
{
    public ZapiszUstawieniaWydrukowValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new UstawieniaWydrukowDaneValidator());
}

internal sealed class ZapiszUstawieniaWydrukowHandler(UstawieniaWydrukowService service) : IRequestHandler<ZapiszUstawieniaWydrukow, Result<UstawieniaWydrukowDto>>
{
    public Task<Result<UstawieniaWydrukowDto>> Handle(ZapiszUstawieniaWydrukow request, CancellationToken cancellationToken) =>
        service.ZapiszAsync(request.Dane.Wyglad(), request.Dane.Wersja, cancellationToken);
}

public sealed record WersjaUstawienWydrukowDto(int Wersja, DateTimeOffset UtworzonoO);

[RequiresPermission("firma.odczyt")]
public sealed record WersjeUstawienWydrukow : IQuery<IReadOnlyList<WersjaUstawienWydrukowDto>>, ITenantScoped;

internal sealed class WersjeUstawienWydrukowHandler(IUstawieniaWydrukowRepository ustawienia) : IRequestHandler<WersjeUstawienWydrukow, Result<IReadOnlyList<WersjaUstawienWydrukowDto>>>
{
    private const int Limit = 100;

    public async Task<Result<IReadOnlyList<WersjaUstawienWydrukowDto>>> Handle(WersjeUstawienWydrukow request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<WersjaUstawienWydrukowDto>>.Success(
            [.. (await ustawienia.WersjeAsync(Limit, cancellationToken).ConfigureAwait(false)).Select(u => new WersjaUstawienWydrukowDto(u.Wersja, u.UtworzonoO))]);
}

/// <summary>Przywraca treść wskazanej wersji (0 = wygląd domyślny programu) jako nową wersję — historia zostaje.</summary>
[RequiresPermission("firma.edycja")]
public sealed record PrzywrocUstawieniaWydrukow(int Wersja) : ICommand<UstawieniaWydrukowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => WydrukiSupport.TypZasobu;

    string IAuditSubject.ResourceId => "faktura";
}

public sealed class PrzywrocUstawieniaWydrukowValidator : AbstractValidator<PrzywrocUstawieniaWydrukow>
{
    public PrzywrocUstawieniaWydrukowValidator() => RuleFor(x => x.Wersja).GreaterThanOrEqualTo(0);
}

internal sealed class PrzywrocUstawieniaWydrukowHandler(IUstawieniaWydrukowRepository ustawienia, UstawieniaWydrukowService service)
    : IRequestHandler<PrzywrocUstawieniaWydrukow, Result<UstawieniaWydrukowDto>>
{
    public async Task<Result<UstawieniaWydrukowDto>> Handle(PrzywrocUstawieniaWydrukow request, CancellationToken cancellationToken)
    {
        if (request.Wersja == 0)
        {
            return await service.ZapiszAsync(WygladWydruku.Domyslny, null, cancellationToken).ConfigureAwait(false);
        }

        return await ustawienia.WersjaAsync(request.Wersja, cancellationToken).ConfigureAwait(false) is { } u
            ? await service.ZapiszAsync(u.Wyglad, null, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("wydruki.wersja_nie_istnieje", "Nie ma takiej wersji ustawień.");
    }
}

/// <summary>Podgląd niezapisanych ustawień na przykładowej fakturze.</summary>
[RequiresPermission("firma.odczyt")]
public sealed record PodgladWydruku(UstawieniaWydrukowDane Dane) : IQuery<PlikPdfDto>, ITenantScoped;

public sealed class PodgladWydrukuValidator : AbstractValidator<PodgladWydruku>
{
    public PodgladWydrukuValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new UstawieniaWydrukowDaneValidator());
}

internal sealed class PodgladWydrukuHandler(UstawieniaWydrukowService service, PdfFakturyService pdf, IFirmaRepository firmy, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<PodgladWydruku, Result<PlikPdfDto>>
{
    public async Task<Result<PlikPdfDto>> Handle(PodgladWydruku request, CancellationToken cancellationToken)
    {
        var wyglad = request.Dane.Wyglad();
        var kontrola = await service.SprawdzAsync(wyglad, cancellationToken).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        return await pdf.GenerujAsync(Przyklad(firma is null ? null : FirmaProfilDto.Z(firma), kalendarz.Today()), wyglad, null, null, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Szkic z fikcyjnym nabywcą — wydruk niesie oznaczenie szkicu, więc nie da się go wziąć za fakturę.</summary>
    private static FakturaDto Przyklad(FirmaProfilDto? firma, DateOnly dzis) =>
        FakturaDto.Wzorzec(FakturaVatTypDokumentu.KodTypu, RodzajFaktury.Podstawowa) with
        {
            DataWystawienia = dzis, DataSprzedazy = dzis, TerminPlatnosci = dzis.AddDays(14), Waluta = Faktura.WalutaKrajowa,
            Sprzedawca = StronaFakturyDto.Z(FakturySupport.Sprzedawca(firma)),
            Nabywca = new("Przykładowy Nabywca Sp. z o.o.", "0000000000", "PL", "Przykładowa 1", "00-000 Miejscowość"),
            MetodaLiczenia = nameof(MetodaLiczeniaFaktury.OdNetto), Uwagi = "Przykładowe uwagi",
            Pozycje = [new(1, "Przykładowa usługa", "godz.", 10m, 150m, "23", 1500m, 345m, "00.00.00.0"), new(2, "Przykładowy towar", "szt.", 2m, 49.99m, "8", 99.98m, 8m, null)],
            Podsumowanie = [new("23", 1500m, 345m, 1845m), new("8", 99.98m, 8m, 107.98m)],
            NettoRazem = 1599.98m, VatRazem = 353m, BruttoRazem = 1952.98m,
        };
}
