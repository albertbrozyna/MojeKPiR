using System.Text;

namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Przykładowe załączniki generowane w kodzie (minimalny PDF i plik tekstowy) przypięte do pierwszych kontrahentów demo.</summary>
internal sealed class ZalacznikiDemoContributor : IDemoDataContributor
{
    public string Name => "Załączniki";

    public int Order => 20;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        if (!context.Items.TryGetValue(KontrahenciDemoContributor.ItemKey, out var raw) || raw is not List<Guid> ids || ids.Count == 0)
        {
            return;
        }

        await Upload(context, ids[0], "umowa-ramowa-demo.pdf", "application/pdf", MinimalPdf("UMOWA RAMOWA - DANE FIKCYJNE (DEMO)"), cancellationToken).ConfigureAwait(false);
        if (ids.Count > 1)
        {
            await Upload(context, ids[1], "notatka-demo.txt", "text/plain", Encoding.UTF8.GetBytes("Notatka demonstracyjna. Wszystkie dane w tym pliku są fikcyjne.\n"), cancellationToken).ConfigureAwait(false);
        }
    }

    private static Task<Guid> Upload(DemoContext context, Guid kontrahent, string nazwa, string typ, byte[] bytes, CancellationToken ct) =>
        context.Api.UploadAsync(
            "/api/v1/zalaczniki",
            new Dictionary<string, string> { ["wlascicielTyp"] = "kontrahent", ["wlascicielId"] = kontrahent.ToString() },
            "plik", nazwa, typ, bytes, ct);

    /// <summary>Jednostronicowy, poprawnie zbudowany PDF z jednym wierszem tekstu (bez zewnętrznych bibliotek).</summary>
    internal static byte[] MinimalPdf(string text)
    {
        var safe = text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
        var stream = $"BT /F1 14 Tf 50 780 Td ({safe}) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(sb.Length);
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = sb.Length;
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
