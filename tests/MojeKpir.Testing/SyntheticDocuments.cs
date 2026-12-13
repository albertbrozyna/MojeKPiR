using System.IO.Compression;
using System.Text;

namespace MojeKpir.Testing;

/// <summary>Syntetyczne dokumenty do testów odczytu danych (OCR): PDF z warstwą tekstową i PNG z narysowanym tekstem — generowane w kodzie, zero danych rzeczywistych.</summary>
public static class SyntheticDocuments
{
    /// <summary>Linia tekstu PDF: pozycja (punkty od lewego dolnego rogu strony) i tekst ASCII.</summary>
    public readonly record struct PdfLine(int X, int Y, string Text);

    /// <summary>Faktura testowa (ASCII, dwie kolumny: sprzedawca z lewej, nabywca z prawej); wszystkie liczby i NIP-y poprawne (suma kontrolna), dane wymyślone.</summary>
    public static IReadOnlyList<PdfLine> InvoiceLines(
        string seller = "ACME Sp. z o.o.", string sellerNip = "5260250274", string buyer = "Klient Testowy S.A.", string buyerNip = "7740001454",
        string number = "FV/12/2026", string date = "2026-12-01", string net = "1000,00", string vat = "230,00", string gross = "1230,00",
        string iban = "PL61 1090 1014 0000 0712 1981 2874") =>
    [
        new(50, 800, $"Faktura VAT nr {number}"),
        new(50, 780, $"Data wystawienia: {date}"),
        new(50, 740, "Sprzedawca"),
        new(320, 740, "Nabywca"),
        new(50, 725, seller),
        new(320, 725, buyer),
        new(50, 710, $"NIP: {sellerNip}"),
        new(320, 710, $"NIP: {buyerNip}"),
        new(50, 640, "Wartosc netto        VAT        Wartosc brutto"),
        new(50, 625, $"Razem        {net}        {vat}        {gross}"),
        new(50, 580, $"Do zaplaty: {gross} PLN"),
        new(50, 560, $"Nr rachunku: {iban}"),
    ];

    public static byte[] Pdf(IEnumerable<PdfLine> lines, int width = 595, int height = 842)
    {
        var content = new StringBuilder("BT\n/F1 10 Tf\n");
        foreach (var l in lines)
        {
            content.Append(System.Globalization.CultureInfo.InvariantCulture, $"1 0 0 1 {l.X} {l.Y} Tm ({Escape(l.Text)}) Tj\n");
        }

        content.Append("ET\n");
        return BuildPdf(content.ToString(), width, height);
    }

    /// <summary>PDF bez warstwy tekstowej (jak skan) — pusta zawartość strony.</summary>
    public static byte[] PdfWithoutText() => BuildPdf(string.Empty, 595, 842);

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    private static byte[] BuildPdf(string content, int width, int height)
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }

        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    // ---------- PNG z narysowanym tekstem (czcionka bitmapowa 5x7, tylko znaki potrzebne do testów) ----------

    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['F'] = ["#####", "#....", "#....", "####.", "#....", "#....", "#...."],
        ['A'] = [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['K'] = ["#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#"],
        ['T'] = ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
        ['U'] = ["#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
        ['R'] = ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
        ['1'] = ["..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###."],
        ['2'] = [".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"],
        ['3'] = ["####.", "....#", "....#", ".###.", "....#", "....#", "####."],
        [' '] = [".....", ".....", ".....", ".....", ".....", ".....", "....."],
    };

    /// <summary>PNG (skala szarości, 8 bit) z tekstem z dozwolonych znaków <c>FAKTUR123</c> i spacji, powiększony <paramref name="scale"/> razy.</summary>
    public static byte[] PngWithText(string text, int scale = 10)
    {
        var cols = text.Length * 6 * scale;
        var rows = 7 * scale;
        var width = cols + (40 * scale / 10);
        var height = rows + (40 * scale / 10);
        var pixels = new byte[height, width];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[y, x] = 255;
            }
        }

        var offset = 20 * scale / 10;
        for (var i = 0; i < text.Length; i++)
        {
            var glyph = Glyphs[text[i]];
            for (var gy = 0; gy < 7; gy++)
            {
                for (var gx = 0; gx < 5; gx++)
                {
                    if (glyph[gy][gx] != '#')
                    {
                        continue;
                    }

                    for (var dy = 0; dy < scale; dy++)
                    {
                        for (var dx = 0; dx < scale; dx++)
                        {
                            pixels[offset + (gy * scale) + dy, offset + (((i * 6) + gx) * scale) + dx] = 0;
                        }
                    }
                }
            }
        }

        return EncodePng(pixels, width, height);
    }

    /// <summary>PNG jednokolorowy (bez tekstu).</summary>
    public static byte[] BlankPng(int width = 64, int height = 64)
    {
        var pixels = new byte[height, width];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[y, x] = 255;
            }
        }

        return EncodePng(pixels, width, height);
    }

    private static byte[] EncodePng(byte[,] pixels, int width, int height)
    {
        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < width; x++)
            {
                raw.WriteByte(pixels[y, x]);
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(z);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        WriteInt(ihdr, 0, width);
        WriteInt(ihdr, 4, height);
        ihdr[8] = 8;
        ihdr[9] = 0;
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteInt(len, 0, data.Length);
        s.Write(len);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        var crcInput = typeBytes.Concat(data).ToArray();
        var crc = new byte[4];
        WriteInt(crc, 0, (int)Crc32(crcInput));
        s.Write(crc);
    }

    private static void WriteInt(byte[] b, int o, int v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
