using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Reguly;

/// <summary>Definicja klucza reguły deklarowana przez moduł: typ wartości, opis, jednostka.</summary>
public sealed record RuleDefinition(string Klucz, Type TypWartosci, string Opis, string Jednostka);

/// <summary>Moduł deklaruje swoje klucze reguł (nowy moduł = nowa klasa + plik JSON z danymi, bez edycji rdzenia).</summary>
public interface IRuleDefinitionProvider
{
    IEnumerable<RuleDefinition> Definitions { get; }
}

/// <summary>Katalog definicji kluczy (budowany przy starcie; zduplikowany klucz to błąd startu).</summary>
public sealed class RuleDefinitionCatalog
{
    private readonly Dictionary<string, RuleDefinition> _byKey;

    public RuleDefinitionCatalog(IEnumerable<IRuleDefinitionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _byKey = [];
        foreach (var definition in providers.SelectMany(p => p.Definitions))
        {
            if (!_byKey.TryAdd(definition.Klucz, definition))
            {
                throw new InvalidOperationException($"Duplikat definicji reguły '{definition.Klucz}'.");
            }
        }
    }

    public IReadOnlyCollection<RuleDefinition> All => [.. _byKey.Values.OrderBy(d => d.Klucz, StringComparer.Ordinal)];

    public RuleDefinition? Find(string key) => _byKey.GetValueOrDefault(key);
}

/// <summary>Magazyn wartości reguł (tylko odczyt; zapis wyłącznie przez seeder w migratorze).</summary>
public interface IRuleStore
{
    Task<IReadOnlyList<WartoscReguly>> ListAsync(string? prefix, CancellationToken cancellationToken);
}

public sealed class RuleOptions
{
    public const string Section = "Reguly";

    /// <summary>Gdy <c>true</c>, wartość niezweryfikowana jest błędem (domyślnie włączone — produkcja nie korzysta z niezweryfikowanych przepisów).</summary>
    public bool WymagajWeryfikacji { get; set; } = true;

    /// <summary>
    /// Jak długo instancja trzyma tabelę reguł w pamięci (0 = bez bufora). Reguły zmienia wyłącznie polecenie <c>seed-rules</c> przy wdrożeniu, więc działająca
    /// instancja widzi nowe wartości najpóźniej po tym czasie.
    /// </summary>
    public int BuforSekundy { get; set; } = 60;
}

/// <summary>Zestaw reguł obowiązujących w danym dniu.</summary>
public interface IRuleSet
{
    DateOnly Data { get; }

    Result<T> Get<T>(RuleKey<T> key);
}

/// <summary>Rozwiązuje reguły na dzień zdarzenia/okresu (nie „dziś”). Brak wartości = błąd, nigdy wartość domyślna.</summary>
public interface IRuleSetResolver
{
    Task<IRuleSet> ForAsync(DateOnly data, CancellationToken cancellationToken);
}

public sealed record WartoscRegulyDto(
    string Klucz, string Wartosc, DateOnly ObowiazujeOd, DateOnly? ObowiazujeDo, ZrodloReguly Zrodlo, DateOnly? ZweryfikowanoDnia, string Status)
{
    public static WartoscRegulyDto From(WartoscReguly w) =>
        new(w.Klucz, w.WartoscJson, w.ObowiazujeOd, w.ObowiazujeDo, w.Zrodlo, w.ZweryfikowanoDnia, w.Status.ToString());
}

/// <summary>Zapytanie z buforowaniem (ostatni krok pipeline'u, SPEC §9.4).</summary>
public interface ICacheableQuery
{
    string CacheKey { get; }

    TimeSpan CacheDuration { get; }
}

[RequiresPermission("reguly.odczyt")]
public sealed record PobierzRegulyNaDzien(DateOnly Data, string? Prefiks) : IQuery<IReadOnlyList<WartoscRegulyDto>>, ITenantScoped, ICacheableQuery
{
    public string CacheKey => $"reguly:dzien:{Data:yyyy-MM-dd}:{Prefiks}";

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(10);
}

internal sealed class PobierzRegulyNaDzienHandler(IRuleStore store) : IRequestHandler<PobierzRegulyNaDzien, Result<IReadOnlyList<WartoscRegulyDto>>>
{
    public async Task<Result<IReadOnlyList<WartoscRegulyDto>>> Handle(PobierzRegulyNaDzien request, CancellationToken cancellationToken)
    {
        var all = await store.ListAsync(request.Prefiks, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WartoscRegulyDto> result = all.Where(w => w.Obowiazuje(request.Data)).OrderBy(w => w.Klucz, StringComparer.Ordinal).Select(WartoscRegulyDto.From).ToList();
        return Result<IReadOnlyList<WartoscRegulyDto>>.Success(result);
    }
}

[RequiresPermission("reguly.odczyt")]
public sealed record PobierzHistorieReguly(string Klucz) : IQuery<IReadOnlyList<WartoscRegulyDto>>, ITenantScoped, ICacheableQuery
{
    public string CacheKey => $"reguly:historia:{Klucz}";

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(10);
}

internal sealed class PobierzHistorieRegulyHandler(IRuleStore store, RuleDefinitionCatalog catalog) : IRequestHandler<PobierzHistorieReguly, Result<IReadOnlyList<WartoscRegulyDto>>>
{
    public async Task<Result<IReadOnlyList<WartoscRegulyDto>>> Handle(PobierzHistorieReguly request, CancellationToken cancellationToken)
    {
        if (catalog.Find(request.Klucz) is null)
        {
            return Error.NotFound("regula.nie_znaleziono", "Nie znaleziono reguły.");
        }

        var all = await store.ListAsync(request.Klucz, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WartoscRegulyDto> result = all.Where(w => w.Klucz == request.Klucz).OrderBy(w => w.ObowiazujeOd).Select(WartoscRegulyDto.From).ToList();
        return Result<IReadOnlyList<WartoscRegulyDto>>.Success(result);
    }
}

public sealed record DefinicjaRegulyDto(string Klucz, string Typ, string Opis, string Jednostka);

[RequiresPermission("reguly.odczyt")]
public sealed record KatalogKluczyRegul : IQuery<IReadOnlyList<DefinicjaRegulyDto>>, ITenantScoped, ICacheableQuery
{
    public string CacheKey => "reguly:katalog";

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(30);
}

internal sealed class KatalogKluczyRegulHandler(RuleDefinitionCatalog catalog) : IRequestHandler<KatalogKluczyRegul, Result<IReadOnlyList<DefinicjaRegulyDto>>>
{
    public Task<Result<IReadOnlyList<DefinicjaRegulyDto>>> Handle(KatalogKluczyRegul request, CancellationToken cancellationToken)
    {
        IReadOnlyList<DefinicjaRegulyDto> list = catalog.All.Select(d => new DefinicjaRegulyDto(d.Klucz, d.TypWartosci.Name, d.Opis, d.Jednostka)).ToList();
        return Task.FromResult(Result<IReadOnlyList<DefinicjaRegulyDto>>.Success(list));
    }
}

/// <summary>Pierwsze definicje kluczy (dane w <c>Reguly/Dane/vat</c> i <c>Reguly/Dane/ue</c>; wartości niezweryfikowane do czasu V-07).</summary>
internal sealed class CoreRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(RuleKeys.VatStawki.Name, typeof(IReadOnlyList<string>), "Dozwolone stawki VAT (procent lub oznaczenie: zw, np)", "procent"),
        new(RuleKeys.PanstwaCzlonkowskieUe.Name, typeof(IReadOnlyList<string>), "Państwa członkowskie UE (kody ISO 3166-1 alfa-2)", "kod kraju"),
    ];
}

/// <summary>Klucze reguł rdzenia — jedyne miejsce nazw kluczy w kodzie (wartości wyłącznie w danych).</summary>
public static class RuleKeys
{
    public static readonly RuleKey<IReadOnlyList<string>> VatStawki = new("vat.stawki");

    public static readonly RuleKey<IReadOnlyList<string>> PanstwaCzlonkowskieUe = new("ue.panstwa_czlonkowskie");
}

internal sealed class RuleSet(
    DateOnly data, IReadOnlyList<WartoscReguly> values, RuleDefinitionCatalog catalog, bool requireVerification, IRuleValueSerializer serializer) : IRuleSet
{
    public DateOnly Data => data;

    public Result<T> Get<T>(RuleKey<T> key)
    {
        var definition = catalog.Find(key.Name);
        if (definition is null || definition.TypWartosci != typeof(T))
        {
            return Error.Failure("regula.definicja", $"Brak definicji lub zły typ reguły '{key.Name}'.");
        }

        var resolved = HistoriaReguly.Rozwiaz(values, key.Name, data);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        if (requireVerification && resolved.Value.Status != StatusReguly.Zweryfikowana)
        {
            return Error.BusinessRule("regula.niezweryfikowana", $"Reguła '{key.Name}' na dzień {data:yyyy-MM-dd} nie jest zweryfikowana w źródle.");
        }

        return serializer.Deserialize<T>(resolved.Value.WartoscJson);
    }
}

/// <summary>Port deserializacji wartości reguły (implementacja JSON w Infrastructure — Application nie używa System.Text.Json).</summary>
public interface IRuleValueSerializer
{
    Result<T> Deserialize<T>(string json);
}

internal sealed class RuleSetResolver(
    IRuleStore store, RuleDefinitionCatalog catalog, Microsoft.Extensions.Options.IOptions<RuleOptions> options, IRuleValueSerializer serializer) : IRuleSetResolver
{
    public async Task<IRuleSet> ForAsync(DateOnly data, CancellationToken cancellationToken)
    {
        var values = await store.ListAsync(null, cancellationToken).ConfigureAwait(false);
        return new RuleSet(data, values, catalog, options.Value.WymagajWeryfikacji, serializer);
    }
}

/// <summary>Cache zapytań (implementacja w Infrastructure).</summary>
public interface IQueryCache
{
    bool TryGet<T>(string key, out T? value);

    void Set<T>(string key, T value, TimeSpan duration);
}

/// <summary>Buforuje wyniki zapytań <see cref="ICacheableQuery"/> (ostatni krok pipeline'u); tylko sukcesy.</summary>
[PipelineOrder(900)]
public sealed class QueryCachingBehavior<TRequest, TResponse>(IQueryCache cache) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Cacheable = typeof(ICacheableQuery).IsAssignableFrom(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!Cacheable)
        {
            return await next().ConfigureAwait(false);
        }

        var query = (ICacheableQuery)request;
        if (cache.TryGet<TResponse>(query.CacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var response = await next().ConfigureAwait(false);
        if (response is IOperationResult { IsSuccess: true })
        {
            cache.Set(query.CacheKey, response, query.CacheDuration);
        }

        return response;
    }
}

internal sealed class RulePermissionProvider : Tenancy.Permissions.IPermissionProvider
{
    public string Modul => "Reguly";

    public IEnumerable<Tenancy.Permissions.PermissionDefinition> Permissions =>
        [new("reguly", "odczyt", "Podgląd reguł podatkowych z historią i źródłami")];
}
