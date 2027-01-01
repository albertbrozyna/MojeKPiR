using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Katalog;

public sealed record PozycjaKataluguDane(
    string? Kod, string? Nazwa, RodzajPozycji Rodzaj, string? Jednostka, decimal CenaNetto, string? Waluta, string? StawkaVat,
    string? Pkwiu, string? Cn, string? Opis, IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null, string? StawkaRyczaltu = null, string? KodGtu = null)
{
    internal DanePozycjiKatalogu DoDomeny() => new(Kod, Nazwa, Rodzaj, Jednostka, CenaNetto, Waluta, StawkaVat, Pkwiu, Cn, Opis, StawkaRyczaltu, KodGtu);
}

public sealed record PozycjaKataloguDto(
    Guid Id, string Kod, string Nazwa, string Rodzaj, string Jednostka, decimal CenaNetto, string Waluta, string? StawkaVat, string? Pkwiu, string? Cn,
    string? Opis, bool Zarchiwizowana, DateTimeOffset UtworzonoO, string? StawkaRyczaltu = null, string? KodGtu = null)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => KatalogSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    /// <summary>Wartości aktywnych pól własnych tenanta (<c>null</c> — brak definicji); ustawiane przez handlery po odczycie z JSONB.</summary>
    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    internal static PozycjaKataloguDto Z(PozycjaKatalogu p) => new(
        p.Id.Value, p.Kod, p.Nazwa, p.Rodzaj.ToString(), p.Jednostka, p.CenaNetto, p.Waluta, p.StawkaVat, p.Pkwiu, p.Cn, p.Opis, p.Zarchiwizowana, p.UtworzonoO, p.StawkaRyczaltu, p.KodGtu);
}

public sealed record KryteriaKatalogu(
    string? Fraza, RodzajPozycji? Rodzaj, string? Jednostka, string? StawkaVat, bool Zarchiwizowane, string Sortowanie, bool Malejaco,
    int Pominiecie, int Limit, CustomFieldQuery? PolaWlasne = null, CustomFieldSort? PolaSort = null);

public interface IPozycjaKatalogRepository
{
    void Add(PozycjaKatalogu pozycja);

    Task<PozycjaKatalogu?> GetAsync(PozycjaKataloguId id, CancellationToken cancellationToken);

    /// <summary>Pozycja o danym (znormalizowanym) kodzie w bieżącym tenancie, także zarchiwizowana.</summary>
    Task<PozycjaKatalogu?> FindByKodAsync(string kod, PozycjaKataloguId? except, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy, by wykryć kolejną stronę).</summary>
    Task<IReadOnlyList<PozycjaKatalogu>> SearchAsync(KryteriaKatalogu kryteria, CancellationToken cancellationToken);
}

public static class KatalogSupport
{
    public const string TypZasobu = "pozycja-katalogu";
    public static readonly Error NieIstnieje = Error.NotFound("katalog.nie_istnieje", "Pozycja katalogu nie istnieje.");

    public static Error DuplikatKodu(PozycjaKatalogu istniejaca) =>
        Error.Conflict("katalog.duplikat_kodu", $"Pozycja o tym kodzie już istnieje (id: {istniejaca.Id.Value}).");

    public static async Task<Result> SprawdzStawkeRyczaltuAsync(Firmy.StawkiRyczaltu stawki, string? stawka, DateOnly dzien, CancellationToken cancellationToken) =>
        stawka is null || (await stawki.StawkiAsync(dzien, cancellationToken).ConfigureAwait(false)).Any(s => s.Kod == stawka)
            ? Result.Success()
            : Error.Validation(
                "katalog.stawka_ryczaltu", "Tej stawki ryczałtu nie ma w obowiązujących regułach.",
                new Dictionary<string, string[]> { ["stawkaRyczaltu"] = ["Nieznana stawka ryczałtu w tym roku."] });

    /// <summary>Kod ze słownika JPK_V7 obowiązującego w dniu <paramref name="dzien"/>.</summary>
    public static async Task<Result> SprawdzKodGtuAsync(IRuleSetResolver reguly, string? kod, DateOnly dzien, CancellationToken cancellationToken) =>
        kod is null || (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(Vat.Jpk.VatJpkRuleKeys.V7) is { IsSuccess: true } v7 && v7.Value.KodyTowarow.Contains(kod)
            ? Result.Success()
            : Error.Validation(
                "katalog.kod_gtu", "Tego kodu GTU nie ma w obowiązujących regułach.", new Dictionary<string, string[]> { ["kodGtu"] = ["Wybierz kod GTU z listy."] });

    /// <summary>
    /// Sprawdza, że klucz stawki należy do reguł <c>vat.stawki</c> obowiązujących w dniu <paramref name="dzien"/>. Żadna stawka nie jest zaszyta w kodzie;
    /// niezweryfikowana/niedostępna reguła daje błąd reguły (nie wartość domyślną).
    /// </summary>
    public static async Task<Result> SprawdzStawkeAsync(IRuleSetResolver reguly, string? stawka, DateOnly dzien, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stawka))
        {
            return Result.Success();
        }

        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var dozwolone = zestaw.Get(RuleKeys.VatStawki);
        if (dozwolone.IsFailure)
        {
            return dozwolone.Error;
        }

        var klucz = stawka.Trim();
        return dozwolone.Value.Any(s => string.Equals(s, klucz, StringComparison.OrdinalIgnoreCase))
            ? Result.Success()
            : Error.Validation(
                "katalog.stawka_vat", "Stawka VAT nie należy do stawek obowiązujących w danych reguł.",
                new Dictionary<string, string[]> { ["stawkaVat"] = [$"Dozwolone klucze: {string.Join(", ", dozwolone.Value)}."] });
    }

    public static async Task<Result> SprawdzJednostkeAsync(RejestrJednostek jednostki, string? jednostka, CancellationToken cancellationToken)
    {
        var klucz = jednostka?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(klucz) && !await jednostki.IstniejeAsync(klucz, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation(
                "katalog.jednostka", "Jednostka nie należy do słownika jednostek.",
                new Dictionary<string, string[]> { ["jednostka"] = ["Wybierz jednostkę ze słownika (GET /api/v1/katalog/jednostki)."] });
        }

        return Result.Success();
    }
}

// ---------- Zapytania ----------

[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record SzukajPozycjiKatalogu(
    string? Fraza, string? Rodzaj, string? Jednostka, string? StawkaVat, bool Zarchiwizowane, string? Sort, int? Limit, string? Kursor,
    IReadOnlyDictionary<string, string>? PolaWlasne = null)
    : IQuery<CursorPage<PozycjaKataloguDto>>, ITenantScoped;

public sealed class SzukajPozycjiKataloguValidator : AbstractValidator<SzukajPozycjiKatalogu>
{
    public SzukajPozycjiKataloguValidator()
    {
        // Ochrona przed kosztownymi zapytaniami: minimalna i maksymalna długość frazy.
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Rodzaj).Must(r => Enum.TryParse<RodzajPozycji>(r, true, out _)).When(x => !string.IsNullOrEmpty(x.Rodzaj)).WithMessage("Rodzaj: towar lub usluga.");
        RuleFor(x => x.Jednostka).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscJednostki);
        RuleFor(x => x.StawkaVat).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscStawki);
    }
}

internal sealed class SzukajPozycjiKataloguHandler(IPozycjaKatalogRepository pozycje, ICursorCodec cursors, ICustomFieldsService poleWlasne)
    : IRequestHandler<SzukajPozycjiKatalogu, Result<CursorPage<PozycjaKataloguDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["nazwa", "kod", "cena", "utworzono"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<PozycjaKataloguDto>>> Handle(SzukajPozycjiKatalogu request, CancellationToken cancellationToken)
    {
        var dozwolone = new HashSet<string>(Dozwolone, StringComparer.Ordinal);
        dozwolone.UnionWith(await poleWlasne.SortNamesAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false));
        var sort = SortSpec.Parse(request.Sort, dozwolone, new SortField("nazwa", false));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        // Kursor = podpisany (sort, przesunięcie); porządek (pole, id) jest stabilny, więc strony się nie powielają.
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var filtry = await poleWlasne.ParseFiltersAsync(KatalogPolaWlasne.EntityType, request.PolaWlasne, cancellationToken).ConfigureAwait(false);
        if (filtry.IsFailure)
        {
            return filtry.Error;
        }

        RodzajPozycji? rodzaj = Enum.TryParse<RodzajPozycji>(request.Rodzaj, true, out var r) ? r : null;
        var kryteria = new KryteriaKatalogu(
            request.Fraza?.Trim(), rodzaj, request.Jednostka?.Trim().ToLowerInvariant(), request.StawkaVat?.Trim().ToLowerInvariant(), request.Zarchiwizowane,
            pole.Name, pole.Descending, przesuniecie, page.Limit, filtry.Value,
            await poleWlasne.ResolveSortAsync(KatalogPolaWlasne.EntityType, pole.Name, cancellationToken).ConfigureAwait(false));
        var wiersze = await pozycje.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var strona = wiersze.Take(page.Limit).ToList();
        string? next = null;
        if (wiersze.Count > page.Limit)
        {
            next = cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}");
        }

        var dtos = new List<PozycjaKataloguDto>();
        foreach (var p in strona)
        {
            dtos.Add(PozycjaKataloguDto.Z(p) with { PolaWlasne = await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, false, cancellationToken).ConfigureAwait(false) });
        }

        return new CursorPage<PozycjaKataloguDto>(dtos, next);
    }
}

[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record PobierzPozycjeKatalogu(Guid Id) : IQuery<PozycjaKataloguDto>, ITenantScoped;

internal sealed class PobierzPozycjeKataloguHandler(IPozycjaKatalogRepository pozycje, ICustomFieldsService poleWlasne)
    : IRequestHandler<PobierzPozycjeKatalogu, Result<PozycjaKataloguDto>>
{
    public async Task<Result<PozycjaKataloguDto>> Handle(PobierzPozycjeKatalogu request, CancellationToken cancellationToken)
    {
        var p = await pozycje.GetAsync(new PozycjaKataloguId(request.Id), cancellationToken).ConfigureAwait(false);
        return p is null
            ? KatalogSupport.NieIstnieje
            : PozycjaKataloguDto.Z(p) with { PolaWlasne = await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, true, cancellationToken).ConfigureAwait(false) };
    }
}

/// <summary>Historia zmian pozycji = wpisy dziennika audytu zasobu (przed/po z maskowaniem), bez wymagania uprawnień audytora.</summary>
[RequiresPermission("katalog.odczyt")]
public sealed record HistoriaPozycjiKatalogu(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaPozycjiKataloguHandler(IPozycjaKatalogRepository pozycje, IAuditLog audit)
    : IRequestHandler<HistoriaPozycjiKatalogu, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaPozycjiKatalogu request, CancellationToken cancellationToken)
    {
        if (await pozycje.GetAsync(new PozycjaKataloguId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return KatalogSupport.NieIstnieje;
        }

        var wpisy = await audit.QueryAsync(
            new AuditQuery(null, null, null, null, KatalogSupport.TypZasobu, request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<AuditEntryDto>>.Success(wpisy);
    }
}

// ---------- Komendy ----------

[RequiresPermission("katalog.edycja")]
[AllowApiKey]
public sealed record UtworzPozycjeKatalogu(PozycjaKataluguDane Dane) : ICommand<PozycjaKataloguDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class PozycjaKataluguDaneValidator : AbstractValidator<PozycjaKataluguDane>
{
    public PozycjaKataluguDaneValidator()
    {
        RuleFor(x => x.Kod).NotEmpty().MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscKodu);
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Jednostka).NotEmpty().MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscJednostki);
        RuleFor(x => x.CenaNetto).InclusiveBetween(0, PozycjaKatalogu.MaksymalnaCena);
        RuleFor(x => x.Waluta).Length(3).When(x => !string.IsNullOrEmpty(x.Waluta));
        RuleFor(x => x.StawkaVat).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscStawki);
        RuleFor(x => x.KodGtu).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscKoduGtu);
        RuleFor(x => x.Pkwiu).MaximumLength(16);
        RuleFor(x => x.Cn).MaximumLength(10);
        RuleFor(x => x.Opis).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscOpisu);
    }
}

public sealed class UtworzPozycjeKataloguValidator : AbstractValidator<UtworzPozycjeKatalogu>
{
    public UtworzPozycjeKataloguValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PozycjaKataluguDaneValidator());
}

internal sealed class UtworzPozycjeKataloguHandler(
    IPozycjaKatalogRepository pozycje, ITenantContext tenant, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne, IRuleSetResolver reguly, RejestrJednostek jednostki,
    Firmy.StawkiRyczaltu stawkiRyczaltu)
    : IRequestHandler<UtworzPozycjeKatalogu, Result<PozycjaKataloguDto>>
{
    public async Task<Result<PozycjaKataloguDto>> Handle(UtworzPozycjeKatalogu request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var nowa = PozycjaKatalogu.Utworz(new PozycjaKataloguId(ids.NewId()), tenantId, request.Dane.DoDomeny(), time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        var p = nowa.Value;
        var slowniki = await SprawdzSlownikiAsync(p, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        if (await pozycje.FindByKodAsync(p.Kod, null, cancellationToken).ConfigureAwait(false) is { } istniejaca)
        {
            return KatalogSupport.DuplikatKodu(istniejaca);
        }

        pozycje.Add(p);
        var pola = await poleWlasne.ApplyAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : PozycjaKataloguDto.Z(p) with { PolaWlasne = await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, true, cancellationToken).ConfigureAwait(false) };
    }

    private async Task<Result> SprawdzSlownikiAsync(PozycjaKatalogu p, CancellationToken ct)
    {
        var jednostka = await KatalogSupport.SprawdzJednostkeAsync(jednostki, p.Jednostka, ct).ConfigureAwait(false);
        if (jednostka.IsFailure)
        {
            return jednostka;
        }

        var dzien = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var ryczalt = await KatalogSupport.SprawdzStawkeRyczaltuAsync(stawkiRyczaltu, p.StawkaRyczaltu, dzien, ct).ConfigureAwait(false);
        if (ryczalt.IsFailure)
        {
            return ryczalt;
        }

        var gtu = await KatalogSupport.SprawdzKodGtuAsync(reguly, p.KodGtu, dzien, ct).ConfigureAwait(false);
        return gtu.IsFailure ? gtu : await KatalogSupport.SprawdzStawkeAsync(reguly, p.StawkaVat, dzien, ct).ConfigureAwait(false);
    }
}

[RequiresPermission("katalog.edycja")]
[AllowApiKey]
public sealed record ZmienPozycjeKatalogu(Guid Id, PozycjaKataluguDane Dane) : ICommand<PozycjaKataloguDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KatalogSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienPozycjeKataloguValidator : AbstractValidator<ZmienPozycjeKatalogu>
{
    public ZmienPozycjeKataloguValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PozycjaKataluguDaneValidator());
}

internal sealed class ZmienPozycjeKataloguHandler(
    IPozycjaKatalogRepository pozycje, ICustomFieldsService poleWlasne, IRuleSetResolver reguly, RejestrJednostek jednostki, TimeProvider time,
    Firmy.StawkiRyczaltu stawkiRyczaltu)
    : IRequestHandler<ZmienPozycjeKatalogu, Result<PozycjaKataloguDto>>
{
    public async Task<Result<PozycjaKataloguDto>> Handle(ZmienPozycjeKatalogu request, CancellationToken cancellationToken)
    {
        var p = await pozycje.GetAsync(new PozycjaKataloguId(request.Id), cancellationToken).ConfigureAwait(false);
        if (p is null)
        {
            return KatalogSupport.NieIstnieje;
        }

        var poprzedniaStawka = p.StawkaVat;
        var poprzedniaRyczaltu = p.StawkaRyczaltu;
        var poprzedniaJednostka = p.Jednostka;
        var poprzedniKodGtu = p.KodGtu;
        var wynik = p.Zmien(request.Dane.DoDomeny());
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        // Niezmieniona wartość nie jest walidowana ponownie (przepis/słownik mógł się zmienić od zapisu pozycji).
        if (p.Jednostka != poprzedniaJednostka)
        {
            var jednostka = await KatalogSupport.SprawdzJednostkeAsync(jednostki, p.Jednostka, cancellationToken).ConfigureAwait(false);
            if (jednostka.IsFailure)
            {
                return jednostka.Error;
            }
        }

        if (p.StawkaVat != poprzedniaStawka)
        {
            var stawka = await KatalogSupport.SprawdzStawkeAsync(reguly, p.StawkaVat, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
            if (stawka.IsFailure)
            {
                return stawka.Error;
            }
        }

        if (p.StawkaRyczaltu != poprzedniaRyczaltu)
        {
            var ryczalt = await KatalogSupport.SprawdzStawkeRyczaltuAsync(stawkiRyczaltu, p.StawkaRyczaltu, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
            if (ryczalt.IsFailure)
            {
                return ryczalt.Error;
            }
        }

        if (p.KodGtu != poprzedniKodGtu)
        {
            var gtu = await KatalogSupport.SprawdzKodGtuAsync(reguly, p.KodGtu, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
            if (gtu.IsFailure)
            {
                return gtu.Error;
            }
        }

        if (await pozycje.FindByKodAsync(p.Kod, p.Id, cancellationToken).ConfigureAwait(false) is { } istniejaca)
        {
            return KatalogSupport.DuplikatKodu(istniejaca);
        }

        var pola = await poleWlasne.ApplyAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : PozycjaKataloguDto.Z(p) with { PolaWlasne = await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, true, cancellationToken).ConfigureAwait(false) };
    }
}

[RequiresPermission("katalog.edycja")]
[AllowApiKey]
public sealed record ArchiwizujPozycjeKatalogu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KatalogSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ArchiwizujPozycjeKataloguHandler(IPozycjaKatalogRepository pozycje) : IRequestHandler<ArchiwizujPozycjeKatalogu, Result>
{
    public async Task<Result> Handle(ArchiwizujPozycjeKatalogu request, CancellationToken cancellationToken) =>
        await pozycje.GetAsync(new PozycjaKataloguId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? p.Archiwizuj()
            : KatalogSupport.NieIstnieje;
}

[RequiresPermission("katalog.edycja")]
[AllowApiKey]
public sealed record PrzywrocPozycjeKatalogu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KatalogSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocPozycjeKataloguHandler(IPozycjaKatalogRepository pozycje) : IRequestHandler<PrzywrocPozycjeKatalogu, Result>
{
    public async Task<Result> Handle(PrzywrocPozycjeKatalogu request, CancellationToken cancellationToken) =>
        await pozycje.GetAsync(new PozycjaKataloguId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? p.Przywroc()
            : KatalogSupport.NieIstnieje;
}

// ---------- Akcje, uprawnienia, nawigacja ----------

internal sealed class PozycjaKataloguActionProvider : IActionProvider<PozycjaKataloguDto>
{
    public IEnumerable<ActionDefinition> GetActions(PozycjaKataloguDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var baza = $"/api/v1/katalog/{p.Id}";
        yield return new ActionDefinition(
            new ResourceAction("edytuj", "Edytuj", "PUT", baza), "katalog.edycja", p.Zarchiwizowana ? "Pozycja jest zarchiwizowana." : null);
        yield return p.Zarchiwizowana
            ? new ActionDefinition(new ResourceAction("przywroc", "Przywróć", "POST", $"{baza}/przywroc"), "katalog.edycja")
            : new ActionDefinition(new ResourceAction("archiwizuj", "Archiwizuj", "POST", $"{baza}/archiwizuj"), "katalog.edycja");
    }
}

/// <summary>Opis typu zasobu „pozycja-katalogu” dla katalogu akcji i dostosowań przycisków (kody zgodne z <see cref="PozycjaKataloguActionProvider"/>).</summary>
internal sealed class PozycjaKataloguActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KatalogSupport.TypZasobu, "Pozycja katalogu", typeof(PozycjaKataloguDto), r => ((PozycjaKataloguDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "katalog.edycja"),
            new ActionDescriptor("archiwizuj", "Archiwizuj", "katalog.edycja"),
            new ActionDescriptor("przywroc", "Przywróć", "katalog.edycja"),
        ]);
}

internal sealed class KatalogPermissionProvider : IPermissionProvider
{
    public string Modul => "Katalog";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("katalog", "odczyt", "Podgląd katalogu towarów i usług"),
        new("katalog", "edycja", "Tworzenie i edycja pozycji katalogu, archiwizacja"),
    ];
}

internal sealed class KatalogNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("katalog", "Katalog towarów i usług", "/katalog", "inventory", "katalog.odczyt", 34, "Dane"),
    ];
}
