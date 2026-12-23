using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;

namespace MojeKpir.Application.UkladyUI;

public static class RodzajeUkladu
{
    public const string Formularz = "formularz";
    public const string Lista = "lista";
}

/// <summary>
/// Opis zasobu interfejsu, którego układ użytkownik może dostosować (nowy ekran z metadanych = nowa klasa, bez edycji istniejących plików).
/// Katalog pól jest budowany z tych samych dostawców metadanych co odpowiedź <c>metadane-*</c>, więc pola własne i pola z pluginów są
/// uwzględniane automatycznie.
/// </summary>
public interface IUkladZasob
{
    /// <summary>Klucz zasobu, np. <c>kontrahent.formularz</c>.</summary>
    string Klucz { get; }

    /// <summary>Rodzaj układu: <see cref="RodzajeUkladu.Formularz"/> lub <see cref="RodzajeUkladu.Lista"/>.</summary>
    string Rodzaj { get; }

    string Nazwa { get; }

    /// <summary>Uprawnienie do odczytu zasobu — bez niego układ zasobu nie jest zwracany ani zapisywany.</summary>
    string WymaganeUprawnienie { get; }

    /// <summary>Katalog pól/kolumn widoczny dla podanych uprawnień (do walidacji i edytora).</summary>
    Task<IReadOnlyList<UkladPoleKatalogDto>> KatalogAsync(ActionContext uprawnienia, CancellationToken cancellationToken);
}

/// <summary>Baza zasobu-formularza oparta o <see cref="FormMetadataCatalog"/> (zasób CLR <typeparamref name="TResource"/>).</summary>
public abstract class FormularzUkladZasob<TResource>(FormMetadataCatalog katalog) : IUkladZasob
    where TResource : class
{
    public abstract string Klucz { get; }

    public abstract string Nazwa { get; }

    public abstract string WymaganeUprawnienie { get; }

    public string Rodzaj => RodzajeUkladu.Formularz;

    /// <summary>Przykładowy zasób dla katalogu pól, gdy formularz zależy od rodzaju zasobu (np. korekta); domyślnie formularz nowego zasobu.</summary>
    protected virtual TResource? Wzorzec => null;

    /// <summary>Hook na doładowanie danych potrzebnych dostawcom metadanych (np. definicji pól własnych).</summary>
    protected virtual Task PrzygotujAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task<IReadOnlyList<UkladPoleKatalogDto>> KatalogAsync(ActionContext uprawnienia, CancellationToken cancellationToken)
    {
        await PrzygotujAsync(cancellationToken).ConfigureAwait(false);
        return [.. katalog.Fields(new FormMetadataContext<TResource>(Wzorzec, uprawnienia))
            .Where(f => f.Visible)
            .Select(f => new UkladPoleKatalogDto(
                f.Name, f.Label, f.Type, f.Required || f.RequiredWhen is not null, f.HasDefault || (!f.Required && f.RequiredWhen is null), false,
                f.Name.StartsWith(PolaWlasneSupport.FieldPrefix, StringComparison.Ordinal)))];
    }
}

/// <summary>Baza zasobu-listy oparta o <see cref="FormMetadataCatalog"/>.</summary>
public abstract class ListaUkladZasob<TResource>(FormMetadataCatalog katalog) : IUkladZasob
    where TResource : class
{
    public abstract string Klucz { get; }

    public abstract string Nazwa { get; }

    public abstract string WymaganeUprawnienie { get; }

    public string Rodzaj => RodzajeUkladu.Lista;

    protected virtual Task PrzygotujAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task<IReadOnlyList<UkladPoleKatalogDto>> KatalogAsync(ActionContext uprawnienia, CancellationToken cancellationToken)
    {
        await PrzygotujAsync(cancellationToken).ConfigureAwait(false);
        return [.. katalog.List<TResource>(uprawnienia).Columns
            .Select(c => new UkladPoleKatalogDto(
                c.Name, c.Label, c.Type, false, true, c.Sortable, c.Name.StartsWith(PolaWlasneSupport.FieldPrefix, StringComparison.Ordinal)))];
    }
}

/// <summary>Rejestr zasobów układów (klucze unikalne; duplikat to błąd konfiguracji modułów).</summary>
public sealed class UkladZasoby
{
    private readonly Dictionary<string, IUkladZasob> _byKey;

    public UkladZasoby(IEnumerable<IUkladZasob> zasoby)
    {
        ArgumentNullException.ThrowIfNull(zasoby);
        var lista = zasoby.ToList();
        var duplikat = lista.GroupBy(z => z.Klucz, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplikat is not null)
        {
            throw new InvalidOperationException($"Zduplikowany klucz zasobu układu '{duplikat.Key}'.");
        }

        _byKey = lista.ToDictionary(z => z.Klucz, StringComparer.Ordinal);
    }

    public IReadOnlyCollection<IUkladZasob> All => [.. _byKey.Values.OrderBy(z => z.Klucz, StringComparer.Ordinal)];

    public IUkladZasob? Find(string? klucz) => klucz is not null && _byKey.TryGetValue(klucz, out var z) ? z : null;
}
