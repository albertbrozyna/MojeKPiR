using System.Net;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Infrastructure.KursyWalut;

namespace MojeKpir.Infrastructure.Kontrahenci.Weryfikacje;

/// <summary>
/// Limit czasu próby, ponowienie błędów przejściowych z losowym rozrzutem i bezpiecznik. HTTP 429 nie jest ponawiane: wykaz blokuje dostęp do północy po wyczerpaniu limitu.
/// Żądania są pomijane w śladach telemetrii, bo adres zawiera NIP i numer rachunku.
/// </summary>
public sealed class OdpornoscUslugi(UslugaOptions opcje, CircuitBreakerState bezpiecznik, Func<TimeSpan, CancellationToken, Task>? opoznienie = null) : DelegatingHandler
{
    private static readonly HttpRequestOptionsKey<bool> Klucz = new("mojekpir.bez-sladu");
    private readonly Func<TimeSpan, CancellationToken, Task> _opoznienie = opoznienie ?? Task.Delay;

    public static bool BezSladu(HttpRequestMessage zadanie)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        return zadanie.Options.TryGetValue(Klucz, out var tak) && tak;
    }

    public static void Oznacz(HttpRequestMessage zadanie)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        zadanie.Options.Set(Klucz, true);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (bezpiecznik.IsOpen)
        {
            throw new CircuitOpenException();
        }

        for (var proba = 0; ; proba++)
        {
            HttpResponseMessage? odpowiedz = null;
            HttpRequestException? blad = null;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, opcje.TimeoutSeconds)));
            try
            {
                odpowiedz = await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                blad = ex;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                blad = new HttpRequestException("Przekroczono czas oczekiwania na usługę.", ex);
            }

            if (odpowiedz is not null && (int)odpowiedz.StatusCode < 500 && odpowiedz.StatusCode != HttpStatusCode.RequestTimeout)
            {
                bezpiecznik.RecordSuccess();
                return odpowiedz;
            }

            if (proba >= opcje.MaksPonowien)
            {
                bezpiecznik.RecordFailure(Math.Max(1, opcje.BezpiecznikProgBledow), TimeSpan.FromSeconds(Math.Max(1, opcje.BezpiecznikPrzerwaSekundy)));
                return blad is null ? odpowiedz! : throw blad;
            }

            odpowiedz?.Dispose();
            var podstawa = opcje.OpoznieniePonowieniaMs * Math.Pow(2, proba);
#pragma warning disable CA5394 // rozrzut ponowień, nie bezpieczeństwo
            await _opoznienie(TimeSpan.FromMilliseconds(podstawa * (0.5 + Random.Shared.NextDouble())), cancellationToken).ConfigureAwait(false);
#pragma warning restore CA5394
        }
    }
}
