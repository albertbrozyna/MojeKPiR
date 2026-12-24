namespace MojeKpir.Application.Zus;

/// <summary>Zaksięgowane przychody 12 miesięcy i numery miesięcy zamkniętych.</summary>
public sealed record PrzychodyEwidencjiRoku(IReadOnlyList<decimal> Miesiace, IReadOnlySet<int> Zamkniete);

/// <summary>Przychody z ewidencji prowadzonej zamiast KPiR — podstawa składki zdrowotnej ryczałtowca. Dostarcza je moduł ryczałtu.</summary>
public interface IPrzychodyEwidencji
{
    Task<PrzychodyEwidencjiRoku> RokAsync(int rok, CancellationToken cancellationToken);
}
