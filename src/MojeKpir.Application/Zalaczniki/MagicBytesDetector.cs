namespace MojeKpir.Application.Zalaczniki;

/// <summary>
/// Wykrywanie typu po sygnaturze: PDF, JPEG, PNG, XML i zwykły tekst (UTF-8 bez bajtów zerowych). Wszystko inne (w tym pliki wykonywalne,
/// archiwa, Office) jest odrzucane — brak rozpakowywania archiwów (zip bomb). Deklarowany Content-Type i rozszerzenie nie mają znaczenia.
/// </summary>
internal sealed class MagicBytesDetector : IContentTypeDetector
{
    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Xml = "application/xml";
    public const string Text = "text/plain";

    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] XmlMagic = "<?xml"u8.ToArray();

    public string? Detect(ReadOnlySpan<byte> head)
    {
        if (head.IsEmpty)
        {
            return null;
        }

        // Dopuszczamy BOM UTF-8 przed sygnaturą XML/tekstem.
        var bez = head.StartsWith<byte>([0xEF, 0xBB, 0xBF]) ? head[3..] : head;
        if (head.StartsWith(PdfMagic))
        {
            return Pdf;
        }

        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return Jpeg;
        }

        if (head.StartsWith(PngMagic))
        {
            return Png;
        }

        if (bez.StartsWith(XmlMagic))
        {
            return Xml;
        }

        return JestTekstem(bez) ? Text : null;
    }

    /// <summary>Tekst: poprawny UTF-8 (z tolerancją uciętego znaku na końcu próbki), bez NUL i bez znaków sterujących poza \t \n \r \f.</summary>
    private static bool JestTekstem(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            if (b == 0 || (b < 0x20 && b is not (0x09 or 0x0A or 0x0D or 0x0C)))
            {
                return false;
            }
        }

        var status = System.Text.Unicode.Utf8.IsValid(bytes);
        if (status)
        {
            return true;
        }

        // Próbka mogła uciąć wielobajtowy znak — odetnij do 3 bajtów od końca i sprawdź ponownie.
        for (var cut = 1; cut <= 3 && cut < bytes.Length; cut++)
        {
            if (System.Text.Unicode.Utf8.IsValid(bytes[..^cut]))
            {
                return true;
            }
        }

        return false;
    }
}
