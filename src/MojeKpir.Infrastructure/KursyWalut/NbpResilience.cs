using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.KursyWalut;

namespace MojeKpir.Infrastructure.KursyWalut;

/// <summary>Bezpiecznik obwodu (kolejne błędy → obwód otwarty na czas przerwy; po niej jedna próba testowa). Współdzielony przez wszystkie żądania do źródła.</summary>
public sealed class CircuitBreakerState(TimeProvider time)
{
    private readonly object _gate = new();
    private int _failures;
    private DateTimeOffset _openUntil = DateTimeOffset.MinValue;

    public bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                return time.GetUtcNow() < _openUntil;
            }
        }
    }

    public void RecordSuccess()
    {
        lock (_gate)
        {
            _failures = 0;
            _openUntil = DateTimeOffset.MinValue;
        }
    }

    public void RecordFailure(int threshold, TimeSpan breakFor)
    {
        lock (_gate)
        {
            _failures++;
            if (_failures >= threshold)
            {
                // Licznik nie jest zerowany — pojedyncza porażka próby testowej po przerwie od razu otwiera obwód ponownie.
                _openUntil = time.GetUtcNow() + breakFor;
            }
        }
    }
}

/// <summary>Obwód otwarty — żądanie odrzucone bez wywołania źródła.</summary>
public sealed class CircuitOpenException() : HttpRequestException("Źródło kursów jest chwilowo wyłączone (obwód otwarty).");

/// <summary>Timeout na próbę, ponowienia z narastającym opóźnieniem (5xx/408/429/błąd sieci/timeout) i bezpiecznik obwodu — bez zewnętrznych bibliotek.</summary>
public sealed partial class NbpResilienceHandler(
    IOptions<KursyWalutOptions> options, CircuitBreakerState breaker, ILogger<NbpResilienceHandler> logger, Func<TimeSpan, CancellationToken, Task>? delay = null)
    : DelegatingHandler
{
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ustawienia = options.Value;
        if (breaker.IsOpen)
        {
            throw new CircuitOpenException();
        }

        var proby = Math.Max(0, ustawienia.MaksPonowien) + 1;
        for (var proba = 1; ; proba++)
        {
            HttpResponseMessage? odpowiedz = null;
            Exception? blad = null;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, ustawienia.TimeoutSeconds)));
            try
            {
                odpowiedz = await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                blad = ex;
            }

            if (blad is null && !Przejsciowy(odpowiedz!.StatusCode))
            {
                breaker.RecordSuccess();
                return odpowiedz;
            }

            if (proba >= proby)
            {
                breaker.RecordFailure(Math.Max(1, ustawienia.BezpiecznikProgBledow), TimeSpan.FromSeconds(Math.Max(1, ustawienia.BezpiecznikPrzerwaSekundy)));
                if (blad is not null)
                {
                    throw blad is OperationCanceledException ? new HttpRequestException("Przekroczono czas oczekiwania na źródło kursów.", blad) : blad;
                }

                return odpowiedz!;
            }

            LogPonowienie(proba, blad?.GetType().Name ?? ((int)odpowiedz!.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture));
            odpowiedz?.Dispose();
            await _delay(TimeSpan.FromMilliseconds(ustawienia.OpoznieniePonowieniaMs * Math.Pow(2, proba - 1)), cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool Przejsciowy(System.Net.HttpStatusCode code) => (int)code >= 500 || code is System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.TooManyRequests;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Źródło kursów: próba {Proba} nieudana ({Powod}) — ponawiam")]
    private partial void LogPonowienie(int proba, string powod);
}
