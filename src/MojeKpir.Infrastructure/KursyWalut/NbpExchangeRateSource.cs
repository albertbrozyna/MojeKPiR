using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Infrastructure.KursyWalut;

/// <summary>
/// Adapter publicznego NBP Web API (https://api.nbp.pl, bez klucza): <c>GET {tabela}/{kod}/{od}/{do}/?format=json</c> → <c>{table, code, rates:[{no, effectiveDate, mid}]}</c>.
/// HTTP 404 oznacza brak publikacji w zakresie (lub nieznany kod) — zwracamy pustą serię. Odpowiedź jest walidowana (tabela, kod, kurs dodatni).
/// </summary>
public sealed partial class NbpExchangeRateSource(HttpClient http, ILogger<NbpExchangeRateSource> logger) : IExchangeRateSource
{
    public const string ZrodloNazwa = "NBP";

    public string Nazwa => ZrodloNazwa;

    public async Task<Result<IReadOnlyList<KursWaluty>>> PobierzSerieAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var kod = waluta.ToLowerInvariant();
        var sciezka = string.Create(CultureInfo.InvariantCulture, $"rates/{tabela.ToString().ToLowerInvariant()}/{kod}/{od:yyyy-MM-dd}/{doDnia:yyyy-MM-dd}/?format=json");
        try
        {
            using var odpowiedz = await http.GetAsync(new Uri(sciezka, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (odpowiedz.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<IReadOnlyList<KursWaluty>>.Success([]);
            }

            if (odpowiedz.StatusCode == HttpStatusCode.BadRequest)
            {
                return Error.Validation("kursy.zakres_niepoprawny", "Źródło kursów odrzuciło zakres dat.");
            }

            odpowiedz.EnsureSuccessStatusCode();
            await using var strumien = await odpowiedz.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var dokument = await JsonDocument.ParseAsync(strumien, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Parsuj(dokument.RootElement, waluta, tabela);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogNiedostepne(ex.GetType().Name, waluta, tabela.ToString());
            return Error.BusinessRule("kursy.zrodlo_niedostepne", "Źródło kursów (NBP) jest chwilowo niedostępne lub zwróciło niepoprawną odpowiedź.");
        }
    }

    public static Result<IReadOnlyList<KursWaluty>> Parsuj(JsonElement root, string waluta, TabelaKursow tabela)
    {
        var tabelaOdp = root.GetProperty("table").GetString();
        var kodOdp = root.GetProperty("code").GetString();
        if (!string.Equals(tabelaOdp, tabela.ToString(), StringComparison.OrdinalIgnoreCase) || !string.Equals(kodOdp, waluta, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Odpowiedź dotyczy innej tabeli lub waluty niż zapytanie.");
        }

        var lista = new List<KursWaluty>();
        foreach (var wiersz in root.GetProperty("rates").EnumerateArray())
        {
            var data = DateOnly.ParseExact(wiersz.GetProperty("effectiveDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var kurs = KursWaluty.Utworz(waluta, tabela, data, wiersz.GetProperty("no").GetString(), wiersz.GetProperty("mid").GetDecimal());
            if (kurs.IsFailure)
            {
                throw new InvalidOperationException(kurs.Error.Message);
            }

            lista.Add(kurs.Value);
        }

        return lista;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Źródło kursów niedostępne ({Powod}) dla {Waluta} tabela {Tabela}")]
    private partial void LogNiedostepne(string powod, string waluta, string tabela);
}
