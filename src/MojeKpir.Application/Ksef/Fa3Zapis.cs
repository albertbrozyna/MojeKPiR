using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Application.Ksef;

/// <summary>Rachunek do zapłaty wpisywany do części płatności.</summary>
public sealed record RachunekFa(string Numer, string? Bank);

/// <summary>
/// Dane wejściowe zapisu faktury w strukturze FA. <paramref name="Dzis"/> — dzień sprawdzenia; <paramref name="MetodaKasowa"/> — sprzedawca rozlicza VAT metodą kasową
/// (art. 21 ust. 1 ustawy o VAT); <paramref name="PrzyczynaKorekty"/> — nazwa przyczyny ze słownika.
/// </summary>
public sealed record KontekstFa(Faktura Faktura, RegulaFa Regula, DateOnly Dzis, bool MetodaKasowa = false, RachunekFa? Rachunek = null, string? PrzyczynaKorekty = null)
{
    /// <summary>Numery KSeF dokumentów, do których faktura się odwołuje, wg ich własnych numerów.</summary>
    public IReadOnlyDictionary<string, string> NumeryKsef { get; init; } = new Dictionary<string, string>();

    public string? NumerKsef(string numerFaktury) => NumeryKsef.GetValueOrDefault(numerFaktury);

    public XNamespace Ns { get; } = Regula.PrzestrzenNazw;

    /// <summary>Stawki obecne na fakturze (także przed korektą), znane regule.</summary>
    public IEnumerable<StawkaFa> StawkiFaktury => StawkiKody.Select(Regula.Stawka).OfType<StawkaFa>();

    public IEnumerable<string> StawkiKody =>
        Faktura.Pozycje.Concat(Faktura.Korekta?.PozycjePrzed ?? []).Select(p => p.StawkaVat).Distinct(StringComparer.Ordinal);

    public XElement Pole(string nazwa, object wartosc) => new(Ns + nazwa, wartosc);

    /// <summary>Pole tekstowe typu token: bez znaków zakazanych w KSeF i nadmiarowych odstępów; pusta wartość nie tworzy pola.</summary>
    public XElement? Tekst(string nazwa, string? wartosc, int maks = 256) =>
        TekstFa.Token(wartosc) is { Length: > 0 } t ? new XElement(Ns + nazwa, t.Length <= maks ? t : TekstFa.Token(t[..maks])) : null;

    public XElement Kwota(string nazwa, decimal wartosc) => new(Ns + nazwa, TekstFa.Kwota(wartosc));

    public XElement Liczba(string nazwa, decimal wartosc) => new(Ns + nazwa, TekstFa.Liczba(wartosc));

    public XElement Data(string nazwa, DateOnly dzien) => new(Ns + nazwa, dzien.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}

/// <summary>Część pliku FA. Nowe pole lub adnotacja = nowa klasa zarejestrowana w kontenerze (także z pluginu), bez zmiany istniejących.</summary>
public interface ISekcjaFa
{
    /// <summary>Sekcje elementu <c>Fa</c> trafiają do niego, pozostałe — wprost do elementu głównego.</summary>
    bool WElemencieFa { get; }

    /// <summary>Kolejność w pliku — schemat wymaga stałej kolejności elementów.</summary>
    int Kolejnosc { get; }

    IEnumerable<XElement?> Buduj(KontekstFa k);
}

/// <summary>Zapisuje fakturę do XML struktury FA z zarejestrowanych sekcji; ten sam dokument i te same ustawienia dają te same bajty.</summary>
public sealed class ZapisFa(IEnumerable<ISekcjaFa> sekcje)
{
    /// <summary>Miejsce elementu <c>Fa</c> wśród sekcji głównych.</summary>
    public const int KolejnoscFa = 100;

    public byte[] Zapisz(KontekstFa k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var uporzadkowane = sekcje.OrderBy(s => s.Kolejnosc).ToList();
        IEnumerable<XElement?> Czesc(Func<ISekcjaFa, bool> warunek) => uporzadkowane.Where(warunek).SelectMany(s => s.Buduj(k));
        var dokument = new XDocument(new XElement(
            k.Ns + "Faktura",
            Czesc(s => !s.WElemencieFa && s.Kolejnosc < KolejnoscFa),
            new XElement(k.Ns + "Fa", Czesc(s => s.WElemencieFa)),
            Czesc(s => !s.WElemencieFa && s.Kolejnosc >= KolejnoscFa)));
        using var bufor = new MemoryStream();
        using (var pisarz = XmlWriter.Create(bufor, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Indent = true, NewLineChars = "\n" }))
        {
            dokument.Save(pisarz);
        }

        return bufor.ToArray();
    }
}

/// <summary>Tekst i liczby w zapisie wymaganym przez schemat FA i KSeF.</summary>
public static partial class TekstFa
{
    public static string Kwota(decimal wartosc) => (wartosc == 0m ? 0m : wartosc).ToString("0.00", CultureInfo.InvariantCulture);

    public static string Liczba(decimal wartosc) => (wartosc == 0m ? 0m : wartosc).ToString("0.########", CultureInfo.InvariantCulture);

    /// <summary>Tekst w jednej linii z pojedynczymi odstępami.</summary>
    public static string Token(string? tekst) => Odstepy().Replace(BezZakazanych(tekst), " ").Trim();

    /// <summary>
    /// Tekst bez znaków, których nie dopuszcza XML 1.0 albo KSeF (<c>weryfikacja-faktury.md</c>): sterujących, niekodowanych par zastępczych i „niecharakterów” Unicode.
    /// </summary>
    public static string BezZakazanych(string? tekst)
    {
        if (string.IsNullOrEmpty(tekst))
        {
            return string.Empty;
        }

        var wynik = new StringBuilder(tekst.Length);
        for (var reszta = tekst.AsSpan(); reszta.Length > 0;)
        {
            var status = Rune.DecodeFromUtf16(reszta, out var znak, out var dlugosc);
            reszta = reszta[dlugosc..];
            if (status == OperationStatus.Done && Dozwolony(znak.Value))
            {
                wynik.Append(znak.ToString());
            }
        }

        return wynik.ToString();
    }

    public static bool Dozwolony(int znak) => znak switch
    {
        '\t' or '\n' or '\r' => true,
        < 0x20 => false,
        >= 0x7F and <= 0x84 or >= 0x86 and <= 0x9F or >= 0xFDD0 and <= 0xFDEF => false,
        _ => (znak & 0xFFFE) != 0xFFFE,
    };

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Odstepy();
}

/// <summary>Identyfikator strony faktury rozpoznany na potrzeby FA: NIP, numer VAT UE albo żaden z nich.</summary>
internal static class IdentyfikatorFa
{
    public static string? Nip(StronaFaktury s) => Domain.SharedKernel.Identyfikatory.Nip.Create(s.Nip) is { IsSuccess: true } n ? n.Value.Value : null;

    public static NumerVatUe? VatUe(StronaFaktury s) => NumerVatUe.Create(s.Nip) is { IsSuccess: true } n && n.Value.Prefiks != "PL" ? n.Value : null;

    /// <summary>Podany numer nie jest ani NIP, ani numerem VAT UE.</summary>
    public static bool Nierozpoznany(StronaFaktury s) => !string.IsNullOrWhiteSpace(s.Nip) && Nip(s) is null && VatUe(s) is null;
}
