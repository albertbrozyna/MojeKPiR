using System.Collections.Concurrent;
using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace MojeKpir.Testing;

/// <summary>Sink Serilog zbierający zdarzenia; <see cref="Texts"/> zwraca pełną treść (komunikat, właściwości, wyjątek) do przeszukiwania.</summary>
public sealed class CollectingLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyCollection<LogEvent> Events => [.. _events];

    public IEnumerable<string> Texts => Events.Select(e =>
        e.RenderMessage(CultureInfo.InvariantCulture) + " " + string.Join(' ', e.Properties.Select(p => p.Key + "=" + p.Value)) + " " + e.Exception);

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}
