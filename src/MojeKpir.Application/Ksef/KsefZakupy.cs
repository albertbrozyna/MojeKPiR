using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Faktura zakupu wykryta w KSeF. <paramref name="Vat"/> — zawsze w złotych; <paramref name="Problem"/> — przetłumaczony powód, dla którego nie ma pliku;
/// <paramref name="WprowadzonyDokumentId"/> — dokument zakupu, z którym import powiąże fakturę zamiast tworzyć drugi (tylko w szczegółach).
/// </summary>
public sealed record FakturaZakupuKsefDto(
    Guid Id, string Srodowisko, string Status, string NumerKsef, string NumerFaktury, DateOnly DataWystawienia, DateTimeOffset DataNadania, string SprzedawcaNip, string? SprzedawcaNazwa,
    decimal Netto, decimal Vat, decimal Brutto, string Waluta, string Rodzaj, string Struktura, string Skrot, bool Korekta, bool Samofakturowanie, bool Zalacznik, string StatusPliku,
    string? Problem, Guid? DokumentId, bool Powiazana, string? Powod, DateTimeOffset WykrytoO, DateTimeOffset? RozpatrzonoO, Guid? WprowadzonyDokumentId = null) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefZakupySupport.TypFaktury;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static FakturaZakupuKsefDto Z(FakturaZakupuKsef f, ITranslator t) => new(
        f.Id.Value, f.Srodowisko.ToString(), f.Status.ToString(), f.NumerKsef, f.NumerFaktury, f.DataWystawienia, f.DataNadania, f.SprzedawcaNip, f.SprzedawcaNazwa, f.Netto, f.Vat, f.Brutto,
        f.Waluta, f.Rodzaj, f.KodSystemowy, f.Skrot, f.CzyKorekta, f.Samofakturowanie, f.Zalacznik, f.StatusPliku.ToString(),
        f.Problem is null ? null : $"{t.T($"ksef.zakup_problem.{f.Problem}")} {f.OpisProblemu}".Trim(), f.DokumentId, f.Powiazana, f.Powod, f.WykrytoO, f.RozpatrzonoO);
}

/// <summary>
/// Stan pobierania w środowisku obecnego połączenia. <paramref name="Wlaczone"/> — operator programu dopuścił pobieranie; <paramref name="Gotowe"/> — firma może pobierać
/// (jest połączenie, a środowisko jest dopuszczone); <paramref name="KompletneDo"/> — do tej chwili program ma wszystkie faktury z KSeF; <paramref name="Zakres"/> — faktury zakupu
/// albo lista własnych faktur sprzedaży do uzgodnienia.
/// </summary>
public sealed record ImportKsefDto(
    bool Wlaczone, bool Atrapa, bool Gotowe, string? Srodowisko, bool Automatyczny, DateOnly? OdDnia, int InterwalMinut, string? DomyslnaKategoria, bool WToku, DateTimeOffset? NastepnyO,
    DateTimeOffset? WstrzymanyDo, DateTimeOffset? OstatniO, DateTimeOffset? KompletnyO, DateTimeOffset? KompletneDo, int? KodBledu, string? Blad, int DoRozpatrzenia,
    string Zakres = nameof(ZakresImportuKsef.Zakup)) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefZakupySupport.TypImportu;

    string IAuditSubject.ResourceId => Zakres == nameof(ZakresImportuKsef.Zakup) ? Srodowisko ?? "-" : $"{Srodowisko ?? "-"}:{Zakres}";
}

/// <summary>Ustawienia pobierania firmy (dla środowiska obecnego połączenia).</summary>
public sealed record ImportKsefUstawienia(bool Automatyczny, DateOnly OdDnia, int InterwalMinut = 60, string? DomyslnaKategoria = null);

/// <summary>Dane do utworzenia dokumentu. Bez kategorii obowiązuje domyślna z ustawień; przyczyna jest potrzebna tylko dla korekty.</summary>
public sealed record ImportFakturyKsefDane(string? Kategoria = null, string? PrzyczynaKorekty = null);

/// <summary>Powód pominięcia — zostaje w historii faktury.</summary>
public sealed record PominFaktureKsefDane(string? Powod);

/// <summary>Wynik: szkic dokumentu zakupu albo powiązanie z istniejącym (<paramref name="Powiazana"/>).</summary>
public sealed record WynikImportuKsefDto(Guid DokumentId, bool Powiazana, bool NowyKontrahent, IReadOnlyList<UwagaKsefDto> Uwagi) : IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => DokumentId.ToString();
}

/// <summary>Stan pobierania z ustawieniami połączenia — wspólny dla zapytania i komend.</summary>
internal sealed class StanImportuKsef(IKsefRepository ksef, IKsefZakupyRepository zakupy, IBusinessCalendar kalendarz, TimeProvider time, IOptions<KsefOptions> options)
{
    public async Task<ImportKsefDto> DtoAsync(ZakresImportuKsef zakres, CancellationToken ct)
    {
        var p = await ksef.PolaczenieAsync(ct).ConfigureAwait(false);
        var i = p is null ? null : await zakupy.ImportAsync(p.Srodowisko, zakres, ct).ConfigureAwait(false);
        return await DtoAsync(p, i, zakres, ct).ConfigureAwait(false);
    }

    public async Task<ImportKsefDto> DtoAsync(PolaczenieKsef? p, ImportKsef? i, ZakresImportuKsef zakres, CancellationToken ct)
    {
        var o = options.Value;
        var teraz = time.GetUtcNow();
        return new ImportKsefDto(
            o.PobieranieWlaczone, o.Atrapa, KsefZakupySupport.Gotowe(p, o).IsSuccess, p?.Srodowisko.ToString(), i?.Automatyczny ?? false, i?.OdDnia ?? DomyslnyPoczatek(), i?.InterwalMinut ?? 60,
            i?.DomyslnaKategoria, i?.CzyZajety(teraz) ?? false, i?.NastepnyO, i?.WstrzymanyDo > teraz ? i.WstrzymanyDo : null, i?.RozpoczetyO, i?.KompletnyO,
            i?.KompletnyO is null ? null : i.Punkt, i?.KodBledu, i?.OpisBledu,
            p is null || zakres != ZakresImportuKsef.Zakup ? 0 : await zakupy.LiczbaAsync(p.Srodowisko, StatusFakturyZakupuKsef.Wykryta, ct).ConfigureAwait(false), zakres.ToString());
    }

    /// <summary>Pierwszy dzień bieżącego miesiąca.</summary>
    public DateOnly DomyslnyPoczatek() => kalendarz.Today() is var d ? new DateOnly(d.Year, d.Month, 1) : default;
}

// ---------- Pobieranie ----------

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzImportKsef(ZakresImportuKsef Zakres = ZakresImportuKsef.Zakup) : IQuery<ImportKsefDto>, ITenantScoped;

internal sealed class PobierzImportKsefHandler(StanImportuKsef stan) : IRequestHandler<PobierzImportKsef, Result<ImportKsefDto>>
{
    public async Task<Result<ImportKsefDto>> Handle(PobierzImportKsef request, CancellationToken cancellationToken) => await stan.DtoAsync(request.Zakres, cancellationToken).ConfigureAwait(false);
}

/// <summary>Zmienia ustawienia pobierania; włączenie automatu oznacza regularne żądania do KSeF w imieniu firmy, więc decyduje człowiek (bez klucza API).</summary>
[RequiresPermission("ksef.import")]
public sealed record UstawImportKsef(ImportKsefUstawienia Dane, ZakresImportuKsef Zakres = ZakresImportuKsef.Zakup) : ICommand<ImportKsefDto>, ITenantScoped;

public sealed class UstawImportKsefValidator : AbstractValidator<UstawImportKsef>
{
    public UstawImportKsefValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () => RuleFor(x => x.Dane.DomyslnaKategoria).MaximumLength(ImportKsef.MaksKategorii).OverridePropertyName("domyslnaKategoria"));
    }
}

internal sealed class UstawImportKsefHandler(
    IKsefRepository ksef, IKsefZakupyRepository zakupy, StanImportuKsef stan, KategorieKosztowRejestr kategorie, IBusinessCalendar kalendarz, ITenantContext tenant, IIdGenerator ids,
    TimeProvider time, IOptions<KsefOptions> options)
    : IRequestHandler<UstawImportKsef, Result<ImportKsefDto>>
{
    public async Task<Result<ImportKsefDto>> Handle(UstawImportKsef request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        if (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return KsefWysylkaSupport.BrakPolaczenia;
        }

        var dzis = kalendarz.Today();
        var najwczesniej = dzis.AddDays(-options.Value.Pobieranie.MaksWsteczDni);
        if (d.OdDnia > dzis || d.OdDnia < najwczesniej)
        {
            var tekst = $"Podaj dzień od {najwczesniej:yyyy-MM-dd} do dzisiaj.";
            return Error.Validation("ksef.import_od_dnia", tekst, new Dictionary<string, string[]> { ["odDnia"] = [tekst] }).WithArgs(("od", najwczesniej.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }

        var kategoria = request.Zakres != ZakresImportuKsef.Zakup || string.IsNullOrWhiteSpace(d.DomyslnaKategoria) ? null : d.DomyslnaKategoria.Trim();
        if (kategoria is not null)
        {
            var dostepne = await kategorie.WszystkieAsync(dzis, cancellationToken).ConfigureAwait(false);
            if (dostepne.IsFailure)
            {
                return dostepne.Error;
            }

            if (!dostepne.Value.Any(k => k.Aktywna && k.Kod == kategoria))
            {
                return Error.Validation(
                    "ksef.import_kategoria", "Wybierz aktywną kategorię kosztu.", new Dictionary<string, string[]> { ["domyslnaKategoria"] = ["Wybierz aktywną kategorię kosztu."] });
            }
        }

        var import = await zakupy.ImportAsync(p.Srodowisko, request.Zakres, cancellationToken).ConfigureAwait(false);
        var teraz = time.GetUtcNow();
        if (import?.CzyZajety(teraz) == true)
        {
            return Error.Conflict("ksef.import_w_toku", "Trwa pobieranie faktur z KSeF — zmień ustawienia za chwilę.");
        }

        if (import is null)
        {
            import = ImportKsef.Utworz(new ImportKsefId(ids.NewId()), tenantId, p.Srodowisko, p.Nip, d.OdDnia, request.Zakres);
            zakupy.Add(import);
        }

        var wynik = import.Ustaw(d.Automatyczny, d.OdDnia, d.InterwalMinut, kategoria, teraz);
        return wynik.IsFailure ? wynik.Error : await stan.DtoAsync(p, import, request.Zakres, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zleca pobranie nowych faktur. Żądania do KSeF wykonuje zadanie w tle, w ciągu minuty; wstrzymanie po przekroczeniu limitu KSeF obowiązuje także tutaj.</summary>
[RequiresPermission("ksef.import")]
public sealed record UruchomImportKsef(ZakresImportuKsef Zakres = ZakresImportuKsef.Zakup) : ICommand<ImportKsefDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

internal sealed class UruchomImportKsefHandler(
    IKsefRepository ksef, IKsefZakupyRepository zakupy, StanImportuKsef stan, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, IOptions<KsefOptions> options)
    : IRequestHandler<UruchomImportKsef, Result<ImportKsefDto>>
{
    public async Task<Result<ImportKsefDto>> Handle(UruchomImportKsef request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var gotowe = KsefZakupySupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (gotowe.IsFailure)
        {
            return gotowe.Error;
        }

        var p = gotowe.Value;
        var import = await zakupy.ImportAsync(p.Srodowisko, request.Zakres, cancellationToken).ConfigureAwait(false);
        if (import is null)
        {
            import = ImportKsef.Utworz(new ImportKsefId(ids.NewId()), tenantId, p.Srodowisko, p.Nip, stan.DomyslnyPoczatek(), request.Zakres);
            zakupy.Add(import);
        }

        var teraz = time.GetUtcNow();
        if (!import.CzyZajety(teraz))
        {
            import.Zlec(user.UserId?.Value, options.Value.Pobieranie.OdstepReczny, teraz);
        }

        return await stan.DtoAsync(p, import, request.Zakres, cancellationToken).ConfigureAwait(false);
    }
}

// ---------- Faktury ----------

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record SzukajZakupowKsef(string? Status, string? Srodowisko, string? Fraza, DateOnly? Od, DateOnly? Do, int? Limit, string? Kursor)
    : IQuery<CursorPage<FakturaZakupuKsefDto>>, ITenantScoped;

public sealed class SzukajZakupowKsefValidator : AbstractValidator<SzukajZakupowKsef>
{
    public SzukajZakupowKsefValidator()
    {
        RuleFor(x => x.Status).IsEnumName(typeof(StatusFakturyZakupuKsef), false).When(x => !string.IsNullOrEmpty(x.Status)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.");
        RuleFor(x => x.Srodowisko).IsEnumName(typeof(SrodowiskoKsef), false).When(x => !string.IsNullOrEmpty(x.Srodowisko)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.");
        RuleFor(x => x.Fraza).MaximumLength(200);
    }
}

internal sealed class SzukajZakupowKsefHandler(IKsefZakupyRepository zakupy, ICursorCodec cursors, ITranslator translator, IBusinessCalendar kalendarz)
    : IRequestHandler<SzukajZakupowKsef, Result<CursorPage<FakturaZakupuKsefDto>>>
{
    private const string Prefiks = "ksef-zakupy|";

    public async Task<Result<CursorPage<FakturaZakupuKsefDto>>> Handle(SzukajZakupowKsef request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null
            && (cursors.Decode(page.Cursor) is not { } kursor || !kursor.StartsWith(Prefiks, StringComparison.Ordinal)
                || !int.TryParse(kursor.AsSpan(Prefiks.Length), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie)))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var wiersze = await zakupy.SzukajAsync(
            new KryteriaZakupowKsef(
                Enum.TryParse<StatusFakturyZakupuKsef>(request.Status, true, out var s) ? s : null, Enum.TryParse<SrodowiskoKsef>(request.Srodowisko, true, out var e) ? e : null,
                string.IsNullOrWhiteSpace(request.Fraza) ? null : request.Fraza.Trim(), Poczatek(request.Od), Poczatek(request.Do?.AddDays(1)), przesuniecie, page.Limit),
            cancellationToken).ConfigureAwait(false);
        return new CursorPage<FakturaZakupuKsefDto>(
            [.. wiersze.Take(page.Limit).Select(f => FakturaZakupuKsefDto.Z(f, translator))],
            wiersze.Count > page.Limit ? cursors.Encode(Prefiks + (przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null);
    }

    /// <summary>Początek dnia w czasie polskim — przesunięcie zależy od pory roku.</summary>
    private DateTimeOffset? Poczatek(DateOnly? dzien)
    {
        if (dzien is not { } d)
        {
            return null;
        }

        var polnoc = new DateTimeOffset(d, TimeOnly.MinValue, TimeSpan.Zero);
        return kalendarz.ToBusinessDate(polnoc.AddHours(-2)) == d ? polnoc.AddHours(-2) : polnoc.AddHours(-1);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzZakupKsef(Guid Id) : IQuery<FakturaZakupuKsefDto>, ITenantScoped;

internal sealed class PobierzZakupKsefHandler(IKsefZakupyRepository zakupy, ITranslator translator) : IRequestHandler<PobierzZakupKsef, Result<FakturaZakupuKsefDto>>
{
    public async Task<Result<FakturaZakupuKsefDto>> Handle(PobierzZakupKsef request, CancellationToken cancellationToken)
    {
        if (await zakupy.FakturaAsync(new FakturaZakupuKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        var wprowadzony = f.Status == StatusFakturyZakupuKsef.Wykryta ? await zakupy.WprowadzonyAsync(f, cancellationToken).ConfigureAwait(false) : null;
        return FakturaZakupuKsefDto.Z(f, translator) with { WprowadzonyDokumentId = wprowadzony?.Id.Value };
    }
}

/// <summary>Plik XML faktury dokładnie w postaci pobranej z KSeF.</summary>
[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzPlikZakupuKsef(Guid Id) : IQuery<PlikKsefDto>, ITenantScoped;

internal sealed class PobierzPlikZakupuKsefHandler(IKsefZakupyRepository zakupy) : IRequestHandler<PobierzPlikZakupuKsef, Result<PlikKsefDto>>
{
    internal static readonly Error BrakPliku = Error.BusinessRule("ksef.zakup_bez_pliku", "Plik faktury nie został jeszcze pobrany z KSeF.");

    public async Task<Result<PlikKsefDto>> Handle(PobierzPlikZakupuKsef request, CancellationToken cancellationToken)
    {
        var id = new FakturaZakupuKsefId(request.Id);
        if (await zakupy.FakturaAsync(id, cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        return await zakupy.TrescAsync(id, cancellationToken).ConfigureAwait(false) is { } tresc ? new PlikKsefDto(tresc, $"{NazwaPliku(f.NumerKsef)}.xml") : BrakPliku;
    }

    private static string NazwaPliku(string numer) => new([.. numer.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '-')]);
}

/// <summary>
/// Tworzy szkic dokumentu zakupu z faktury (odczyt z etapu 06a) albo wiąże ją z dokumentem wprowadzonym wcześniej. Niczego nie księguje — szkic zatwierdza człowiek.
/// Wymaga też <c>zakupy.edycja</c>, a do założenia kontrahenta <c>kontrahenci.edycja</c> (bez niego dokument ma tylko dane dostawcy z faktury).
/// </summary>
[RequiresPermission("ksef.import")]
[AllowApiKey]
public sealed record ZaimportujFaktureKsef(Guid Id, ImportFakturyKsefDane Dane) : ICommand<WynikImportuKsefDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => KsefZakupySupport.TypFaktury;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZaimportujFaktureKsefValidator : AbstractValidator<ZaimportujFaktureKsef>
{
    public ZaimportujFaktureKsefValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Kategoria).MaximumLength(ImportKsef.MaksKategorii).OverridePropertyName("kategoria");
            RuleFor(x => x.Dane.PrzyczynaKorekty).MaximumLength(64).OverridePropertyName("przyczynaKorekty");
        });
    }
}

internal sealed class ZaimportujFaktureKsefHandler(
    IKsefZakupyRepository zakupy, IKontrahentRepository kontrahenci, ICurrentPermissions permissions, IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator,
    ICurrentUser user, TimeProvider time)
    : IRequestHandler<ZaimportujFaktureKsef, Result<WynikImportuKsefDto>>
{
    public async Task<Result<WynikImportuKsefDto>> Handle(ZaimportujFaktureKsef request, CancellationToken cancellationToken)
    {
        if (await zakupy.FakturaAsync(new FakturaZakupuKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        if (!await ZalacznikiSupport.MaAsync(permissions, "zakupy.edycja", cancellationToken).ConfigureAwait(false))
        {
            return Error.Forbidden("ksef.import_bez_zakupow", "Do importu potrzebne jest też uprawnienie do edycji zakupów.");
        }

        if (f.MoznaImportowac() is { IsFailure: true } niedozwolony)
        {
            return niedozwolony.Error;
        }

        if (await zakupy.WprowadzonyAsync(f, cancellationToken).ConfigureAwait(false) is { } istniejacy)
        {
            var powiazanie = f.Zaimportuj(istniejacy.Id.Value, true, user.UserId?.Value, time.GetUtcNow());
            return powiazanie.IsFailure ? powiazanie.Error : new WynikImportuKsefDto(istniejacy.Id.Value, true, false, UwagiPowiazania(f, istniejacy));
        }

        if (await zakupy.TrescAsync(f.Id, cancellationToken).ConfigureAwait(false) is not { } tresc)
        {
            return PobierzPlikZakupuKsefHandler.BrakPliku;
        }

        var odczyt = await OdczytajAsync(f, tresc, cancellationToken).ConfigureAwait(false);
        if (odczyt.IsFailure)
        {
            return odczyt.Error;
        }

        var kategoria = request.Dane.Kategoria is { } podana && !string.IsNullOrWhiteSpace(podana)
            ? podana.Trim() : (await zakupy.ImportAsync(f.Srodowisko, cancellationToken).ConfigureAwait(false))?.DomyslnaKategoria;
        if (kategoria is null)
        {
            return Error.Validation("ksef.zakup_kategoria", "Wybierz kategorię kosztu.", new Dictionary<string, string[]> { ["kategoria"] = ["Wybierz kategorię kosztu."] });
        }

        var uwagi = odczyt.Value.Uwagi.ToList();
        var kontrahent = await KontrahentAsync(f, odczyt.Value.Dane, uwagi, cancellationToken).ConfigureAwait(false);
        if (kontrahent.IsFailure)
        {
            return kontrahent.Error;
        }

        var dane = Uzupelnij(odczyt.Value.Dane, f, kategoria, request.Dane.PrzyczynaKorekty) with { KontrahentId = kontrahent.Value.Id };
        var dokument = await UtworzAsync(dane, odczyt.Value.Typ, cancellationToken).ConfigureAwait(false);
        if (dokument.IsFailure)
        {
            return dokument.Error;
        }

        var wynik = f.Zaimportuj(dokument.Value.Id, false, user.UserId?.Value, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : new WynikImportuKsefDto(dokument.Value.Id, false, kontrahent.Value.Nowy, uwagi);
    }

    /// <summary>Data wpływu to dzień nadania numeru KSeF. Numer ze środowisk bez skutków prawnych nie trafia na dokument — VAT i JPK biorą go z zakupu wprost (jak w ADR-094).</summary>
    private DokumentZakupuDane Uzupelnij(DokumentZakupuDane d, FakturaZakupuKsef f, string kategoria, string? przyczyna)
    {
        var otrzymano = kalendarz.ToBusinessDate(f.DataNadania);
        return d with
        {
            NumerKsef = f.Srodowisko == SrodowiskoKsef.Produkcja ? f.NumerKsef : null,
            DataWplywu = otrzymano < d.DataWystawienia ? d.DataWystawienia : otrzymano,
            Pozycje = [.. (d.Pozycje ?? []).Select(p => p with { Kategoria = kategoria })],
            Korekta = d.Korekta is { } k ? k with { PrzyczynaKod = string.IsNullOrWhiteSpace(przyczyna) ? k.PrzyczynaKod : przyczyna.Trim() } : null,
        };
    }

    private async Task<Result<ZakupZKsefDto>> OdczytajAsync(FakturaZakupuKsef f, byte[] tresc, CancellationToken ct)
    {
        using var strumien = new MemoryStream(tresc, writable: false);

        // Sumę numeru sprawdziło już wykrycie; numeru 36-znakowego odczyt pliku nie przyjmuje.
        return await services.GetRequiredService<IRequestHandler<OdczytajZakupKsef, Result<ZakupZKsefDto>>>()
            .Handle(new OdczytajZakupKsef(strumien, f.NumerKsef.Length == NumerKsef.Dlugosc ? f.NumerKsef : null), ct).ConfigureAwait(false);
    }

    private async Task<Result<(Guid? Id, bool Nowy)>> KontrahentAsync(FakturaZakupuKsef f, DokumentZakupuDane dane, List<UwagaKsefDto> uwagi, CancellationToken ct)
    {
        if (dane.KontrahentId is { } znany)
        {
            return (znany, false);
        }

        if (Nip.Create(f.SprzedawcaNip) is not { IsSuccess: true, Value: var nip } || (dane.Dostawca?.Nazwa ?? f.SprzedawcaNazwa) is not { Length: > 0 } nazwa)
        {
            return ((Guid?)null, false);
        }

        if (await kontrahenci.FindActiveByNipAsync(nip.Value, null, ct).ConfigureAwait(false) is { } istniejacy)
        {
            return (istniejacy.Id.Value, false);
        }

        if (!await ZalacznikiSupport.MaAsync(permissions, "kontrahenci.edycja", ct).ConfigureAwait(false))
        {
            uwagi.Add(Uwaga("bez_kontrahenta"));
            return ((Guid?)null, false);
        }

        // Adres z faktury to dwie linie tekstu — nie zgadujemy ulicy ani kodu; dokument ma adres z faktury, a kartę uzupełni użytkownik.
        var nowy = new KontrahentDane(RodzajKontrahenta.Firma, RodzajIdentyfikatora.Nip, nip.Value, "PL", nazwa, null, "PL", null, null, true, false, null, null);
        var walidacja = new KontrahentDaneValidator().Validate(nowy);
        if (!walidacja.IsValid)
        {
            uwagi.Add(Uwaga("bez_kontrahenta"));
            return ((Guid?)null, false);
        }

        var utworzony = await services.GetRequiredService<IRequestHandler<UtworzKontrahenta, Result<KontrahentDto>>>().Handle(new UtworzKontrahenta(nowy), ct).ConfigureAwait(false);
        if (utworzony.IsFailure)
        {
            return utworzony.Error;
        }

        uwagi.Add(Uwaga("nowy_kontrahent"));
        return (utworzony.Value.Id, true);
    }

    /// <summary>Ta sama komenda i walidacja co przy ręcznym zapisie dokumentu.</summary>
    private async Task<Result<DokumentZakupuDto>> UtworzAsync(DokumentZakupuDane dane, string typ, CancellationToken ct)
    {
        var komenda = new UtworzZakup(dane, typ);
        var walidacja = new UtworzZakupValidator().Validate(komenda);
        var wynik = walidacja.IsValid
            ? await services.GetRequiredService<IRequestHandler<UtworzZakup, Result<DokumentZakupuDto>>>().Handle(komenda, ct).ConfigureAwait(false)
            : Error.Validation("ksef.zakup_dane", "Z tej faktury nie da się automatycznie utworzyć dokumentu — wprowadź go ręcznie z pobranego pliku.");
        if (wynik.IsSuccess || wynik.Error.Type != ErrorType.Validation)
        {
            return wynik;
        }

        // Pola formularza importu nazywają się inaczej niż pola dokumentu; resztę problemów pokazujemy razem.
        var bledy = walidacja.IsValid ? wynik.Error.Details ?? new Dictionary<string, string[]>() : walidacja.Errors.GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
        var pola = new Dictionary<string, string[]>();
        foreach (var (pole, teksty) in bledy)
        {
            var nazwa = pole.EndsWith("kategoria", StringComparison.OrdinalIgnoreCase) ? "kategoria" : pole == "korekta.przyczynaKod" ? "przyczynaKorekty" : pole;
            pola.TryAdd(nazwa, teksty);
        }

        return Error.Validation("ksef.zakup_dane", "Z tej faktury nie da się automatycznie utworzyć dokumentu — wprowadź go ręcznie z pobranego pliku.", pola);
    }

    private List<UwagaKsefDto> UwagiPowiazania(FakturaZakupuKsef f, DokumentZakupu d)
    {
        List<UwagaKsefDto> uwagi = [Uwaga("powiazano")];
        if (d.BruttoRazem != f.Brutto || d.Waluta != f.Waluta)
        {
            uwagi.Add(Uwaga("inna_kwota"));
        }

        if (d.NumerKsef is null && f.Srodowisko == SrodowiskoKsef.Produkcja)
        {
            uwagi.Add(Uwaga("uzupelnij_numer"));
        }

        return uwagi;
    }

    private UwagaKsefDto Uwaga(string kod) => new(kod, translator.T($"ksef.zakup_uwaga.{kod}"));
}

/// <summary>Pomija fakturę, której firma nie wprowadzi do ksiąg (np. wydatek prywatny). Plik zostaje w archiwum.</summary>
[RequiresPermission("ksef.import")]
[AllowApiKey]
public sealed record PominFaktureKsef(Guid Id, string? Powod) : ICommand<FakturaZakupuKsefDto>, ITenantScoped;

internal sealed class PominFaktureKsefHandler(IKsefZakupyRepository zakupy, ICurrentUser user, ITranslator translator, TimeProvider time)
    : IRequestHandler<PominFaktureKsef, Result<FakturaZakupuKsefDto>>
{
    public Task<Result<FakturaZakupuKsefDto>> Handle(PominFaktureKsef request, CancellationToken cancellationToken) =>
        ZmianaFakturyKsef.WykonajAsync(zakupy, translator, request.Id, f => f.Pomin(request.Powod, user.UserId?.Value, time.GetUtcNow()), cancellationToken);
}

[RequiresPermission("ksef.import")]
[AllowApiKey]
public sealed record PrzywrocFaktureKsef(Guid Id) : ICommand<FakturaZakupuKsefDto>, ITenantScoped;

internal sealed class PrzywrocFaktureKsefHandler(IKsefZakupyRepository zakupy, ITranslator translator) : IRequestHandler<PrzywrocFaktureKsef, Result<FakturaZakupuKsefDto>>
{
    public Task<Result<FakturaZakupuKsefDto>> Handle(PrzywrocFaktureKsef request, CancellationToken cancellationToken) =>
        ZmianaFakturyKsef.WykonajAsync(zakupy, translator, request.Id, f => f.Przywroc(), cancellationToken);
}

/// <summary>Ponowne pobranie pliku, którego nie udało się pobrać albo który nie zgadzał się z listą KSeF; wykona je najbliższy przebieg.</summary>
[RequiresPermission("ksef.import")]
public sealed record PonowPlikFakturyKsef(Guid Id) : ICommand<FakturaZakupuKsefDto>, ITenantScoped;

internal sealed class PonowPlikFakturyKsefHandler(IKsefZakupyRepository zakupy, ITranslator translator, ICurrentUser user, TimeProvider time, IOptions<KsefOptions> options)
    : IRequestHandler<PonowPlikFakturyKsef, Result<FakturaZakupuKsefDto>>
{
    public async Task<Result<FakturaZakupuKsefDto>> Handle(PonowPlikFakturyKsef request, CancellationToken cancellationToken)
    {
        var teraz = time.GetUtcNow();
        var wynik = await ZmianaFakturyKsef.WykonajAsync(zakupy, translator, request.Id, f => f.PonowPobranie(teraz), cancellationToken).ConfigureAwait(false);
        if (wynik.IsSuccess && await zakupy.ImportAsync(Enum.Parse<SrodowiskoKsef>(wynik.Value.Srodowisko), cancellationToken).ConfigureAwait(false) is { } import && !import.CzyZajety(teraz))
        {
            import.Zlec(user.UserId?.Value, options.Value.Pobieranie.OdstepReczny, teraz);
        }

        return wynik;
    }
}

internal static class ZmianaFakturyKsef
{
    public static async Task<Result<FakturaZakupuKsefDto>> WykonajAsync(
        IKsefZakupyRepository zakupy, ITranslator translator, Guid id, Func<FakturaZakupuKsef, Result> zmiana, CancellationToken ct)
    {
        if (await zakupy.FakturaAsync(new FakturaZakupuKsefId(id), ct).ConfigureAwait(false) is not { } f)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        var wynik = zmiana(f);
        return wynik.IsFailure ? wynik.Error : FakturaZakupuKsefDto.Z(f, translator);
    }
}
