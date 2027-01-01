using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

public sealed record WplataPodatku(Guid Id, DateOnly Data, string Okres, decimal Kwota);

/// <summary>
/// Ewidencja, do której trafia wpłata podatku z paczki przelewów. Symbol przelewu wskazuje ją kodem w regule (<c>przelewy.ewidencje_wplat</c>, a bez wpisu tam <c>przelewy.publiczne</c>); nowy podatek to nowa klasa i wpis reguły.
/// </summary>
public interface IEwidencjaWplatPodatku
{
    string Kod { get; }

    /// <summary>Uprawnienie potrzebne do zapisania wpłaty.</summary>
    string Uprawnienie { get; }

    Task<IReadOnlyList<WplataPodatku>> WplatyAsync(CancellationToken cancellationToken);

    Task<Result<Guid>> ZapiszAsync(DateOnly data, string okres, decimal kwota, string? opis, CancellationToken cancellationToken);
}

internal sealed class WplatyPitZPaczki(IPitRepository pit, IRequestHandler<ZarejestrujWplatePit, Result<WplataPitDto>> zapis) : IEwidencjaWplatPodatku
{
    public string Kod => "pit";

    public string Uprawnienie => "pit.edycja";

    public async Task<IReadOnlyList<WplataPodatku>> WplatyAsync(CancellationToken cancellationToken) =>
        [.. (await pit.WplatyAsync(cancellationToken).ConfigureAwait(false)).Select(w => new WplataPodatku(w.Id.Value, w.Data, w.Okres, w.Kwota))];

    public async Task<Result<Guid>> ZapiszAsync(DateOnly data, string okres, decimal kwota, string? opis, CancellationToken cancellationToken)
    {
        var wynik = await zapis.Handle(new ZarejestrujWplatePit(new WplataPitDane(data, okres, kwota, opis)), cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : wynik.Value.Id;
    }
}

internal sealed class WplatyVatZPaczki(IWplatyVatRepository vat, IRequestHandler<ZarejestrujWplateVat, Result<WplataVatDto>> zapis) : IEwidencjaWplatPodatku
{
    public string Kod => "vat";

    public string Uprawnienie => "vat.edycja";

    public async Task<IReadOnlyList<WplataPodatku>> WplatyAsync(CancellationToken cancellationToken) =>
        [.. (await vat.WszystkieAsync(cancellationToken).ConfigureAwait(false)).Select(w => new WplataPodatku(w.Id.Value, w.Data, w.Okres, w.Kwota))];

    public async Task<Result<Guid>> ZapiszAsync(DateOnly data, string okres, decimal kwota, string? opis, CancellationToken cancellationToken)
    {
        var wynik = await zapis.Handle(new ZarejestrujWplateVat(new WplataVatDane(data, okres, kwota, opis)), cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : wynik.Value.Id;
    }
}
