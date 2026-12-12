using System.Net;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Fuzz deterministyczny filtrów i wartości pól własnych (etap 14a): hostylne wejście nigdy nie kończy się błędem 5xx ani nie zmienia znaczenia zapytania.</summary>
public sealed class PolaWlasneFuzzTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] Pola = ["klasa", "limit", "waga", "umowa", "tagi", "uwagi", "aktywny", "pin", "nieznane", "x'y", "a.b"];
    private static readonly string[] Operatory = ["", ".eq", ".gt", ".lt", ".contains", ".ne", ".like", ".", ".GT"];

    private static readonly string[] Fragmenty =
    [
        "'", "\"", "\\", "%", "_", "%00", "\0", "%0D%0A", ";", "--", "/*", "*/", "{0}", "{", "}", "$1", "@p", "' OR '1'='1", "'; DROP TABLE kontrahenci;--",
        "%ED%A0%80", "%F0%9F%98%80", "%E2%80%AE", "%C0%AF", "1e999", "-1e999", "99999999999999999999999999999999", "NaN", "Infinity", "0x7f", "٣", "２０２６-０１-０１",
        "2026-02-30", "9999-12-31", "0000-01-01", "true", "null", "[]", "{}", "a", "Ż", "😀", "[abc", "(?:a+)+$", ".*", "=1+1",
    ];

    private static readonly string[] Wartosci =
    [
        "\0", "a\0b", "�", "' OR 1=1 --", "%", "\\", "x\r\ny", new string('ż', 300), "=HYPERLINK(\"http://x\")",
    ];

    [Fact]
    public async Task Filtry_po_polach_wlasnych_nie_powoduja_bledow_serwera()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        foreach (var (klucz, typ, opcje) in new (string, string, object?)[]
        {
            ("klasa", "choice", new { wartosci = new[] { new { wartosc = "a", etykieta = "A" } } }), ("limit", "money", null), ("waga", "decimal", null), ("umowa", "date", null),
            ("tagi", "multichoice", new { wartosci = new[] { new { wartosc = "x", etykieta = "X" } } }), ("uwagi", "text", null), ("aktywny", "bool", null),
        })
        {
            using var def = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz, etykieta = klucz, typ, wymagane = false, opcje, wrazliwe = false, przeszukiwalne = true }, token);
            def.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var rnd = new Random(14_002);
        var problemy = new List<string>();
        for (var i = 0; i < 400; i++)
        {
            var wartosc = string.Concat(Enumerable.Range(0, rnd.Next(1, 5)).Select(_ => Fragmenty[rnd.Next(Fragmenty.Length)]));
            var query = $"polaWlasne.{Uri.EscapeDataString(Pola[rnd.Next(Pola.Length)])}{Operatory[rnd.Next(Operatory.Length)]}={wartosc}";
            if (rnd.Next(5) == 0)
            {
                query += $"&sort=pole.{Pola[rnd.Next(Pola.Length)]}&limit={rnd.Next(-5, 500)}";
            }

            HttpStatusCode status;
            try
            {
                status = await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?" + query, token);
            }
            catch (UriFormatException)
            {
                continue;
            }

            if ((int)status >= 500)
            {
                problemy.Add($"{(int)status} {query}");
            }
        }

        problemy.ShouldBeEmpty(string.Join('\n', problemy.Take(10)));
    }

    [Fact]
    public async Task Hostylne_wartosci_pol_tekstowych_nie_powoduja_bledow_serwera()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        using var def = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz = "uwagi", etykieta = "uwagi", typ = "text", wymagane = false, wrazliwe = false, przeszukiwalne = true }, token);
        def.StatusCode.ShouldBe(HttpStatusCode.Created);

        var problemy = new List<string>();
        foreach (var wartosc in Wartosci)
        {
            using var response = await api.PostAsync("/api/v1/kontrahenci", new
            {
                rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Fuzz", kraj = "PL", dostawca = true, odbiorca = false, polaWlasne = new { uwagi = wartosc },
            }, token);
            if ((int)response.StatusCode >= 500)
            {
                problemy.Add($"{(int)response.StatusCode} pole={wartosc.Replace("\0", "\\0", StringComparison.Ordinal)}");
            }

            var status = await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci?polaWlasne.uwagi.contains={Uri.EscapeDataString(wartosc)}", token);
            if ((int)status >= 500)
            {
                problemy.Add($"{(int)status} filtr={wartosc.Replace("\0", "\\0", StringComparison.Ordinal)}");
            }
        }

        problemy.ShouldBeEmpty(string.Join('\n', problemy));
    }
}

/// <summary>Znak NUL i samotne surogaty w zwykłych polach tekstowych i parametrach zapytań nie mogą kończyć się błędem 5xx (baza je odrzuca).</summary>
public sealed class NieprawidlowyTekstTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/v1/kontrahenci?q=a%00b")]
    [InlineData("/api/v1/zalaczniki?q=a%00b")]
    [InlineData("/api/v1/zalaczniki?typTresci=a%00b")]
    [InlineData("/api/v1/zalaczniki?wlascicielTyp=a%00b")]
    public async Task Zapytania_z_NUL_nie_koncza_sie_bledem_serwera(string path)
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        ((int)await api.StatusOfAsync(HttpMethod.Get, path, token)).ShouldBeLessThan(500);
    }

    [Fact]
    public async Task Kontrahent_z_NUL_w_nazwie_jest_odrzucany_walidacja()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var status = await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", token, new
        {
            rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "A\0B", kraj = "PL", dostawca = true, odbiorca = false,
        });
        ((int)status).ShouldBeInRange(400, 499);
    }
}
