using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace MojeKpir.Api.Hosting;

/// <summary>
/// Jednorazowe tokeny w ścieżce żądania (zaproszenia) nie mogą trafić do logów ani śladów: ścieżkę dopisuje do każdego wpisu ASP.NET Core i dziennik żądań.
/// Nowa trasa z sekretem w ścieżce nie przejdzie testu <c>AuthenticationSecurityTests</c> — sekret ma iść w treści żądania.
/// </summary>
internal sealed partial class MaskowanieSciezek : ILogEventEnricher
{
    private static readonly string[] Wlasciwosci = ["RequestPath", "Path"];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var nazwa in Wlasciwosci)
        {
            if (logEvent.Properties.TryGetValue(nazwa, out var w) && w is ScalarValue { Value: string sciezka } && Maskuj(sciezka) is var nowa && nowa != sciezka)
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(nazwa, new ScalarValue(nowa)));
            }
        }
    }

    public static string Maskuj(string sciezka) => TokenZaproszenia().Replace(sciezka, "$1***");

    public static void Maskuj(Activity slad)
    {
        ArgumentNullException.ThrowIfNull(slad);
        if (slad.GetTagItem("url.path") is string sciezka)
        {
            slad.SetTag("url.path", Maskuj(sciezka));
        }
    }

    [GeneratedRegex("(/me/zaproszenia(?:-biura)?/)[^/]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TokenZaproszenia();
}
