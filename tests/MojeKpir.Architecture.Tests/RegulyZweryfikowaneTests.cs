using System.Security.Cryptography;
using System.Text;
using MojeKpir.Domain.Reguly;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Architecture.Tests;

/// <summary>
/// Zweryfikowanej reguły nie wolno zmienić: w działającej instalacji <c>seed-rules</c> kończy się wtedy błędem, a testy na świeżej bazie tego nie pokazują.
/// Nowe rekordy dopisuje <c>UPDATE_SNAPSHOTS=1</c>; skrótu istniejącego rekordu ten tryb nie zmieni — potrzebny jest nowy rekord albo nowy klucz.
/// </summary>
public sealed class RegulyZweryfikowaneTests
{
    private static readonly string Plik = Path.Combine(RepositoryRoot.Path, "tests", "MojeKpir.Architecture.Tests", "reguly-zweryfikowane.txt");

    /// <summary>Koniec przedziału pominięty: zamknięcie bezterminowego rekordu to jedyna dozwolona zmiana.</summary>
    private static string Skrot(WartoscReguly r) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', r.WartoscJson, r.Zrodlo.Url, r.Zrodlo.Akt, r.Zrodlo.Jednostka, $"{r.ZweryfikowanoDnia:yyyy-MM-dd}"))));

    [Fact]
    public void Zweryfikowane_rekordy_sa_niezmienne()
    {
        var obecne = RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly]).SelectMany(f => RuleFileParser.Parse(f.Json, f.Name))
            .Where(r => r.Status == StatusReguly.Zweryfikowana).ToDictionary(r => $"{r.Klucz} {r.ObowiazujeOd:yyyy-MM-dd}", Skrot);
        var zapisane = File.Exists(Plik) ? File.ReadAllLines(Plik).Where(l => l.Length > 0).ToDictionary(l => l[..l.LastIndexOf(' ')], l => l[(l.LastIndexOf(' ') + 1)..]) : [];

        zapisane.Where(z => obecne.GetValueOrDefault(z.Key) != z.Value).Select(z => z.Key).ShouldBeEmpty("zmieniono albo usunięto zweryfikowany rekord — dodaj nowy zamiast edycji");

        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(Plik, string.Concat(obecne.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => $"{o.Key} {o.Value}\n")));
            return;
        }

        obecne.Keys.Except(zapisane.Keys).ShouldBeEmpty("nowe rekordy: uruchom test z UPDATE_SNAPSHOTS=1 i dołącz plik do commita");
    }
}
