using System.Globalization;
using System.Text;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Domain.UnitTests.Zalaczniki;

/// <summary>Fuzz deterministyczny sanityzatora nazw plików (etap 14a): własności niezmiennicze dla losowych i złośliwych wejść.</summary>
public sealed class NazwaPlikuFuzzTests
{
    private static readonly string[] Fragmenty =
    [
        "../", "..\\", "/", "\\", "\0", "\r\n", "\u202E", "\u200B", "\u2028", "\u2029", "\uFEFF", "<", ">", ":", "\"", "|", "?", "*",
        ".", " ", "CON", "NUL.txt", "%2e%2e%2f", "%00", "a", "Ż", "😀", "\uD800", "\uDC00", "\uD83D", "=cmd|' /C calc'!A0", "\t", "\u0085", "\u00AD",
    ];

    [Fact]
    public void Wynik_spelnia_wlasnosci_niezmiennicze_dla_losowych_wejsc()
    {
        var rnd = new Random(14_001);
        for (var iteration = 0; iteration < 20_000; iteration++)
        {
            var sb = new StringBuilder();
            var parts = rnd.Next(0, 40);
            for (var i = 0; i < parts; i++)
            {
                sb.Append(rnd.Next(4) == 0 ? ((char)rnd.Next(0, 0x10000)).ToString() : Fragmenty[rnd.Next(Fragmenty.Length)]);
            }

            var wynik = NazwaPliku.Sanityzuj(sb.ToString());
            Sprawdz(wynik, sb.ToString());
        }
    }

    [Theory]
    [InlineData("\uD800")]
    [InlineData("abc\uDC00def")]
    [InlineData("\uD83D")]
    public void Samotne_surogaty_sa_usuwane_bo_nie_da_sie_ich_zapisac_w_UTF8(string wejscie) => Sprawdz(NazwaPliku.Sanityzuj(wejscie), wejscie);

    [Fact]
    public void Obciecie_nie_rozcina_pary_surogatow()
    {
        var wejscie = new string('a', NazwaPliku.MaksymalnaDlugosc - 1) + "😀😀";
        var wynik = NazwaPliku.Sanityzuj(wejscie);
        Sprawdz(wynik, wejscie);
        wynik.Length.ShouldBeLessThanOrEqualTo(NazwaPliku.MaksymalnaDlugosc);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("raport.")]
    [InlineData("raport. . ")]
    public void Nazwy_zarezerwowane_i_koncowe_kropki_nie_przechodza(string wejscie) => Sprawdz(NazwaPliku.Sanityzuj(wejscie), wejscie);

    private static void Sprawdz(string wynik, string wejscie)
    {
        wynik.ShouldNotBeNullOrEmpty();
        wynik.Length.ShouldBeLessThanOrEqualTo(NazwaPliku.MaksymalnaDlugosc);
        wynik.IndexOfAny(['/', '\\', '<', '>', ':', '"', '|', '?', '*']).ShouldBe(-1, $"wejście: {Escape(wejscie)}");
        wynik.ShouldNotStartWith(".");
        wynik.EndsWith('.').ShouldBeFalse($"wejście: {Escape(wejscie)}");
        wynik.ShouldBe(wynik.Trim());
        foreach (var rune in wynik.EnumerateRunes())
        {
            rune.Value.ShouldNotBe(0xFFFD, $"wejście: {Escape(wejscie)}");
            var kategoria = Rune.GetUnicodeCategory(rune);
            kategoria.ShouldNotBe(UnicodeCategory.Control);
            kategoria.ShouldNotBe(UnicodeCategory.Format);
            kategoria.ShouldNotBe(UnicodeCategory.LineSeparator);
            kategoria.ShouldNotBe(UnicodeCategory.ParagraphSeparator);
            kategoria.ShouldNotBe(UnicodeCategory.Surrogate);
        }

        // Musi dać się zapisać w UTF-8 bez zastępowania znaków (Npgsql odrzuca niepoprawny tekst).
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        Should.NotThrow(() => strict.GetBytes(wynik));
        var zarezerwowane = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "LPT1" };
        zarezerwowane.ShouldNotContain(wynik.Split('.')[0].ToUpperInvariant(), $"wejście: {Escape(wejscie)}");
    }

    private static string Escape(string s) => string.Concat(s.Select(c => c < ' ' || c > '~' ? $"\\u{(int)c:X4}" : c.ToString()));
}
