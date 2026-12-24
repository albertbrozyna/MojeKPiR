using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Infrastructure.Kontrahenci.Weryfikacje;

/// <summary>Wspólny odczyt odpowiedzi JSON: każda odpowiedź spoza oczekiwanego kształtu to brak odpowiedzi, a nie wynik negatywny.</summary>
internal static partial class Usluga
{
    public static async Task<Result<T>> WyslijAsync<T>(HttpClient http, HttpRequestMessage zadanie, ILogger logger, string nazwa, Func<JsonElement, Result<T>> odczytaj, CancellationToken ct)
    {
        using (zadanie)
        {
            OdpornoscUslugi.Oznacz(zadanie);
            try
            {
                using var odpowiedz = await http.SendAsync(zadanie, ct).ConfigureAwait(false);
                if (odpowiedz.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    return WeryfikacjeBledy.Limit;
                }

                if (odpowiedz.StatusCode == HttpStatusCode.BadRequest)
                {
                    LogBrak(logger, nazwa, "400");
                    return WeryfikacjeBledy.Odrzucona;
                }

                if (odpowiedz.StatusCode != HttpStatusCode.OK)
                {
                    LogBrak(logger, nazwa, ((int)odpowiedz.StatusCode).ToString(CultureInfo.InvariantCulture));
                    return WeryfikacjeBledy.Niedostepna;
                }

                await using var strumien = await odpowiedz.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var dokument = await JsonDocument.ParseAsync(strumien, cancellationToken: ct).ConfigureAwait(false);
                return odczytaj(dokument.RootElement);
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or IOException
                || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                // Bez treści wyjątku: może zawierać adres z NIP.
                LogBrak(logger, nazwa, ex.GetType().Name);
                return WeryfikacjeBledy.Niedostepna;
            }
        }
    }

    public static string? Tekst(JsonElement e, string pole) =>
        e.TryGetProperty(pole, out var w) && w.ValueKind == JsonValueKind.String && w.GetString() is { } s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Usługa {Usluga} nie dała odpowiedzi: {Powod}")]
    private static partial void LogBrak(ILogger logger, string usluga, string powod);
}

/// <summary>
/// API Wykazu podatników VAT, specyfikacja 1.6.2 (https://wykazpodatnikowvat.mf.gov.pl/api2, odczyt 2026-12-24): <c>api/check</c>, <c>api/search</c> i <c>api2/status</c>.
/// </summary>
public sealed class BialaListaVatClient(HttpClient http, ILogger<BialaListaVatClient> logger) : IBialaListaVatClient
{
    public Task<Result<StatusWykazu>> SprawdzNipAsync(string nip, DateOnly dzien, CancellationToken cancellationToken) =>
        Usluga.WyslijAsync<StatusWykazu>(http, Zapytanie($"api2/status/nip/{nip}", dzien), logger, SprawdzanieKontrahentow.UslugaStatus, root =>
        {
            var s = root.GetProperty("result").GetProperty("subject");
            if (Usluga.Tekst(s, "nip") is { } zwrocony && zwrocony != nip)
            {
                return WeryfikacjeBledy.Niedostepna;
            }

            // Kody I, D (błąd zapytania) i X (usługa nieaktywna) nie mówią nic o podmiocie.
            var status = Usluga.Tekst(s, "statusCode") switch
            {
                "C" => StatusWykazu.Czynny,
                "Z" => StatusWykazu.Zwolniony,
                "N" => StatusWykazu.Niezarejestrowany,
                "B" => StatusWykazu.NieFiguruje,
                "I" or "D" => string.Empty,
                _ => null,
            };
            return status is null ? WeryfikacjeBledy.Niedostepna
                : status.Length == 0 ? WeryfikacjeBledy.Odrzucona
                : new StatusWykazu(status, Usluga.Tekst(s, "requestId"), Usluga.Tekst(s, "responseDateTime"));
        }, cancellationToken);

    public Task<Result<RachunekWykazu>> SprawdzRachunekAsync(string nip, string nrb, DateOnly dzien, CancellationToken cancellationToken) =>
        Usluga.WyslijAsync<RachunekWykazu>(http, Zapytanie($"api/check/nip/{nip}/bank-account/{nrb}", dzien), logger, SprawdzanieKontrahentow.UslugaRachunek, root =>
        {
            var r = root.GetProperty("result");
            return Usluga.Tekst(r, "accountAssigned") switch
            {
                "TAK" => new RachunekWykazu(true, Usluga.Tekst(r, "requestId"), Usluga.Tekst(r, "requestDateTime")),
                "NIE" => new RachunekWykazu(false, Usluga.Tekst(r, "requestId"), Usluga.Tekst(r, "requestDateTime")),
                _ => WeryfikacjeBledy.Niedostepna,
            };
        }, cancellationToken);

    public Task<Result<PodmiotWykazu>> PobierzDanePodmiotuAsync(string nip, DateOnly dzien, CancellationToken cancellationToken) =>
        Usluga.WyslijAsync<PodmiotWykazu>(http, Zapytanie($"api/search/nip/{nip}", dzien), logger, SprawdzanieKontrahentow.UslugaPodmiot, root =>
        {
            var r = root.GetProperty("result");
            var (id, czas) = (Usluga.Tekst(r, "requestId"), Usluga.Tekst(r, "requestDateTime"));
            if (!r.TryGetProperty("subject", out var s) || s.ValueKind == JsonValueKind.Null)
            {
                // Pusty wynik uznajemy za „nie znaleziono” tylko wtedy, gdy odpowiedź ma identyfikator zapytania.
                return id is null ? WeryfikacjeBledy.Niedostepna : new PodmiotWykazu(false, null, null, null, null, id, czas);
            }

            return Usluga.Tekst(s, "nip") is { } zwrocony && zwrocony != nip
                ? WeryfikacjeBledy.Niedostepna
                : new PodmiotWykazu(
                    true, Usluga.Tekst(s, "name"), Usluga.Tekst(s, "statusVat"), Usluga.Tekst(s, "regon"), Usluga.Tekst(s, "workingAddress") ?? Usluga.Tekst(s, "residenceAddress"), id, czas);
        }, cancellationToken);

    private static HttpRequestMessage Zapytanie(string sciezka, DateOnly dzien) =>
        new(HttpMethod.Get, new Uri(string.Create(CultureInfo.InvariantCulture, $"{sciezka}?date={dzien:yyyy-MM-dd}"), UriKind.Relative));
}

/// <summary>VIES REST Komisji Europejskiej (<c>check-vat-number</c>); opis: https://ec.europa.eu/assets/taxud/vow-information/swagger_publicVAT.yaml, odczyt 2026-12-24.</summary>
public sealed class ViesClient(HttpClient http, ILogger<ViesClient> logger) : IViesClient
{
    private sealed record Zapytanie(string CountryCode, string VatNumber, string? RequesterMemberStateCode, string? RequesterNumber);

    public Task<Result<NumerVies>> SprawdzNumerAsync(NumerVatUe numer, NumerVatUe? pytajacy, CancellationToken cancellationToken) =>
        Usluga.WyslijAsync<NumerVies>(
            http,
            new HttpRequestMessage(HttpMethod.Post, new Uri("check-vat-number", UriKind.Relative))
            {
                Content = JsonContent.Create(new Zapytanie(numer.Prefiks, numer.Value[2..], pytajacy?.Prefiks, pytajacy?.Value[2..])),
            },
            logger, SprawdzanieKontrahentow.UslugaVies,
            root =>
            {
                if (root.TryGetProperty("errorWrappers", out var bledy) && bledy.ValueKind == JsonValueKind.Array)
                {
                    return bledy.EnumerateArray().Select(b => Usluga.Tekst(b, "error")).FirstOrDefault() is "INVALID_INPUT" or "INVALID_REQUESTER_INFO"
                        ? WeryfikacjeBledy.Odrzucona
                        : WeryfikacjeBledy.Niedostepna;
                }

                // GetBoolean rzuca dla innego typu — brak pola „valid” to brak odpowiedzi, nie numer nieważny.
                var wazny = root.GetProperty("valid").GetBoolean();
                return new NumerVies(
                    wazny, Nazwa(root, "name"), Nazwa(root, "address"), Usluga.Tekst(root, "requestIdentifier"), Usluga.Tekst(root, "requestDate"));
            },
            cancellationToken);

    /// <summary>Kraje, które nie udostępniają danych, zwracają kreski.</summary>
    private static string? Nazwa(JsonElement e, string pole) => Usluga.Tekst(e, pole) is { } s && s.Trim('-').Length > 0 ? s : null;
}
