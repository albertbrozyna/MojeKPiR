namespace MojeKpir.Application.Zus;

/// <summary>Zaksięgowane przychody 12 miesięcy i numery miesięcy zamkniętych.</summary>
public sealed record PrzychodyEwidencjiRoku(IReadOnlyList<decimal> Miesiace, IReadOnlySet<int> Zamkniete)
{
    /// <summary>Te same przychody z dniem uzyskania — potrzebne, gdy działalność była zawieszona przez część miesiąca.</summary>
    public IReadOnlyList<PrzychodDnia> Dni { get; init; } = [];
}

public sealed record PrzychodDnia(int Miesiac, DateOnly Dzien, decimal Kwota);

/// <summary>Przychody z ewidencji prowadzonej zamiast KPiR — podstawa składki zdrowotnej ryczałtowca. Dostarcza je moduł ryczałtu.</summary>
public interface IPrzychodyEwidencji
{
    Task<PrzychodyEwidencjiRoku> RokAsync(int rok, CancellationToken cancellationToken);
}
