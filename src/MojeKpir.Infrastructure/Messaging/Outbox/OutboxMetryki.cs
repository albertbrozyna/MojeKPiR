using System.Diagnostics.Metrics;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

/// <summary>
/// Metryki kolejki zdarzeń w mierniku „MojeKpir”, który eksportuje API: liczba i czas obsługi wg wyniku oraz długość i wiek kolejki. Alerty: docs/OPERATIONS.md.
/// Etykiety to stałe nazwy — bez identyfikatorów firm i treści zdarzeń.
/// </summary>
public sealed class OutboxMetryki : IDisposable
{
    public const string Obsluga = "mojekpir.outbox.obsluga";
    public const string Oczekujace = "mojekpir.outbox.oczekujace";
    public const string Opoznienie = "mojekpir.outbox.opoznienie";

    private readonly Meter _meter = new("MojeKpir");
    private readonly Histogram<double> _obsluga;
    private Stan _stan = new(0, 0);

    public OutboxMetryki()
    {
        _obsluga = _meter.CreateHistogram<double>(Obsluga, "ms", "Czas obsługi zdarzenia wg typu i wyniku");
        _meter.CreateObservableGauge(Oczekujace, () => _stan.Liczba, "{zdarzenie}", "Zdarzenia czekające na obsługę");
        _meter.CreateObservableGauge(Opoznienie, () => _stan.WiekSekundy, "s", "Wiek najstarszego czekającego zdarzenia");
    }

    public void Zapisz(string typ, string wynik, TimeSpan czas) =>
        _obsluga.Record(czas.TotalMilliseconds, new KeyValuePair<string, object?>("typ", typ), new KeyValuePair<string, object?>("wynik", wynik));

    public void UstawKolejke(long liczba, TimeSpan wiekNajstarszego) => _stan = new Stan(liczba, Math.Max(0, wiekNajstarszego.TotalSeconds));

    /// <summary>Czy instrument pochodzi z tej instancji (testy z wieloma hostami w jednym procesie).</summary>
    public bool Nalezy(Instrument instrument) => ReferenceEquals(instrument?.Meter, _meter);

    public void Dispose() => _meter.Dispose();

    private sealed record Stan(long Liczba, double WiekSekundy);
}
