using MojeKpir.Domain.Dodatki;

namespace MojeKpir.Application.Dodatki;

/// <summary>Port repozytorium rekordów dodatków (implementacja EF w Infrastructure; filtr tenanta + RLS).</summary>
public interface IRekordDodatkuRepository
{
    void Add(RekordDodatku rekord);

    void Remove(RekordDodatku rekord);

    Task<RekordDodatku?> GetAsync(string dodatek, string kolekcja, RekordDodatkuId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RekordDodatku>> ListAsync(string dodatek, string kolekcja, int pomin, int ile, CancellationToken cancellationToken);
}
