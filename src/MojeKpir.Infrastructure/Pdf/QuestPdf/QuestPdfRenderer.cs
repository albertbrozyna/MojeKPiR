using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Wydruki;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MojeKpir.Infrastructure.Pdf.QuestPdf;

/// <summary>
/// Jedyne miejsce z typami QuestPDF (ADR-028, test <c>PdfLibraryIsolationTests</c>). Licencja Community: próg przychodu użytkownika opisany w ADR.
/// Krój Lato (SIL OFL) jest osadzony w pakiecie — polskie znaki nie zależą od czcionek systemu.
/// </summary>
internal sealed class QuestPdfRenderer : IPdfRenderer
{
    private const string Szary = "#555555";
    private const string Linia = "#C8CCD2";
    private const float WysokoscLogo = 48f;

    static QuestPdfRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.EnableCaching = true;
    }

    public void Renderuj(Wydruk wydruk, Stream cel)
    {
        ArgumentNullException.ThrowIfNull(wydruk);
        ArgumentNullException.ThrowIfNull(cel);
        Document.Create(d => d.Page(p =>
            {
                p.Size(wydruk.Poziomo ? PageSizes.A4.Landscape() : PageSizes.A4.Portrait());
                p.Margin(36);
                p.DefaultTextStyle(t => t.FontFamily("Lato").FontSize(9));
                p.Content().Column(c =>
                {
                    c.Spacing(12);
                    foreach (var blok in wydruk.Bloki)
                    {
                        Rysuj(c.Item(), blok, wydruk.Kolor);
                    }
                });
                p.Footer().PaddingTop(8).Row(r =>
                {
                    r.RelativeItem().Text(wydruk.Stopka ?? string.Empty).FontSize(7).FontColor(Szary);
                    r.AutoItem().PaddingLeft(12).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Szary));
                        Paginacja(t, wydruk.Paginacja);
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = wydruk.Tytul,
                Language = wydruk.Jezyk,
                Creator = "MojeKPiR",
                Producer = "MojeKPiR",
                CreationDate = wydruk.Data,
                ModifiedDate = wydruk.Data,
            })
            .GeneratePdf(cel);
    }

    public bool ObrazPoprawny(byte[] obraz)
    {
        ArgumentNullException.ThrowIfNull(obraz);
        try
        {
            using var _ = Image.FromBinaryData(obraz);
            return true;
        }
        catch (DocumentComposeException)
        {
            return false;
        }
    }

    private static void Paginacja(TextDescriptor t, string szablon)
    {
        var reszta = szablon;
        while (reszta.IndexOf('{', StringComparison.Ordinal) is >= 0 and var i && i + 2 < reszta.Length)
        {
            t.Span(reszta[..i]);
            if (reszta[i + 1] == '0')
            {
                t.CurrentPageNumber();
            }
            else
            {
                t.TotalPages();
            }

            reszta = reszta[(i + 3)..];
        }

        t.Span(reszta);
    }

    private static void Rysuj(IContainer k, BlokWydruku blok, string kolor)
    {
        switch (blok)
        {
            case BlokNaglowka n:
                Naglowek(k, n, kolor);
                break;
            case BlokKolumn n:
                k.Row(r =>
                {
                    r.Spacing(24);
                    foreach (var kolumna in n.Kolumny)
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().PaddingBottom(2).Text(kolumna.Tytul).FontSize(8).FontColor(kolor).Bold();
                            foreach (var linia in kolumna.Linie)
                            {
                                c.Item().Text(linia);
                            }
                        });
                    }
                });
                break;
            case BlokPol p:
                k.Column(c =>
                {
                    foreach (var pole in p.Pola)
                    {
                        c.Item().Row(r =>
                        {
                            r.ConstantItem(150).Text(pole.Etykieta).FontColor(Szary);
                            var tekst = r.RelativeItem().Text(pole.Wartosc);
                            if (pole.Wyroznione)
                            {
                                tekst.Bold().FontSize(11);
                            }
                        });
                    }
                });
                break;
            case BlokTekstu t:
                k.Column(c =>
                {
                    if (t.Tytul is not null)
                    {
                        c.Item().PaddingBottom(2).Text(t.Tytul).FontSize(8).FontColor(kolor).Bold();
                    }

                    var tekst = c.Item().Text(t.Tekst);
                    if (t.Wyrozniony)
                    {
                        tekst.Bold();
                    }
                });
                break;
            case BlokTabeli t:
                Tabela(k, t, kolor);
                break;
            case BlokKoduQr q:
                KodQr(k, q, kolor);
                break;
            default:
                throw new NotSupportedException($"Nieobsługiwany blok wydruku: {blok.GetType().Name}.");
        }
    }

    private static void Naglowek(IContainer k, BlokNaglowka n, string kolor) => k.BorderBottom(1.5f).BorderColor(kolor).PaddingBottom(8).Row(r =>
    {
        r.RelativeItem().Column(c =>
        {
            c.Item().Text(n.Tytul).FontSize(16).Bold().FontColor(kolor);
            if (n.Dopisek is not null)
            {
                c.Item().Text(n.Dopisek).FontSize(10).Bold();
            }
        });
        if (n.Logo is not null)
        {
            r.ConstantItem(160).AlignRight().Height(WysokoscLogo).AlignRight().Image(n.Logo).FitArea();
        }
    });

    /// <summary>Kod ok. 3,2 cm — większy niż minimum czytelne dla telefonu z odległości ręki.</summary>
    private static void KodQr(IContainer k, BlokKoduQr q, string kolor) => k.ShowEntire().Row(r =>
    {
        r.Spacing(16);
        r.ConstantItem(120).Column(c =>
        {
            c.Item().Width(92).Image(q.Png);
            c.Item().Text(q.Podpis).FontSize(6);
        });
        r.RelativeItem().Column(c =>
        {
            c.Item().PaddingBottom(2).Text(q.Tytul).FontSize(8).FontColor(kolor).Bold();
            foreach (var pole in q.Pola)
            {
                c.Item().Text(t =>
                {
                    t.Span($"{pole.Etykieta}: ").FontColor(Szary);
                    t.Span(pole.Wartosc);
                });
            }

            if (q.Uwaga is not null)
            {
                c.Item().PaddingTop(4).Text(q.Uwaga).Bold();
            }
        });
    });

    private static void Tabela(IContainer k, BlokTabeli t, string kolor) => k.Column(c =>
    {
        if (t.Tytul is not null)
        {
            c.Item().PaddingBottom(3).Text(t.Tytul).FontSize(8).FontColor(kolor).Bold();
        }

        c.Item().Table(tabela =>
        {
            tabela.ColumnsDefinition(d =>
            {
                foreach (var kolumna in t.Kolumny)
                {
                    d.RelativeColumn(kolumna.Waga);
                }
            });
            tabela.Header(h =>
            {
                foreach (var kolumna in t.Kolumny)
                {
                    Komorka(h.Cell().Background(kolor).Padding(4), kolumna).Text(kolumna.Naglowek).FontSize(8).Bold().FontColor("#FFFFFF");
                }
            });
            foreach (var wiersz in t.Wiersze)
            {
                for (var i = 0; i < t.Kolumny.Count; i++)
                {
                    Komorka(tabela.Cell().BorderBottom(0.5f).BorderColor(Linia).Padding(4), t.Kolumny[i]).Text(i < wiersz.Count ? wiersz[i] : string.Empty);
                }
            }

            if (t.Suma is { } suma)
            {
                for (var i = 0; i < t.Kolumny.Count; i++)
                {
                    Komorka(tabela.Cell().BorderTop(1).BorderColor(kolor).Padding(4), t.Kolumny[i]).Text(i < suma.Count ? suma[i] : string.Empty).Bold();
                }
            }
        });
    });

    private static IContainer Komorka(IContainer k, KolumnaWydruku kolumna) => kolumna.DoPrawej ? k.AlignRight() : k;
}

internal static class PdfInfrastructure
{
    public static IServiceCollection AddPdf(this IServiceCollection services) => services.AddSingleton<IPdfRenderer, QuestPdfRenderer>();
}
