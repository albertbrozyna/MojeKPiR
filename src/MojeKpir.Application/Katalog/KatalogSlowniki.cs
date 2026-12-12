using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Katalog;

/// <summary>Pozycja słownika jednostek miary (klucz, nazwa, skrót drukowany na dokumencie).</summary>
public sealed record JednostkaMiary(string Klucz, string Nazwa, string Skrot);

/// <summary>
/// Źródło słownika jednostek miary. Słownik jest rozszerzalny danymi/kodem: nowe jednostki = nowa klasa (także w pluginie), bez edycji istniejących plików.
/// To nie jest reguła podatkowa — jednostka na dokumencie to opis towaru.
/// </summary>
public interface IJednostkaMiaryZrodlo
{
    IEnumerable<JednostkaMiary> Jednostki { get; }
}

public sealed class PodstawoweJednostkiMiary : IJednostkaMiaryZrodlo
{
    public IEnumerable<JednostkaMiary> Jednostki =>
    [
        new("szt", "sztuka", "szt."),
        new("kpl", "komplet", "kpl."),
        new("opak", "opakowanie", "opak."),
        new("kg", "kilogram", "kg"),
        new("g", "gram", "g"),
        new("t", "tona", "t"),
        new("l", "litr", "l"),
        new("m", "metr", "m"),
        new("m2", "metr kwadratowy", "m2"),
        new("m3", "metr sześcienny", "m3"),
        new("km", "kilometr", "km"),
        new("godz", "godzina", "godz."),
        new("dzien", "dzień", "dzień"),
        new("mies", "miesiąc", "mies."),
        new("usl", "usługa", "usł."),
    ];
}

/// <summary>Zbiór jednostek ze wszystkich źródeł; zduplikowany klucz to błąd konfiguracji (konflikt modułów), nie ciche nadpisanie.</summary>
public sealed class RejestrJednostek
{
    private readonly Dictionary<string, JednostkaMiary> _jednostki = new(StringComparer.Ordinal);

    public RejestrJednostek(IEnumerable<IJednostkaMiaryZrodlo> zrodla)
    {
        ArgumentNullException.ThrowIfNull(zrodla);
        foreach (var j in zrodla.SelectMany(z => z.Jednostki))
        {
            if (!_jednostki.TryAdd(j.Klucz, j))
            {
                throw new InvalidOperationException($"Duplikat jednostki miary '{j.Klucz}' w słowniku.");
            }
        }
    }

    public IReadOnlyList<JednostkaMiary> Wszystkie => [.. _jednostki.Values.OrderBy(j => j.Klucz, StringComparer.Ordinal)];

    public Task<bool> IstniejeAsync(string klucz, CancellationToken cancellationToken) => Task.FromResult(_jednostki.ContainsKey(klucz));
}

[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record SlownikJednostekKatalogu : IQuery<IReadOnlyList<JednostkaMiary>>, ITenantScoped;

internal sealed class SlownikJednostekKataloguHandler(RejestrJednostek rejestr) : IRequestHandler<SlownikJednostekKatalogu, Result<IReadOnlyList<JednostkaMiary>>>
{
    public Task<Result<IReadOnlyList<JednostkaMiary>>> Handle(SlownikJednostekKatalogu request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<JednostkaMiary>>.Success(rejestr.Wszystkie));
}
