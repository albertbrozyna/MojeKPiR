using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Forma płatności; kolejne (także z pluginu) dochodzą rejestracją w DI. Nazwa pochodzi z tłumaczenia <c>platnosc.forma.&lt;kod&gt;</c>.</summary>
public sealed record FormaPlatnosci(string Kod, int Kolejnosc, bool DoWyboru = true, bool PozaRachunkiem = false)
{
    public const string Kompensata = "kompensata";
    public const string Inna = "inna";
}

public sealed record AlokacjaPlatnosciDto(Guid RozrachunekId, string? Numer, decimal Kwota);

public sealed record PlatnoscDto(
    Guid Id, string Kierunek, string Zrodlo, DateOnly Data, decimal Kwota, string Waluta, string Forma, Guid? KontrahentId, string? KontrahentNazwa, string? Opis, decimal Nierozliczono,
    Guid? KompensataId, bool Anulowana, string? PowodAnulowania, DateTimeOffset UtworzonoO, IReadOnlyList<AlokacjaPlatnosciDto> Alokacje, decimal? Kurs = null)
{
    /// <summary>Ostrzeżenia w języku użytkownika; tylko w szczegółach i po zapisie.</summary>
    public IReadOnlyList<string> Ostrzezenia { get; init; } = [];

    internal static PlatnoscDto Z(Platnosc p, IReadOnlyCollection<Rozrachunek>? rozrachunki = null) => new(
        p.Id.Value, p.Kierunek.ToString(), p.Zrodlo.ToString(), p.Data, p.Kwota, p.Waluta, p.Forma, p.KontrahentId, p.KontrahentNazwa, p.Opis, p.Nierozliczono, p.KompensataId, p.Anulowana,
        p.PowodAnulowania, p.UtworzonoO,
        [.. p.Alokacje.Select(a => new AlokacjaPlatnosciDto(a.RozrachunekId.Value, rozrachunki?.FirstOrDefault(r => r.Id == a.RozrachunekId)?.Numer, a.Kwota))], p.Kurs);
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record SzukajPlatnosci(
    string? Fraza, string? Kierunek, bool? Nierozliczone, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string? Sort, int? Limit, string? Kursor)
    : IQuery<CursorPage<PlatnoscDto>>, ITenantScoped;

public sealed class SzukajPlatnosciValidator : AbstractValidator<SzukajPlatnosci>
{
    public SzukajPlatnosciValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Kierunek).Must(s => Enum.TryParse<KierunekPlatnosci>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Kierunek)).WithMessage("Kierunek: Wplyw lub Wyplyw.");
    }
}

internal sealed class SzukajPlatnosciHandler(IRozrachunkiRepository rozrachunki, ICursorCodec cursors) : IRequestHandler<SzukajPlatnosci, Result<CursorPage<PlatnoscDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["data", "kwota"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<PlatnoscDto>>> Handle(SzukajPlatnosci request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("data", true), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var (pole, przesuniecie, s) = strona.Value;
        var wiersze = await rozrachunki.SzukajAsync(
            new KryteriaPlatnosci(
                request.Fraza?.Trim(), Enum.TryParse<KierunekPlatnosci>(request.Kierunek, true, out var k) ? k : null, request.Nierozliczone, request.Od, request.Do, request.KontrahentId,
                pole.Name, pole.Descending, przesuniecie, s.Limit),
            cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, p => PlatnoscDto.Z(p));
    }
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record PobierzPlatnosc(Guid Id) : IQuery<PlatnoscDto>, ITenantScoped;

internal sealed class PobierzPlatnoscHandler(IRozrachunkiRepository rozrachunki, OstrzezeniaPlatnosci ostrzezenia) : IRequestHandler<PobierzPlatnosc, Result<PlatnoscDto>>
{
    public async Task<Result<PlatnoscDto>> Handle(PobierzPlatnosc request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.PlatnoscAsync(new PlatnoscId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return RozrachunkiSupport.PlatnoscNieIstnieje;
        }

        var przypisane = await rozrachunki.RozrachunkiAsync([.. p.Alokacje.Select(a => a.RozrachunekId)], cancellationToken).ConfigureAwait(false);
        return PlatnoscDto.Z(p, przypisane) with { Ostrzezenia = await ostrzezenia.WszystkieAsync(p, przypisane, cancellationToken).ConfigureAwait(false) };
    }
}

public sealed record AlokacjaDane(Guid RozrachunekId, decimal? Kwota = null);

/// <summary>
/// Płatność do zapisania. <see cref="Alokacje"/> — rozrachunki, które opłaca (bez kwoty: tyle, ile się da); <see cref="Automatycznie"/> — reszta idzie na najstarsze otwarte
/// rozrachunki tego kontrahenta.
/// </summary>
public sealed record PlatnoscDane(
    string? Kierunek, DateOnly? Data, decimal? Kwota, string? Waluta, string? Forma, Guid? KontrahentId, string? KontrahentNazwa, string? Opis, IReadOnlyList<AlokacjaDane>? Alokacje = null,
    bool Automatycznie = false, decimal? Kurs = null);

[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record ZarejestrujPlatnosc(PlatnoscDane Dane) : ICommand<PlatnoscDto>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class ZarejestrujPlatnoscValidator : AbstractValidator<ZarejestrujPlatnosc>
{
    private const int MaksymalnieAlokacji = 100;

    public ZarejestrujPlatnoscValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Kierunek).Must(s => Enum.TryParse<KierunekPlatnosci>(s, true, out _)).OverridePropertyName("kierunek").WithMessage("Kierunek: Wplyw lub Wyplyw.");
            RuleFor(x => x.Dane.Data).NotNull().OverridePropertyName("data");
            RuleFor(x => x.Dane.Kwota).NotNull().OverridePropertyName("kwota");
            RuleFor(x => x.Dane.Waluta).Matches("^[A-Za-z]{3}$").When(x => !string.IsNullOrEmpty(x.Dane.Waluta)).OverridePropertyName("waluta");
            RuleFor(x => x.Dane.Alokacje!.Count).LessThanOrEqualTo(MaksymalnieAlokacji).When(x => x.Dane.Alokacje is not null).OverridePropertyName("alokacje");
        });
    }
}

/// <summary>Wspólne przypisywanie płatności — używane przez zapis ręczny, dokumenty i (później) wyciągi bankowe.</summary>
public sealed class PrzypisywaniePlatnosci(IRozrachunkiRepository rozrachunki)
{
    /// <summary>Przypisuje płatność do wskazanych rozrachunków; bez kwoty — ile pozwala saldo i wolne środki.</summary>
    public async Task<Result<IReadOnlyList<Rozrachunek>>> WskazaneAsync(Platnosc p, IReadOnlyList<AlokacjaDane> alokacje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(alokacje);
        var zrodlo = (await rozrachunki.RozrachunkiAsync([.. alokacje.Select(a => new RozrachunekId(a.RozrachunekId)).Distinct()], ct).ConfigureAwait(false)).ToDictionary(r => r.Id.Value);
        foreach (var a in alokacje)
        {
            if (!zrodlo.TryGetValue(a.RozrachunekId, out var r))
            {
                return RozrachunkiSupport.NieIstnieje;
            }

            var wynik = p.Przypisz(r, a.Kwota ?? Math.Min(p.Nierozliczono, Math.Abs(r.Saldo)));
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }
        }

        return Result<IReadOnlyList<Rozrachunek>>.Success([.. zrodlo.Values]);
    }

    /// <summary>Wolne środki na najstarsze otwarte rozrachunki kontrahenta z płatności.</summary>
    public async Task<IReadOnlyList<Rozrachunek>> NajstarszeAsync(Platnosc p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (p.KontrahentId is not { } kontrahent)
        {
            return [];
        }

        var uzyte = new List<Rozrachunek>();
        foreach (var r in (await rozrachunki.OtwarteAsync(kontrahent, ct).ConfigureAwait(false)).Where(r => r.Waluta == p.Waluta && r.Splaca(p.Kierunek) && r.Saldo > 0m))
        {
            if (p.Nierozliczono == 0m)
            {
                break;
            }

            if (p.Przypisz(r, Math.Min(p.Nierozliczono, r.Saldo)).IsSuccess)
            {
                uzyte.Add(r);
            }
        }

        return uzyte;
    }
}

internal sealed class ZarejestrujPlatnoscHandler(
    IRozrachunkiRepository rozrachunki, IKontrahentRepository kontrahenci, PrzypisywaniePlatnosci przypisywanie, IEnumerable<FormaPlatnosci> formy, ITenantContext tenant, IIdGenerator ids,
    IBusinessCalendar kalendarz, OstrzezeniaPlatnosci ostrzezenia, TimeProvider time) : IRequestHandler<ZarejestrujPlatnosc, Result<PlatnoscDto>>
{
    public async Task<Result<PlatnoscDto>> Handle(ZarejestrujPlatnosc request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        if (d.Data > kalendarz.Today())
        {
            return Pole("data", "Dzień płatności nie może być w przyszłości.");
        }

        var forma = string.IsNullOrEmpty(d.Forma) ? FormaPlatnosci.Inna : d.Forma;
        if (!formy.Any(f => f.DoWyboru && f.Kod == forma))
        {
            return Pole("forma", "Nieznana forma płatności.");
        }

        // Kontrahent i waluta wynikają z pierwszego opłacanego rozrachunku, gdy użytkownik ich nie podał.
        var pierwszy = d.Alokacje is { Count: > 0 } a ? await rozrachunki.RozrachunekAsync(new RozrachunekId(a[0].RozrachunekId), cancellationToken).ConfigureAwait(false) : null;
        var kontrahentId = d.KontrahentId ?? (string.IsNullOrWhiteSpace(d.KontrahentNazwa) ? pierwszy?.KontrahentId : null);
        var strona = await StronaPlatnosci.UstalAsync(kontrahenci, kontrahentId, d.KontrahentNazwa ?? pierwszy?.KontrahentNazwa, cancellationToken).ConfigureAwait(false);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var p = Platnosc.Zarejestruj(
            new PlatnoscId(ids.NewId()), tenant.Current!.Value,
            new DanePlatnosci(
                Enum.Parse<KierunekPlatnosci>(d.Kierunek!, true), d.Data!.Value, d.Kwota!.Value, string.IsNullOrEmpty(d.Waluta) ? pierwszy?.Waluta ?? Faktura.WalutaKrajowa : d.Waluta, forma,
                kontrahentId, strona.Value.Nazwa, d.Opis, ZrodloPlatnosci.Reczna, Kurs: d.Kurs),
            time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        var uzyte = new List<Rozrachunek>();
        if (d.Alokacje is { Count: > 0 } wskazane)
        {
            var wynik = await przypisywanie.WskazaneAsync(p.Value, wskazane, cancellationToken).ConfigureAwait(false);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }

            uzyte.AddRange(wynik.Value);
        }

        if (d.Automatycznie)
        {
            uzyte.AddRange(await przypisywanie.NajstarszeAsync(p.Value, cancellationToken).ConfigureAwait(false));
        }

        rozrachunki.Add(p.Value);
        return PlatnoscDto.Z(p.Value, uzyte) with { Ostrzezenia = await ostrzezenia.WszystkieAsync(p.Value, uzyte, cancellationToken).ConfigureAwait(false) };
    }

    private static Error Pole(string pole, string opis) => Error.Validation("platnosc.nieprawidlowa", "Dane płatności są nieprawidłowe.", new Dictionary<string, string[]> { [pole] = [opis] });
}

[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record PrzypiszPlatnosc(Guid Id, AlokacjaDane Dane) : ICommand<PlatnoscDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RozrachunkiSupport.TypPlatnosci;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class PrzypiszPlatnoscValidator : AbstractValidator<PrzypiszPlatnosc>
{
    public PrzypiszPlatnoscValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class PrzypiszPlatnoscHandler(IRozrachunkiRepository rozrachunki, PrzypisywaniePlatnosci przypisywanie) : IRequestHandler<PrzypiszPlatnosc, Result<PlatnoscDto>>
{
    public async Task<Result<PlatnoscDto>> Handle(PrzypiszPlatnosc request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.PlatnoscAsync(new PlatnoscId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return RozrachunkiSupport.PlatnoscNieIstnieje;
        }

        var wynik = await przypisywanie.WskazaneAsync(p, [request.Dane], cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : PlatnoscDto.Z(p, await rozrachunki.RozrachunkiAsync([.. p.Alokacje.Select(a => a.RozrachunekId)], cancellationToken).ConfigureAwait(false));
    }
}

[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record CofnijPrzypisanie(Guid Id, Guid RozrachunekId) : ICommand<PlatnoscDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RozrachunkiSupport.TypPlatnosci;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class CofnijPrzypisanieHandler(IRozrachunkiRepository rozrachunki) : IRequestHandler<CofnijPrzypisanie, Result<PlatnoscDto>>
{
    public async Task<Result<PlatnoscDto>> Handle(CofnijPrzypisanie request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.PlatnoscAsync(new PlatnoscId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return RozrachunkiSupport.PlatnoscNieIstnieje;
        }

        if (await rozrachunki.RozrachunekAsync(new RozrachunekId(request.RozrachunekId), cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return RozrachunkiSupport.NieIstnieje;
        }

        var wynik = p.Cofnij(r);
        return wynik.IsFailure
            ? wynik.Error
            : PlatnoscDto.Z(p, await rozrachunki.RozrachunkiAsync([.. p.Alokacje.Select(a => a.RozrachunekId)], cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Anuluje płatność i zwalnia jej przypisania; potrącenie znika po obu stronach.</summary>
[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record AnulujPlatnosc(Guid Id, string? Powod) : ICommand<PlatnoscDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RozrachunkiSupport.TypPlatnosci;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class AnulujPlatnoscValidator : AbstractValidator<AnulujPlatnosc>
{
    public AnulujPlatnoscValidator() => RuleFor(x => x.Powod).NotEmpty().MaximumLength(Platnosc.MaksymalnaDlugoscOpisu);
}

internal sealed class AnulujPlatnoscHandler(IRozrachunkiRepository rozrachunki) : IRequestHandler<AnulujPlatnosc, Result<PlatnoscDto>>
{
    public async Task<Result<PlatnoscDto>> Handle(AnulujPlatnosc request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.PlatnoscAsync(new PlatnoscId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return RozrachunkiSupport.PlatnoscNieIstnieje;
        }

        foreach (var strona in p.KompensataId is { } k ? await rozrachunki.KompensataAsync(k, cancellationToken).ConfigureAwait(false) : [p])
        {
            var wynik = strona.Anuluj(await rozrachunki.RozrachunkiAsync([.. strona.Alokacje.Select(a => a.RozrachunekId)], cancellationToken).ConfigureAwait(false), request.Powod!);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }
        }

        return PlatnoscDto.Z(p);
    }
}

/// <summary>Potrącenie należności ze zobowiązaniem tego samego kontrahenta; bez kwoty — do wysokości mniejszego salda.</summary>
[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record KompensujRozrachunki(Guid NaleznoscId, Guid ZobowiazanieId, DateOnly? Data, decimal? Kwota, string? Opis) : ICommand<IReadOnlyList<PlatnoscDto>>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class KompensujRozrachunkiValidator : AbstractValidator<KompensujRozrachunki>
{
    public KompensujRozrachunkiValidator()
    {
        RuleFor(x => x.Data).NotNull();
        RuleFor(x => x.Opis).MaximumLength(Platnosc.MaksymalnaDlugoscOpisu);
    }
}

internal sealed class KompensujRozrachunkiHandler(IRozrachunkiRepository rozrachunki, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<KompensujRozrachunki, Result<IReadOnlyList<PlatnoscDto>>>
{
    public async Task<Result<IReadOnlyList<PlatnoscDto>>> Handle(KompensujRozrachunki request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.RozrachunekAsync(new RozrachunekId(request.NaleznoscId), cancellationToken).ConfigureAwait(false) is not { } n
            || await rozrachunki.RozrachunekAsync(new RozrachunekId(request.ZobowiazanieId), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return RozrachunkiSupport.NieIstnieje;
        }

        if (request.Data > kalendarz.Today())
        {
            return Error.Validation("platnosc.nieprawidlowa", "Dane płatności są nieprawidłowe.", new Dictionary<string, string[]> { ["data"] = ["Dzień płatności nie może być w przyszłości."] });
        }

        var tenSam = (n.KontrahentId is not null && n.KontrahentId == z.KontrahentId) || (n.KontrahentNip is not null && n.KontrahentNip == z.KontrahentNip);
        if (n.Rodzaj != RodzajRozrachunku.Naleznosc || z.Rodzaj != RodzajRozrachunku.Zobowiazanie || !tenSam)
        {
            return Error.BusinessRule("rozrachunek.kompensata", "Potrącić można należność ze zobowiązaniem wobec tego samego kontrahenta.");
        }

        var kwota = request.Kwota ?? Math.Min(n.Saldo, z.Saldo);
        if (kwota <= 0m)
        {
            return Error.BusinessRule("rozrachunek.kierunek", "Rozrachunek nie ma już kwoty do zapłaty.");
        }

        var kompensata = ids.NewId();
        var wynik = new List<PlatnoscDto>();
        foreach (var (r, kierunek) in new[] { (n, KierunekPlatnosci.Wplyw), (z, KierunekPlatnosci.Wyplyw) })
        {
            var p = Platnosc.Zarejestruj(
                new PlatnoscId(ids.NewId()), tenant.Current!.Value,
                new DanePlatnosci(
                    kierunek, request.Data!.Value, kwota, r.Waluta, FormaPlatnosci.Kompensata, r.KontrahentId, r.KontrahentNazwa, request.Opis, ZrodloPlatnosci.Kompensata, kompensata),
                time.GetUtcNow());
            var przypisanie = p.IsFailure ? Result.Failure(p.Error) : p.Value.Przypisz(r, kwota);
            if (przypisanie.IsFailure)
            {
                return przypisanie.Error;
            }

            rozrachunki.Add(p.Value);
            wynik.Add(PlatnoscDto.Z(p.Value, [r]));
        }

        return n.Waluta == z.Waluta ? Result<IReadOnlyList<PlatnoscDto>>.Success(wynik) : Error.BusinessRule("platnosc.inna_waluta", "Płatność i rozrachunek mają różne waluty.");
    }
}
