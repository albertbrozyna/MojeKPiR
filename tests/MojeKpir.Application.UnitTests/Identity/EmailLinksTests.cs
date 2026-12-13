using System.Globalization;
using System.Text.RegularExpressions;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.UnitTests.Identity;

/// <summary>Linki w e-mailach muszą prowadzić do istniejących tras SPA (błąd z e2e: <c>/confirm-email</c> zamiast <c>/potwierdz-email</c> kończył się pustą stroną).</summary>
public sealed partial class EmailLinksTests
{
    [Fact]
    public void Kazdy_link_w_szablonach_wskazuje_trase_zdefiniowana_w_SPA()
    {
        var trasy = TrasySpa();
        var szablony = AssemblyReference.Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IEmailTemplate).IsAssignableFrom(t))
            .Select(t => (IEmailTemplate)Activator.CreateInstance(t, nonPublic: true)!)
            .ToList();
        szablony.ShouldNotBeEmpty();

        var znalezione = 0;
        foreach (var szablon in szablony)
        {
            var wiadomosc = szablon.Render("jan@example.test", "tok", "dane", "https://app.example.test", new EchoTranslator());
            foreach (Match link in LinkRegex().Matches(wiadomosc.TextBody))
            {
                znalezione++;
                trasy.ShouldContain(link.Groups[1].Value, $"szablon '{szablon.Name}' linkuje do /{link.Groups[1].Value}, którego nie ma w web/src/app/app.routes.ts");
            }
        }

        znalezione.ShouldBeGreaterThanOrEqualTo(4);
    }

    private static HashSet<string> TrasySpa()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MojeKpir.slnx")))
        {
            dir = dir.Parent;
        }

        dir.ShouldNotBeNull();
        var plik = File.ReadAllText(Path.Combine(dir.FullName, "web", "src", "app", "app.routes.ts"));
        return [.. PathRegex().Matches(plik).Select(m => m.Groups[1].Value)];
    }

    [GeneratedRegex(@"https://app\.example\.test/([a-z0-9/-]+)\?")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"path:\s*'([^']+)'")]
    private static partial Regex PathRegex();

    /// <summary>Zwraca wartości argumentów nazwanych (w nich jest link), reszta nie ma znaczenia dla testu.</summary>
    private sealed class EchoTranslator : ITranslator
    {
        public string Language => "pl";

        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string T(string key, params object?[] args) => key;

        public string T(string key, IReadOnlyDictionary<string, object?> args) => string.Join('\n', args.Values);

        public string Translate(Error error) => error.Message;

        public bool Has(string key) => true;

        public string Label(string? labelOrKey) => labelOrKey ?? string.Empty;

        public string Label(LocalizedText text, string? fallback = null) => fallback ?? string.Empty;

        public ITranslator ForLanguage(string language) => this;
    }
}
