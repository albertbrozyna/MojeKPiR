using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Klucze reguł faktury VAT (ADR-073) — wartości wyłącznie w danych <c>Reguly/Dane/vat/*.json</c> (V-07, V-25 zweryfikowane 2026-12-18 w zakresie ADR).</summary>
public static class FakturaRuleKeys
{
    public static readonly RuleKey<ZasadyFakturyVat> Zasady = new("vat.zasady_faktury");

    public static readonly RuleKey<IReadOnlyList<PodstawaZwolnieniaVat>> PodstawyZwolnien = new("vat.podstawy_zwolnien");

    public static readonly RuleKey<decimal> LimitZwolnieniaPodmiotowego = new("vat.limit_zwolnienia_podmiotowego");
}

internal sealed class FakturaRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(FakturaRuleKeys.Zasady.Name, typeof(ZasadyFakturyVat), "Zasady wyliczeń i terminów faktury VAT (zaokrąglenia, metoda kwoty podatku, próg MPP, terminy wystawienia)", "zasady"),
        new(FakturaRuleKeys.PodstawyZwolnien.Name, typeof(IReadOnlyList<PodstawaZwolnieniaVat>), "Podstawy prawne zwolnienia od VAT do wskazania na fakturze", "słownik"),
        new(FakturaRuleKeys.LimitZwolnieniaPodmiotowego.Name, typeof(decimal), "Limit wartości sprzedaży dla zwolnienia podmiotowego (art. 113 ust. 1)", "PLN"),
    ];
}

public sealed record StronaFakturyDto(string Nazwa, string? Nip, string KodKraju, string AdresL1, string? AdresL2)
{
    internal static StronaFakturyDto? Z(StronaFaktury? s) => s is null ? null : new(s.Nazwa, s.Nip, s.KodKraju, s.AdresL1, s.AdresL2);

    internal StronaFaktury DoDomeny() => new(Nazwa ?? string.Empty, Nip, KodKraju ?? string.Empty, AdresL1 ?? string.Empty, AdresL2);
}

public sealed record PozycjaFakturyDane(string? Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string? StawkaVat, string? Pkwiu = null);

/// <summary>
/// Dane szkicu faktury (model wejściowy — bez statusu i numeru, ochrona przed mass assignment). Nabywca: <see cref="KontrahentId"/> (migawka danych
/// kontrahenta) albo jawne <see cref="Nabywca"/>; sprzedawca zawsze z profilu firmy.
/// </summary>
public sealed record FakturaDane(
    DateOnly DataWystawienia,
    DateOnly? DataSprzedazy,
    Guid? KontrahentId,
    StronaFakturyDto? Nabywca,
    string? MetodaLiczenia,
    string? MetodaSumowaniaVat,
    IReadOnlyList<PozycjaFakturyDane>? Pozycje,
    bool MechanizmPodzielonejPlatnosci = false,
    string? PodstawaZwolnieniaKod = null,
    string? PodstawaZwolnieniaPrzepis = null,
    DateOnly? TerminPlatnosci = null,
    string? Uwagi = null,
    IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null);

public sealed record PozycjaFakturyDto(
    int Lp, string Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string StawkaVat, decimal Wartosc, decimal? KwotaVat, string? Pkwiu);

public sealed record SumaStawkiDto(string StawkaVat, decimal Netto, decimal Vat, decimal Brutto);

public sealed record FakturaDto(
    Guid Id, string TypDokumentu, string Status, string? Numer, DateOnly DataWystawienia, DateOnly? DataSprzedazy, StronaFakturyDto? Sprzedawca,
    StronaFakturyDto? Nabywca, Guid? KontrahentId, string MetodaLiczenia, string MetodaSumowaniaVat, string Waluta, bool MechanizmPodzielonejPlatnosci,
    string? PodstawaZwolnieniaKod, string? PodstawaZwolnienia, DateOnly? TerminPlatnosci, string? Uwagi, IReadOnlyList<PozycjaFakturyDto> Pozycje,
    IReadOnlyList<SumaStawkiDto> Podsumowanie, decimal NettoRazem, decimal VatRazem, decimal BruttoRazem, DateTimeOffset UtworzonoO, DateTimeOffset? WystawionoO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    public bool Szkic => Status == nameof(StatusFaktury.Szkic);

    /// <summary>Ostrzeżenia (kody tłumaczeń) — np. termin wystawienia z art. 106i; nie blokują zapisu.</summary>
    public IReadOnlyList<string> Ostrzezenia { get; init; } = [];

    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    internal static FakturaDto Z(Faktura f) => new(
        f.Id.Value, f.TypDokumentu, f.Status.ToString(), f.Numer, f.DataWystawienia, f.DataSprzedazy, StronaFakturyDto.Z(f.Sprzedawca), StronaFakturyDto.Z(f.Nabywca),
        f.KontrahentId, f.MetodaLiczenia.ToString(), f.MetodaSumowaniaVat.ToString(), f.Waluta, f.MechanizmPodzielonejPlatnosci, f.PodstawaZwolnieniaKod,
        f.PodstawaZwolnienia, f.TerminPlatnosci, f.Uwagi,
        [.. f.Pozycje.Select(p => new PozycjaFakturyDto(p.Lp, p.Nazwa, p.Jednostka, p.Ilosc, p.CenaJednostkowa, p.StawkaVat, p.Wartosc, p.KwotaVat, p.Pkwiu))],
        [.. f.Podsumowanie.Select(s => new SumaStawkiDto(s.StawkaVat, s.Netto, s.Vat, s.Brutto))], f.NettoRazem, f.VatRazem, f.BruttoRazem, f.UtworzonoO, f.WystawionoO);
}

public sealed record KryteriaFaktur(
    string? Fraza, StatusFaktury? Status, string? TypDokumentu, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit,
    CustomFieldQuery? PolaWlasne = null);

public interface IFakturaRepository
{
    void Add(Faktura faktura);

    void Remove(Faktura faktura);

    Task<Faktura?> GetAsync(FakturaId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Faktura>> SearchAsync(KryteriaFaktur kryteria, CancellationToken cancellationToken);
}

public static class FakturySupport
{
    public const string TypZasobu = "faktura";
    public static readonly Error NieIstnieje = Error.NotFound("faktura.nie_istnieje", "Faktura nie istnieje.");

    internal static async Task<Result<(ZasadyFakturyVat Zasady, IReadOnlyList<string> Stawki, IReadOnlyList<PodstawaZwolnieniaVat> Podstawy)>> RegulyAsync(
        IRuleSetResolver reguly, DateOnly dzien, CancellationToken cancellationToken)
    {
        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var zasady = zestaw.Get(FakturaRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var stawki = zestaw.Get(RuleKeys.VatStawki);
        if (stawki.IsFailure)
        {
            return stawki.Error;
        }

        var podstawy = zestaw.Get(FakturaRuleKeys.PodstawyZwolnien);
        return podstawy.IsFailure ? podstawy.Error : (zasady.Value, stawki.Value, podstawy.Value);
    }

    /// <summary>Dzień reguł: data sprzedaży (obowiązek podatkowy), a gdy brak — data wystawienia.</summary>
    internal static DateOnly DzienRegul(DateOnly dataWystawienia, DateOnly? dataSprzedazy) => dataSprzedazy ?? dataWystawienia;

    internal static string Adres1(string? ulica, string? nrBudynku, string? nrLokalu, string? miejscowosc)
    {
        var nr = string.IsNullOrWhiteSpace(nrLokalu) ? nrBudynku : $"{nrBudynku}/{nrLokalu}";
        var baza = string.IsNullOrWhiteSpace(ulica) ? miejscowosc : ulica;
        return string.Join(' ', new[] { baza, nr }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
    }

    internal static string? Adres2(string? kodPocztowy, string? miejscowosc) =>
        string.Join(' ', new[] { kodPocztowy, miejscowosc }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim() is { Length: > 0 } s ? s : null;

    internal static StronaFaktury? Sprzedawca(FirmaProfilDto? firma)
    {
        var adres = firma?.AdresDzialalnosci ?? firma?.AdresSiedziby;
        return firma is null || adres is null
            ? null
            : new StronaFaktury(firma.NazwaPelna, firma.Nip, adres.Kraj, Adres1(adres.Ulica, adres.NrBudynku, adres.NrLokalu, adres.Miejscowosc), Adres2(adres.KodPocztowy, adres.Miejscowosc));
    }

    internal static StronaFaktury? Nabywca(KontrahentDto k) => k.Adres is not { } a
        ? null
        : new StronaFaktury(
            k.Nazwa, k.RodzajIdentyfikatora == "Nip" ? k.Identyfikator : null, a.Kraj, Adres1(a.Ulica, a.NrBudynku, a.NrLokalu, a.Miejscowosc), Adres2(a.KodPocztowy, a.Miejscowosc));

    /// <summary>Ostrzeżenia terminowe (art. 106i ust. 1 i 7, wartości z reguł) — informacja, nie blokada (wyjątki z art. 106i ust. 3–9 nie są modelowane).</summary>
    internal static IReadOnlyList<string> Ostrzezenia(FakturaDto f, ZasadyFakturyVat zasady)
    {
        var wynik = new List<string>();
        if (f.DataSprzedazy is { } sprzedaz)
        {
            var koniec = new DateOnly(sprzedaz.Year, sprzedaz.Month, 1).AddMonths(1).AddDays(zasady.DzienMiesiacaNastepnegoTerminuWystawienia - 1);
            if (f.DataWystawienia > koniec)
            {
                wynik.Add("faktura.ostrzezenie.termin_wystawienia");
            }

            if (f.DataWystawienia < sprzedaz.AddDays(-zasady.MaksDniWystawieniaPrzedSprzedaza))
            {
                wynik.Add("faktura.ostrzezenie.za_wczesnie");
            }
        }

        if (f.BruttoRazem > zasady.ProgMppNaleznoscOgolem && !f.MechanizmPodzielonejPlatnosci && f.Nabywca?.Nip is not null)
        {
            wynik.Add("faktura.ostrzezenie.mpp_do_sprawdzenia");
        }

        return wynik;
    }
}

/// <summary>Buduje dane domenowe z modelu wejściowego: sprzedawca z profilu firmy, nabywca z kontrahenta (migawka), stawki i podstawa zwolnienia z reguł.</summary>
internal sealed class FakturaBudowniczy(IFirmaRepository firmy, IKontrahenciQueries kontrahenci, IRuleSetResolver reguly)
{
    public async Task<Result<(DaneFaktury Dane, ZasadyFakturyVat Zasady)>> ZbudujAsync(FakturaDane d, CancellationToken ct)
    {
        var dzien = FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
        var r = await FakturySupport.RegulyAsync(reguly, dzien, ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var (zasady, stawki, podstawy) = r.Value;
        var bledy = new Dictionary<string, string[]>();
        var pozycje = d.Pozycje ?? [];
        for (var i = 0; i < pozycje.Count; i++)
        {
            var s = Faktura.NormalizujStawke(pozycje[i].StawkaVat);
            if (s is not null && !stawki.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)))
            {
                bledy[$"pozycje[{i}].stawkaVat"] = [$"Dozwolone klucze: {string.Join(", ", stawki)}."];
            }
        }

        string? podstawaKod = null;
        string? podstawa = null;
        if (!string.IsNullOrWhiteSpace(d.PodstawaZwolnieniaKod))
        {
            var def = podstawy.FirstOrDefault(p => string.Equals(p.Kod, d.PodstawaZwolnieniaKod.Trim(), StringComparison.OrdinalIgnoreCase));
            if (def is null)
            {
                bledy["podstawaZwolnieniaKod"] = [$"Dozwolone podstawy: {string.Join(", ", podstawy.Select(p => p.Kod))}."];
            }
            else if (def.WymagaUzupelnienia && string.IsNullOrWhiteSpace(d.PodstawaZwolnieniaPrzepis))
            {
                bledy["podstawaZwolnieniaPrzepis"] = ["Wskaż konkretny przepis (np. punkt art. 43 ust. 1)."];
            }
            else
            {
                podstawaKod = def.Kod;
                podstawa = def.WymagaUzupelnienia ? d.PodstawaZwolnieniaPrzepis!.Trim() : def.Przepis;
            }
        }

        StronaFaktury? nabywca = d.Nabywca?.DoDomeny();
        if (d.KontrahentId is { } kid)
        {
            if (await kontrahenci.MigawkaAsync(kid, ct).ConfigureAwait(false) is not { } k)
            {
                bledy["kontrahentId"] = ["Kontrahent nie istnieje."];
            }
            else if (FakturySupport.Nabywca(k) is not { } migawka)
            {
                bledy["kontrahentId"] = ["Kontrahent nie ma adresu — uzupełnij dane kontrahenta."];
            }
            else
            {
                nabywca = migawka;
            }
        }

        if (!Enum.TryParse<MetodaLiczeniaFaktury>(d.MetodaLiczenia ?? nameof(MetodaLiczeniaFaktury.OdNetto), true, out var metoda) || !Enum.IsDefined(metoda))
        {
            bledy["metodaLiczenia"] = ["Metoda liczenia: OdNetto lub OdBrutto."];
        }

        if (!Enum.TryParse<MetodaSumowaniaVat>(d.MetodaSumowaniaVat ?? zasady.MetodaVatDomyslna, true, out var sumowanie) || !Enum.IsDefined(sumowanie))
        {
            bledy["metodaSumowaniaVat"] = [$"Dozwolone metody: {string.Join(", ", zasady.MetodyVatDozwolone)}."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("faktura.niepoprawna", "Dane faktury są niepoprawne.", bledy);
        }

        var firma = await firmy.GetAsync(ct).ConfigureAwait(false);
        var sprzedawca = firma is null ? null : FakturySupport.Sprzedawca(FirmaProfilDto.Z(firma));
        var dane = new DaneFaktury(
            d.DataWystawienia, d.DataSprzedazy, sprzedawca, nabywca, d.KontrahentId, metoda, sumowanie,
            [.. pozycje.Select(p => new DanePozycjiFaktury(p.Nazwa, p.Jednostka, p.Ilosc, p.CenaJednostkowa, p.StawkaVat, p.Pkwiu))],
            d.MechanizmPodzielonejPlatnosci, podstawaKod, podstawa, d.TerminPlatnosci, d.Uwagi);
        return (dane, zasady);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record SzukajFaktur(
    string? Fraza, string? Status, string? Typ, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string? Sort, int? Limit, string? Kursor,
    IReadOnlyDictionary<string, string>? PolaWlasne = null)
    : IQuery<CursorPage<FakturaDto>>, ITenantScoped;

public sealed class SzukajFakturValidator : AbstractValidator<SzukajFaktur>
{
    public SzukajFakturValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusFaktury>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Status)).WithMessage("Status: Szkic lub Wystawiona.");
        RuleFor(x => x.Typ).MaximumLength(16);
        RuleFor(x => x).Must(x => x.Od is null || x.Do is null || x.Od <= x.Do).WithName("dataOd").WithMessage("Data od nie może być późniejsza niż data do.");
    }
}

internal sealed class SzukajFakturHandler(IFakturaRepository faktury, ICursorCodec cursors, ICustomFieldsService poleWlasne)
    : IRequestHandler<SzukajFaktur, Result<CursorPage<FakturaDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataWystawienia", "numer", "brutto", "utworzono"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<FakturaDto>>> Handle(SzukajFaktur request, CancellationToken cancellationToken)
    {
        var sort = SortSpec.Parse(request.Sort, Dozwolone, new SortField("dataWystawienia", true));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var filtry = await poleWlasne.ParseFiltersAsync(FakturaPolaWlasne.EntityType, request.PolaWlasne, cancellationToken).ConfigureAwait(false);
        if (filtry.IsFailure)
        {
            return filtry.Error;
        }

        StatusFaktury? status = Enum.TryParse<StatusFaktury>(request.Status, true, out var s) ? s : null;
        var kryteria = new KryteriaFaktur(
            request.Fraza?.Trim(), status, request.Typ?.Trim().ToUpperInvariant(), request.Od, request.Do, request.KontrahentId, pole.Name, pole.Descending, przesuniecie,
            page.Limit, filtry.Value);
        var wiersze = await faktury.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        string? next = wiersze.Count > page.Limit ? cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}") : null;
        var dtos = new List<FakturaDto>();
        foreach (var f in wiersze.Take(page.Limit))
        {
            dtos.Add(FakturaDto.Z(f) with { PolaWlasne = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, false, cancellationToken).ConfigureAwait(false) });
        }

        return new CursorPage<FakturaDto>(dtos, next);
    }
}

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PobierzFakture(Guid Id) : IQuery<FakturaDto>, ITenantScoped;

internal sealed class PobierzFaktureHandler(IFakturaRepository faktury, ICustomFieldsService poleWlasne, IRuleSetResolver reguly)
    : IRequestHandler<PobierzFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(PobierzFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        return await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

internal static class FakturaOdczyt
{
    public static async Task<FakturaDto> DtoAsync(Faktura f, ICustomFieldsService poleWlasne, IRuleSetResolver reguly, CancellationToken ct)
    {
        var dto = FakturaDto.Z(f) with { PolaWlasne = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, true, ct).ConfigureAwait(false) };
        var zestaw = await reguly.ForAsync(FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), ct).ConfigureAwait(false);
        var zasady = zestaw.Get(FakturaRuleKeys.Zasady);
        return zasady.IsSuccess ? dto with { Ostrzezenia = FakturySupport.Ostrzezenia(dto, zasady.Value) } : dto;
    }
}

/// <summary>Historia zmian faktury = wpisy dziennika audytu zasobu.</summary>
[RequiresPermission("faktury.odczyt")]
public sealed record HistoriaFaktury(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaFakturyHandler(IFakturaRepository faktury, IAuditLog audit) : IRequestHandler<HistoriaFaktury, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return FakturySupport.NieIstnieje;
        }

        var wpisy = await audit.QueryAsync(
            new AuditQuery(null, null, null, null, FakturySupport.TypZasobu, request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<AuditEntryDto>>.Success(wpisy);
    }
}

/// <summary>Podgląd wyliczeń bez zapisu (formularz SPA przelicza sumy na serwerze — jedno źródło prawdy dla zaokrągleń).</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PrzeliczFakture(FakturaDane Dane) : IQuery<FakturaDto>, ITenantScoped;

public sealed class PrzeliczFaktureValidator : AbstractValidator<PrzeliczFakture>
{
    public PrzeliczFaktureValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
}

internal sealed class PrzeliczFaktureHandler(FakturaBudowniczy budowniczy, ITenantContext tenant, TimeProvider time, IIdGenerator ids)
    : IRequestHandler<PrzeliczFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(PrzeliczFakture request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var f = Faktura.UtworzSzkic(new FakturaId(ids.NewId()), tenantId, FakturaVatTypDokumentu.KodTypu, zbudowane.Value.Dane, zbudowane.Value.Zasady, time.GetUtcNow());
        if (f.IsFailure)
        {
            return f.Error;
        }

        var dto = FakturaDto.Z(f.Value);
        return dto with { Ostrzezenia = FakturySupport.Ostrzezenia(dto, zbudowane.Value.Zasady) };
    }
}

// ---------- Komendy ----------

public sealed class FakturaDaneValidator : AbstractValidator<FakturaDane>
{
    public FakturaDaneValidator()
    {
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= Faktura.MaksymalnaLiczbaPozycji);
        RuleForEach(x => x.Pozycje).ChildRules(p =>
        {
            p.RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscPozycji);
            p.RuleFor(x => x.Jednostka).MaximumLength(Faktura.MaksymalnaDlugoscJednostki);
            p.RuleFor(x => x.Ilosc).GreaterThan(0).LessThanOrEqualTo(Faktura.MaksymalnaKwota);
            p.RuleFor(x => x.CenaJednostkowa).GreaterThanOrEqualTo(0).LessThanOrEqualTo(Faktura.MaksymalnaKwota);
            p.RuleFor(x => x.StawkaVat).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscStawki);
            p.RuleFor(x => x.Pkwiu).MaximumLength(16);
        });
        RuleFor(x => x.MetodaLiczenia).MaximumLength(16);
        RuleFor(x => x.MetodaSumowaniaVat).MaximumLength(16);
        RuleFor(x => x.PodstawaZwolnieniaKod).MaximumLength(32);
        RuleFor(x => x.PodstawaZwolnieniaPrzepis).MaximumLength(Faktura.MaksymalnaDlugoscPodstawy);
        RuleFor(x => x.Uwagi).MaximumLength(Faktura.MaksymalnaDlugoscUwag);
        RuleFor(x => x.Nabywca!.Nazwa).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscNazwy).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.KodKraju).NotEmpty().Length(2).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.AdresL1).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscAdresu).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.Nip).MaximumLength(32).When(x => x.Nabywca is not null);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UtworzFakture(FakturaDane Dane, string? Typ = null) : ICommand<FakturaDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzFaktureValidator : AbstractValidator<UtworzFakture>
{
    public UtworzFaktureValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
        RuleFor(x => x.Typ).MaximumLength(16);
    }
}

internal sealed class UtworzFaktureHandler(
    IFakturaRepository faktury, ITenantContext tenant, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne, FakturaBudowniczy budowniczy,
    RejestrTypowDokumentow typy, IRuleSetResolver reguly)
    : IRequestHandler<UtworzFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(UtworzFakture request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var typ = typy.Znajdz(request.Typ ?? FakturaVatTypDokumentu.KodTypu);
        if (typ is not { Agregat: AgregatyDokumentow.Faktura })
        {
            return Error.Validation("faktura.typ", "Nieznany typ dokumentu faktury.", new Dictionary<string, string[]> { ["typ"] = ["Typ spoza rejestru typów dokumentów."] });
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var nowa = Faktura.UtworzSzkic(new FakturaId(ids.NewId()), tenantId, typ.Kod, zbudowane.Value.Dane, zbudowane.Value.Zasady, time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        var f = nowa.Value;
        faktury.Add(f);
        var pola = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record ZmienFakture(Guid Id, FakturaDane Dane) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienFaktureValidator : AbstractValidator<ZmienFakture>
{
    public ZmienFaktureValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
}

internal sealed class ZmienFaktureHandler(IFakturaRepository faktury, ICustomFieldsService poleWlasne, FakturaBudowniczy budowniczy, IRuleSetResolver reguly)
    : IRequestHandler<ZmienFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(ZmienFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (f.Status != StatusFaktury.Szkic)
        {
            return Error.BusinessRule("faktura.wystawiona", "Faktura jest wystawiona — zmiana treści jest możliwa wyłącznie fakturą korygującą.");
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var wynik = f.Zmien(zbudowane.Value.Dane, zbudowane.Value.Zasady);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var pola = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Wystawienie: kontrola kompletności, nadanie numeru z serii typu (licznik z blokadą w transakcji komendy — rollback nie zostawia luki), zamrożenie treści.
/// Idempotentne przez <c>Idempotency-Key</c>; ponowne wystawienie bez klucza → 422 <c>faktura.wystawiona</c>.
/// </summary>
[RequiresPermission("faktury.wystaw")]
[AllowApiKey]
public sealed record WystawFakture(Guid Id) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WystawFaktureHandler(
    IFakturaRepository faktury, INumeracjaService numeracja, IRuleSetResolver reguly, TimeProvider time, ICustomFieldsService poleWlasne)
    : IRequestHandler<WystawFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(WystawFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var r = await FakturySupport.RegulyAsync(reguly, FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        // Najpierw kompletność, potem numer: błąd walidacji nie zużywa numeru (a i tak rollback transakcji cofa licznik).
        var gotowosc = f.SprawdzGotowoscDoWystawienia(r.Value.Zasady);
        if (gotowosc.IsFailure)
        {
            return gotowosc.Error;
        }

        var numer = await numeracja.NadajNumerAsync(f.TypDokumentu, f.DataWystawienia, cancellationToken).ConfigureAwait(false);
        if (numer.IsFailure)
        {
            return numer.Error;
        }

        var wynik = f.Wystaw(numer.Value, r.Value.Zasady, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UsunSzkicFaktury(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSzkicFakturyHandler(IFakturaRepository faktury) : IRequestHandler<UsunSzkicFaktury, Result>
{
    public async Task<Result> Handle(UsunSzkicFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var wynik = f.OznaczUsuniecieSzkicu();
        if (wynik.IsSuccess)
        {
            faktury.Remove(f);
        }

        return wynik;
    }
}

// ---------- Akcje, uprawnienia, nawigacja ----------

internal sealed class FakturaActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var baza = $"/api/v1/faktury/{f.Id}";
        const string Wystawiona = "Faktura jest wystawiona — zmiana tylko korektą.";
        yield return new ActionDefinition(new ResourceAction("edytuj", "Edytuj", "PUT", baza), "faktury.edycja", f.Szkic ? null : Wystawiona);
        yield return new ActionDefinition(new ResourceAction("wystaw", "Wystaw", "POST", $"{baza}/wystaw"), "faktury.wystaw", f.Szkic ? null : "Faktura jest już wystawiona.");
        yield return new ActionDefinition(new ResourceAction("usun", "Usuń szkic", "DELETE", baza), "faktury.edycja", f.Szkic ? null : Wystawiona);
    }
}

internal sealed class FakturaActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        FakturySupport.TypZasobu, "Faktura", typeof(FakturaDto), r => ((FakturaDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "faktury.edycja"),
            new ActionDescriptor("wystaw", "Wystaw", "faktury.wystaw"),
            new ActionDescriptor("usun", "Usuń szkic", "faktury.edycja"),
        ]);
}

internal sealed class FakturyPermissionProvider : IPermissionProvider
{
    public string Modul => "Faktury";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("faktury", "odczyt", "Podgląd faktur i typów dokumentów"),
        new("faktury", "edycja", "Tworzenie i edycja szkiców faktur, usuwanie szkiców"),
        new("faktury", "wystaw", "Wystawianie faktur (nadanie numeru, zamrożenie treści)"),
    ];
}

internal sealed class FakturyNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("faktury", "Faktury sprzedaży", "/faktury", "receipt_long", "faktury.odczyt", 5, "Dokumenty"),
    ];
}
