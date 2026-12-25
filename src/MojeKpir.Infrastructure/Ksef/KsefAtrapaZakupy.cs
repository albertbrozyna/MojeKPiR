using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>Faktura dostępna dla nabywcy i sprzedawcy w symulatorze.</summary>
public sealed record ZakupAtrapy(
    string Nabywca, string NumerKsef, string Numer, DateOnly Wystawiono, DateTimeOffset Zapisano, string Sprzedawca, string? Nazwa, decimal Netto, decimal Vat, decimal Brutto, string Waluta, string Rodzaj, byte[] Plik)
{
    /// <summary>Skrót na liście faktur; test może go zafałszować.</summary>
    public string Skrot { get; set; } = Convert.ToBase64String(SHA256.HashData(Plik));

    public string? NabywcaNazwa { get; init; }
}

/// <summary>Lista faktur (nabywcy i sprzedawcy) i pliki faktur zakupu: stronicowanie, limit wyników, znacznik HWM i granice zakresu dat jak w dokumentacji KSeF 2.0.</summary>
public sealed partial class SerwerAtrapyKsef
{
    public List<ZakupAtrapy> Zakupy { get; } = [];

    /// <summary>Znacznik kompletności; <c>null</c> — bieżąca chwila.</summary>
    public DateTimeOffset? Hwm { get; set; }

    /// <summary>Limit wyników jednego zapytania (w KSeF 10 000).</summary>
    public int MaksWynikow { get; set; } = 10_000;

    /// <summary>Dodaje fakturę FA jako dostępną dla nabywcy z pliku.</summary>
    public ZakupAtrapy DodajZakup(byte[] plik, DateTimeOffset zapisano, string? numerKsef = null)
    {
        using var strumien = new MemoryStream(plik, writable: false);
        var fa = BezpiecznyXml.Wczytaj(strumien, 5_000_000).Root!;
        XElement Czesc(string nazwa) => fa.Elements().First(e => e.Name.LocalName == nazwa);
        string? Pole(string czesc, string nazwa) => Czesc(czesc).Descendants().FirstOrDefault(e => e.Name.LocalName == nazwa)?.Value;
        decimal Suma(string poczatek) => Czesc("Fa").Elements().Where(e => e.Name.LocalName.StartsWith(poczatek, StringComparison.Ordinal) && !e.Name.LocalName.EndsWith('W'))
            .Sum(e => decimal.Parse(e.Value, CultureInfo.InvariantCulture));
        var nip = Pole("Podmiot1", "NIP")!;
        if (numerKsef is null)
        {
            var dane = string.Create(CultureInfo.InvariantCulture, $"{nip}-{zapisano:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}");
            numerKsef = $"{dane}-{NumerKsef.Suma(dane)}";
        }

        var rodzaj = (Pole("Fa", "RodzajFaktury") ?? "VAT").Replace("_", string.Empty, StringComparison.Ordinal);
        var zakup = new ZakupAtrapy(
            Pole("Podmiot2", "NIP") ?? string.Empty, numerKsef, Pole("Fa", "P_2")!, DateOnly.Parse(Pole("Fa", "P_1")!, CultureInfo.InvariantCulture), zapisano, nip, Pole("Podmiot1", "Nazwa"),
            Suma("P_13_"), Suma("P_14_"), decimal.Parse(Pole("Fa", "P_15")!, CultureInfo.InvariantCulture), Pole("Fa", "KodWaluty")!,
            string.Concat(rodzaj[..1], rodzaj[1..].ToLowerInvariant()), plik) { NabywcaNazwa = Pole("Podmiot2", "Nazwa") };
        lock (_blokada)
        {
            Zakupy.Add(zakup);
        }

        return zakup;
    }

    private HttpResponseMessage ListaZakupow(string nip, JsonNode z, string zapytanie)
    {
        var parametry = zapytanie.TrimStart('?').Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[^1]);
        var (strona, rozmiar) = (int.Parse(parametry["pageOffset"], CultureInfo.InvariantCulture), int.Parse(parametry["pageSize"], CultureInfo.InvariantCulture));
        var zakres = z["dateRange"]!;
        var teraz = _time.GetUtcNow();
        var od = zakres["from"]!.GetValue<DateTimeOffset>();
        var koniec = zakres["to"]?.GetValue<DateTimeOffset>() ?? teraz;
        var hwm = Hwm ?? teraz;
        var podmiot = z["subjectType"]!.GetValue<string>();
        if (podmiot is not ("Subject1" or "Subject2") || zakres["dateType"]!.GetValue<string>() != "PermanentStorage" || parametry["sortOrder"] != "Asc"
            || rozmiar is < 10 or > 250 || koniec < od || koniec - od > TimeSpan.FromDays(100))
        {
            return Blad(21405, "Błąd walidacji danych wejściowych.");
        }

        if (od > hwm)
        {
            return Blad(21183, "Zakres filtrowania wykracza poza dostępny zakres danych.");
        }

        var koniecZakresu = koniec < hwm ? koniec : hwm;
        var wszystkie = Zakupy.Where(f => (podmiot == "Subject1" ? f.Sprzedawca : f.Nabywca) == nip && f.Zapisano >= od && f.Zapisano <= koniecZakresu).OrderBy(f => f.Zapisano).ThenBy(f => f.NumerKsef, StringComparer.Ordinal).ToList();
        var dostepne = wszystkie.Take(MaksWynikow).ToList();
        var wynik = dostepne.Skip(strona * rozmiar).Take(rozmiar).ToList();
        var ostatnia = (strona + 1) * rozmiar >= dostepne.Count;
        return Json(new
        {
            hasMore = !ostatnia || wszystkie.Count > dostepne.Count, isTruncated = ostatnia && wszystkie.Count > dostepne.Count, permanentStorageHwmDate = hwm,
            invoices = wynik.Select(f => new
            {
                ksefNumber = f.NumerKsef, invoiceNumber = f.Numer, issueDate = f.Wystawiono, invoicingDate = f.Zapisano, acquisitionDate = f.Zapisano, permanentStorageDate = f.Zapisano,
                seller = new { nip = f.Sprzedawca, name = f.Nazwa }, buyer = new { identifier = f.Nabywca.Length == 0 ? new { type = "None", value = (string?)null } : new { type = "Nip", value = (string?)f.Nabywca }, name = f.NabywcaNazwa }, netAmount = f.Netto, grossAmount = f.Brutto, vatAmount = f.Vat,
                currency = f.Waluta, invoicingMode = "Online", invoiceType = f.Rodzaj, formCode = new { systemCode = "FA (3)", schemaVersion = "1-0E", value = "FA" }, isSelfInvoicing = false,
                hasAttachment = false, invoiceHash = f.Skrot,
            }).ToList(),
        });
    }

    private HttpResponseMessage PlikZakupu(string nip, string numer) => Zakupy.FirstOrDefault(f => f.Nabywca == nip && f.NumerKsef == numer) is { } f
        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(f.Plik) { Headers = { { "x-ms-meta-hash", f.Skrot } } } }
        : Blad(21164, "Faktura o podanym identyfikatorze nie istnieje.");
}
