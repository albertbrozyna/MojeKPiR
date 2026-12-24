namespace MojeKpir.Application.Demo;

/// <summary>Błąd wywołania API podczas wgrywania danych demo.</summary>
public sealed class DemoSeedException(string message) : Exception(message);

/// <summary>Klient publicznego API związany z tokenem właściciela demo (w kontekście demo-firmy); implementacja HTTP leży w warstwie Api.</summary>
public interface IDemoApi
{
    /// <summary>POST JSON; zwraca <c>id</c> utworzonego zasobu (lub <see cref="Guid.Empty"/>, gdy odpowiedź go nie ma). Błąd HTTP = <see cref="DemoSeedException"/>.</summary>
    Task<Guid> PostAsync(string path, object? body, CancellationToken cancellationToken);

    /// <summary>PUT JSON; zwraca <c>id</c> zmienionego zasobu (lub <see cref="Guid.Empty"/>).</summary>
    Task<Guid> PutAsync(string path, object body, CancellationToken cancellationToken);

    /// <summary>GET listy; zwraca liczbę elementów tablicy <paramref name="arrayProperty"/> w odpowiedzi.</summary>
    Task<int> CountAsync(string path, string arrayProperty, CancellationToken cancellationToken);

    /// <summary>POST bez treści (np. wykonanie raportu); zwraca liczbę elementów tablicy <paramref name="arrayProperty"/> w odpowiedzi.</summary>
    Task<int> PostCountAsync(string path, string arrayProperty, CancellationToken cancellationToken);

    /// <summary>POST multipart z jednym plikiem i polami tekstowymi; zwraca <c>id</c> utworzonego zasobu.</summary>
    Task<Guid> UploadAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Otwiera sesję demo: logowanie właściciela, utworzenie firmy i przełączenie kontekstu — wszystko publicznym API.</summary>
public interface IDemoApiFactory
{
    Task<(IDemoApi Api, Guid TenantId)> OpenAsync(HttpClient client, string email, string password, string tenantName, CancellationToken cancellationToken);
}

/// <summary>Kontekst dostawców danych demo: klient API w kontekście firmy demo i deterministyczny generator.</summary>
public sealed class DemoContext(IDemoApi api, Guid tenantId, int seed)
{
    public Guid TenantId { get; } = tenantId;

    /// <summary>Klient publicznego API (obowiązują uprawnienia, walidacja, izolacja tenanta i audyt).</summary>
    public IDemoApi Api { get; } = api;

    /// <summary>Deterministyczny generator (to samo ziarno = te same dane).</summary>
    public Random Random { get; } = new(seed);

    /// <summary>Współdzielone dane między dostawcami (np. identyfikatory kontrahentów).</summary>
    public IDictionary<string, object> Items { get; } = new Dictionary<string, object>();
}
