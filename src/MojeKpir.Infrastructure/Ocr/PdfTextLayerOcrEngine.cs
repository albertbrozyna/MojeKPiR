using MojeKpir.Application.Ocr;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MojeKpir.Infrastructure.Ocr;

/// <summary>
/// Silnik „tekst z warstwy tekstowej PDF” (PdfPig, Apache-2.0) — bez rozpoznawania obrazu, więc dokładny i szybki; używany przed OCR. PDF bez warstwy tekstowej
/// (skan) kończy się błędem <c>ocr.brak_warstwy_tekstowej</c> (rasteryzacja stron do OCR jest poza zakresem — BACKLOG O-17a-1). Wejście jest niezaufane:
/// limit stron i słów, tryb tylko-do-odczytu (nie wykonuje skryptów, nie otwiera zasobów zewnętrznych), przerwanie po limicie czasu.
/// </summary>
public sealed class PdfTextLayerOcrEngine : IOcrEngine
{
    public const string KodSilnika = "pdf-tekst";
    private const int MaksSlow = 200_000;

    public string Kod => KodSilnika;

    public int Priorytet => 10;

    public bool Dostepny => true;

    public bool Obsluguje(string typTresci) => typTresci == "application/pdf";

    public Task<TekstDokumentu> RozpoznajAsync(WejscieOcr wejscie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wejscie);
        var bajty = wejscie.Tresc.ToArray();
        var maksStron = wejscie.MaksStron;
        // PdfPig jest synchroniczny: praca poza wątkiem żądania; po przekroczeniu limitu czasu wywołujący przestaje czekać (pętla stron sprawdza token).
        return Task.Run(() => Wczytaj(bajty, maksStron, cancellationToken), cancellationToken).WaitAsync(cancellationToken);
    }

    private static TekstDokumentu Wczytaj(byte[] bajty, int maksStron, CancellationToken cancellationToken)
    {
        try
        {
            using var dokument = PdfDocument.Open(bajty, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            if (dokument.NumberOfPages > maksStron)
            {
                throw new OcrException("ocr.za_duzo_stron");
            }

            var linie = new List<LiniaOcr>();
            var slowa = 0;
            foreach (var strona in dokument.GetPages())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var lista = strona.GetWords().ToList();
                slowa += lista.Count;
                if (slowa > MaksSlow)
                {
                    throw new OcrException("ocr.za_duzo_tekstu");
                }

                linie.AddRange(ZbudujLinie(strona, lista));
            }

            return linie.Count == 0
                ? throw new OcrException("ocr.brak_warstwy_tekstowej")
                : new TekstDokumentu(linie, KodSilnika, dokument.NumberOfPages);
        }
        catch (OcrException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // parser niezaufanego PDF może rzucić dowolny wyjątek; do wyniku trafia tylko stabilny kod (bez treści pliku)
        catch (Exception)
#pragma warning restore CA1031
        {
            throw new OcrException("ocr.pdf_nieczytelny");
        }
    }

    /// <summary>Słowa → linie (klaster po środku pionowym), a każda linia dzielona na segmenty przy dużych odstępach poziomych (układ kolumnowy: sprzedawca | nabywca).</summary>
    private static IEnumerable<LiniaOcr> ZbudujLinie(Page strona, IReadOnlyList<Word> slowa)
    {
        var szerokosc = (decimal)Math.Max(strona.Width, 1d);
        var wysokosc = (decimal)Math.Max(strona.Height, 1d);
        var posortowane = slowa.Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderByDescending(w => w.BoundingBox.Bottom + (w.BoundingBox.Height / 2)).ToList();
        var wiersze = new List<List<Word>>();
        double? srodek = null;
        foreach (var w in posortowane)
        {
            var c = w.BoundingBox.Bottom + (w.BoundingBox.Height / 2);
            if (srodek is { } s && wiersze.Count > 0 && Math.Abs(c - s) <= Math.Max(w.BoundingBox.Height, 1d) * 0.5)
            {
                wiersze[^1].Add(w);
            }
            else
            {
                wiersze.Add([w]);
                srodek = c;
            }
        }

        foreach (var wiersz in wiersze)
        {
            var wgX = wiersz.OrderBy(w => w.BoundingBox.Left).ToList();
            var segment = new List<Word>();
            foreach (var w in wgX)
            {
                if (segment.Count > 0 && w.BoundingBox.Left - segment[^1].BoundingBox.Right > Math.Max(w.BoundingBox.Height, segment[^1].BoundingBox.Height) * 1.5)
                {
                    yield return Segment(segment, strona.Number, szerokosc, wysokosc);
                    segment = [];
                }

                segment.Add(w);
            }

            if (segment.Count > 0)
            {
                yield return Segment(segment, strona.Number, szerokosc, wysokosc);
            }
        }
    }

    private static LiniaOcr Segment(List<Word> slowa, int numerStrony, decimal szerokoscStrony, decimal wysokoscStrony)
    {
        var lewo = slowa.Min(w => w.BoundingBox.Left);
        var prawo = slowa.Max(w => w.BoundingBox.Right);
        var dol = slowa.Min(w => w.BoundingBox.Bottom);
        var gora = slowa.Max(w => w.BoundingBox.Top);
        var region = new RegionOcr(
            numerStrony,
            Math.Round(Math.Clamp((decimal)lewo / szerokoscStrony, 0m, 1m), 4),
            Math.Round(Math.Clamp((wysokoscStrony - (decimal)gora) / wysokoscStrony, 0m, 1m), 4),
            Math.Round(Math.Clamp((decimal)(prawo - lewo) / szerokoscStrony, 0m, 1m), 4),
            Math.Round(Math.Clamp((decimal)(gora - dol) / wysokoscStrony, 0m, 1m), 4));
        return new LiniaOcr(string.Join(' ', slowa.Select(w => w.Text)), region, 1m);
    }
}
