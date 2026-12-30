using MojeKpir.Domain.RaportZgodnosci;

namespace MojeKpir.Application.RaportZgodnosci;

public interface IRaportZgodnosciRepository
{
    void Add(ZlecenieRaportuZgodnosci zlecenie);

    Task<ZlecenieRaportuZgodnosci?> GetAsync(ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken);

    /// <summary>Podsumowanie bez pliku i klucza (lekkie odpytywanie statusu).</summary>
    Task<RaportZgodnosciOdpowiedz?> GetSummaryAsync(ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RaportZgodnosciOdpowiedz>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Liczba zleceń oczekujących lub w toku.</summary>
    Task<int> CountActiveAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ZlecenieRaportuZgodnosci>> PendingAsync(int take, CancellationToken cancellationToken);

    /// <summary>Usuwa pliki gotowych pakietów, których termin ważności minął (zapis z kluczem podpisu zostaje, status <c>Wygasl</c>).</summary>
    Task<int> ExpireAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
