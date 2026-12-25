using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Domain.Cykliczne;

public enum ZrodloCeny
{
    /// <summary>Cena zapisana w harmonogramie, z ewentualnymi zmianami od wskazanego dnia.</summary>
    Stala = 1,

    /// <summary>Cena obowiązująca w katalogu w chwili tworzenia faktury.</summary>
    Katalog = 2,
}

/// <summary>
/// Data sprzedaży na fakturze. Wybiera człowiek, bo zależy ona od umowy: usługę rozliczaną okresami uznaje się za wykonaną z upływem okresu
/// (art. 19a ust. 3 ustawy o VAT) — odpowiada temu <see cref="KoniecOkresu"/>.
/// </summary>
public enum DataSprzedazyCyklu
{
    DzienWystawienia = 1,
    KoniecOkresu = 2,
    PoczatekOkresu = 3,
}

/// <summary>Nowa cena obowiązująca na fakturach wystawianych od podanego dnia.</summary>
public sealed record ZmianaCeny(DateOnly Od, decimal Cena);

/// <summary>Pozycja wzorca. <see cref="Nazwa"/> może zawierać zmienne, np. <c>{miesiac}</c>.</summary>
public sealed record PozycjaCykliczna(
    string Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string StawkaVat, string? Pkwiu, string? StawkaRyczaltu, string? Cn, Guid? PozycjaKataloguId,
    ZrodloCeny ZrodloCeny, IReadOnlyList<ZmianaCeny> ZmianyCeny)
{
    public const int MaksZmianCeny = 24;

    /// <summary>Cena stała na dany dzień: ostatnia zmiana, która już obowiązuje, albo cena początkowa.</summary>
    public decimal CenaNaDzien(DateOnly dzien) => ZmianyCeny.Where(z => z.Od <= dzien).MaxBy(z => z.Od)?.Cena ?? CenaJednostkowa;

    internal bool TaSama(PozycjaCykliczna inna) => this with { ZmianyCeny = inna.ZmianyCeny } == inna && ZmianyCeny.SequenceEqual(inna.ZmianyCeny);
}

/// <summary>Wzorzec faktury bez dat i kontrahenta. <see cref="Jezyk"/> to język zmiennych, wydruku i wiadomości.</summary>
public sealed record TrescFakturyCyklicznej(
    string Waluta, string Jezyk, MetodaLiczeniaFaktury MetodaLiczenia, DataSprzedazyCyklu DataSprzedazy, int? DniPlatnosci, bool MechanizmPodzielonejPlatnosci,
    string? PodstawaZwolnieniaKod, string? PodstawaZwolnieniaPrzepis, string? Uwagi, IReadOnlyList<PozycjaCykliczna> Pozycje)
{
    public const int MaksDniPlatnosci = 365;
    public const int MaksPozycji = 100;

    internal bool TaSama(TrescFakturyCyklicznej inna) =>
        this with { Pozycje = inna.Pozycje } == inna && Pozycje.Count == inna.Pozycje.Count && Pozycje.Zip(inna.Pozycje).All(p => p.First.TaSama(p.Second));

    internal void Waliduj(Dictionary<string, string[]> bledy)
    {
        if (Waluta is not { Length: 3 } || !Waluta.All(char.IsAsciiLetterUpper))
        {
            bledy["waluta"] = ["Kod waluty to 3 wielkie litery (ISO 4217)."];
        }

        if (!Enum.IsDefined(MetodaLiczenia))
        {
            bledy["metodaLiczenia"] = ["Metoda liczenia: OdNetto lub OdBrutto."];
        }

        if (!Enum.IsDefined(DataSprzedazy))
        {
            bledy["dataSprzedazy"] = ["Wybierz sposób ustalenia daty sprzedaży."];
        }

        if (DniPlatnosci is < 0 or > MaksDniPlatnosci)
        {
            bledy["dniPlatnosci"] = [$"Termin płatności: 0–{MaksDniPlatnosci} dni."];
        }

        if (Pozycje.Count is 0 or > MaksPozycji)
        {
            bledy["pozycje"] = [$"Harmonogram ma od 1 do {MaksPozycji} pozycji."];
        }

        for (var i = 0; i < Pozycje.Count; i++)
        {
            var p = Pozycje[i];
            var pole = $"pozycje[{i}]";
            if (string.IsNullOrWhiteSpace(p.Nazwa) || p.Nazwa.Length > Faktura.MaksymalnaDlugoscPozycji)
            {
                bledy[$"{pole}.nazwa"] = [$"Nazwa jest wymagana (najwyżej {Faktura.MaksymalnaDlugoscPozycji} znaków)."];
            }

            if (p.Ilosc <= 0m || p.Ilosc > Faktura.MaksymalnaKwota || decimal.Round(p.Ilosc, Faktura.MiejscaIlosci) != p.Ilosc)
            {
                bledy[$"{pole}.ilosc"] = [$"Ilość musi być dodatnia (najwyżej {Faktura.MiejscaIlosci} miejsca po przecinku)."];
            }

            if (!Poprawna(p.CenaJednostkowa))
            {
                bledy[$"{pole}.cenaJednostkowa"] = [$"Cena nie może być ujemna (najwyżej {Faktura.MiejscaCeny} miejsca po przecinku)."];
            }

            if (!Enum.IsDefined(p.ZrodloCeny))
            {
                bledy[$"{pole}.zrodloCeny"] = ["Źródło ceny: stała albo z katalogu."];
            }
            else if (p.ZrodloCeny == ZrodloCeny.Katalog && p.PozycjaKataloguId is null)
            {
                bledy[$"{pole}.zrodloCeny"] = ["Cena z katalogu wymaga pozycji wybranej z katalogu."];
            }
            else if (p.ZrodloCeny == ZrodloCeny.Katalog && p.ZmianyCeny.Count > 0)
            {
                bledy[$"{pole}.zmianyCeny"] = ["Zmiany ceny ustala się tylko dla ceny stałej — cenę z katalogu zmienia się w katalogu."];
            }

            if (p.ZmianyCeny.Count > PozycjaCykliczna.MaksZmianCeny || p.ZmianyCeny.DistinctBy(z => z.Od).Count() != p.ZmianyCeny.Count || !p.ZmianyCeny.All(z => Poprawna(z.Cena)))
            {
                bledy[$"{pole}.zmianyCeny"] = [$"Najwyżej {PozycjaCykliczna.MaksZmianCeny} zmian ceny, każda od innego dnia i z poprawną kwotą."];
            }
        }
    }

    private static bool Poprawna(decimal cena) => cena is >= 0m and <= Faktura.MaksymalnaKwota && decimal.Round(cena, Faktura.MiejscaCeny) == cena;
}
