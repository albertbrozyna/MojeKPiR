using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Testing;

/// <summary>Atrapa wykazu podatników VAT i VIES — testy nigdy nie pytają prawdziwych usług.</summary>
public sealed class FakeRejestry : IBialaListaVatClient, IViesClient
{
    private int _wywolania;

    public int Wywolania => Volatile.Read(ref _wywolania);

    /// <summary>Gdy ustawiony, każde pytanie kończy się tym błędem.</summary>
    public Error? Blad { get; set; }

    public string Status { get; set; } = StatusWykazu.Czynny;

    public bool Przypisany { get; set; } = true;

    public bool Wazny { get; set; } = true;

    public NumerVatUe? OstatniPytajacy { get; private set; }

    public Task<Result<StatusWykazu>> SprawdzNipAsync(string nip, DateOnly dzien, CancellationToken cancellationToken) => Odp(id => new StatusWykazu(Status, id, "24-12-2026 10:00:00"));

    public Task<Result<RachunekWykazu>> SprawdzRachunekAsync(string nip, string nrb, DateOnly dzien, CancellationToken cancellationToken) =>
        Odp(id => new RachunekWykazu(Przypisany, id, "24-12-2026 10:00:00"));

    public Task<Result<PodmiotWykazu>> PobierzDanePodmiotuAsync(string nip, DateOnly dzien, CancellationToken cancellationToken) =>
        Odp(id => new PodmiotWykazu(true, "Firma Testowa", Status, "123456785", "ul. Testowa 1, 00-001 Warszawa", id, null));

    public Task<Result<NumerVies>> SprawdzNumerAsync(NumerVatUe numer, NumerVatUe? pytajacy, CancellationToken cancellationToken)
    {
        OstatniPytajacy = pytajacy;
        return Odp(id => new NumerVies(Wazny, null, null, pytajacy is null ? null : id, "2026-12-24"));
    }

    private Task<Result<T>> Odp<T>(Func<string, T> dane)
    {
        var nr = Interlocked.Increment(ref _wywolania);
        return Task.FromResult(Blad is { } b ? b : Result<T>.Success(dane($"test-{nr}")));
    }
}
