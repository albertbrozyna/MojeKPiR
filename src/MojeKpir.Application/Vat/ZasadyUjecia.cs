using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>Dokument oceniany przez zasady ujęcia: dane zapisu, daty i — dla korekty — charakter przyczyny oraz data faktury pierwotnej (dla korekty zakupu
/// także okres, w którym odliczono podatek z dokumentu pierwotnego).</summary>
public sealed record DokumentVat(
    DaneZapisuVat Dane, DateOnly DataObowiazku, DateOnly DataWplywu, CharakterPrzyczynyKorekty? Korekta = null, DateOnly? DataObowiazkuPierwotna = null,
    UjecieVat? UjeciePierwotnego = null)
{
    /// <summary>Rodzaje transakcji dokumentu, którego cała wartość to sprzedaż zagraniczna; w pozostałych przypadkach puste.</summary>
    public IReadOnlyList<TransakcjaZagraniczna> Zagraniczne { get; init; } = [];

    /// <summary>Czy podatek od dokumentu rozlicza nabywca (WNT, import usług) — dotyczy obu zapisów: podatku należnego i naliczonego.</summary>
    public bool SamoobliczenieNabywcy { get; init; }

    /// <summary>Zakup od dostawcy rozliczającego VAT metodą kasową.</summary>
    public bool SprzedawcaKasowy { get; init; }

    /// <summary>Domyślne kody GTU pozycji sprzedaży — z katalogu towarów i usług.</summary>
    public IReadOnlyList<string> KodyTowarow { get; init; } = [];
}

/// <summary>Wynik zasady: dzień VAT i ewentualnie zdarzenie, bez którego zapisu nie można jeszcze ująć w okresie.</summary>
public sealed record UjecieVat(DateOnly Data, string? PowodOczekiwania = null);

/// <summary>
/// Zasada ustalenia okresu ujęcia w VAT (ADR-032). Nowa zasada = nowa klasa zarejestrowana jako <see cref="IZasadaUjeciaVat"/>, także w pluginie;
/// stosowana jest pierwsza pasująca o najniższym <see cref="Priorytet"/>.
/// </summary>
public interface IZasadaUjeciaVat
{
    string Kod { get; }

    int Priorytet { get; }

    bool Obsluguje(DokumentVat dokument, bool metodaKasowa);

    UjecieVat Ustal(DokumentVat dokument);
}

public static class PowodyOczekiwaniaVat
{
    public const string PotwierdzenieKorekty = "potwierdzenie_korekty";
    public const string Zaplata = "zaplata";

    public const string DowodyWdt = "dowody_wdt";
    public const string DowodyWywozu = "dowody_wywozu";

    public static readonly IReadOnlyList<string> Wszystkie = [PotwierdzenieKorekty, Zaplata, DowodyWdt, DowodyWywozu];
}

/// <summary>
/// Korekta zmniejszająca: okres wystawienia dla korekty ustrukturyzowanej, w pozostałych przypadkach okres potwierdzenia odbioru przez nabywcę
/// (art. 29a ust. 13–14). Do czasu integracji z KSeF datę podaje użytkownik.
/// </summary>
internal sealed class KorektaZmniejszajacaVat : IZasadaUjeciaVat
{
    public string Kod => "korekta_zmniejszajaca";

    public int Priorytet => 10;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument is { Korekta: not null, Dane.Rejestr: RejestrVat.Sprzedaz } && Kierunek(dokument) < 0;

    public UjecieVat Ustal(DokumentVat dokument) =>
        new(dokument.Dane.DataWystawienia, dokument.Dane.NumerKsef is null ? PowodyOczekiwaniaVat.PotwierdzenieKorekty : null);

    /// <summary>Znak zmiany podatku, a przy podatku bez zmian — podstawy.</summary>
    internal static int Kierunek(DokumentVat dokument)
    {
        var vat = dokument.Dane.Stawki.Sum(s => s.Vat);
        return Math.Sign(vat != 0m ? vat : dokument.Dane.Stawki.Sum(s => s.Netto));
    }
}

/// <summary>
/// Korekta zwiększająca (albo bez wpływu na kwoty): okres, w którym zaistniała przyczyna (art. 29a ust. 17) — przy błędzie istniejącym od początku okres
/// faktury pierwotnej, przy przyczynie następczej okres wystawienia korekty.
/// </summary>
internal sealed class KorektaZwiekszajacaVat : IZasadaUjeciaVat
{
    public string Kod => "korekta_zwiekszajaca";

    public int Priorytet => 20;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument is { Korekta: not null, Dane.Rejestr: RejestrVat.Sprzedaz };

    public UjecieVat Ustal(DokumentVat dokument) =>
        new(dokument.Korekta == CharakterPrzyczynyKorekty.Pierwotna && dokument.DataObowiazkuPierwotna is { } d ? d : dokument.Dane.DataWystawienia);
}

/// <summary>
/// Korekta zmniejszająca podatek naliczony: okres otrzymania faktury korygującej, a gdy podatek pierwotny odliczono później albo jeszcze nie — okres tego
/// odliczenia (art. 86 ust. 19a). Korekta zwiększająca idzie zasadami ogólnymi (nowe prawo do odliczenia od otrzymania faktury).
/// </summary>
internal sealed class KorektaZmniejszajacaZakupVat : IZasadaUjeciaVat
{
    public const string KodZasady = "korekta_zmniejszajaca_zakup";

    public string Kod => KodZasady;

    public int Priorytet => 10;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) =>
        dokument is { Korekta: not null, Dane.Rejestr: RejestrVat.Zakup } && dokument.Dane.Stawki.Sum(s => s.Odliczenie) < 0m;

    public UjecieVat Ustal(DokumentVat dokument) =>
        dokument.UjeciePierwotnego is { } p && (p.PowodOczekiwania is not null || p.Data > dokument.DataWplywu) ? p with { Data = p.Data > dokument.DataWplywu ? p.Data : dokument.DataWplywu }
            : new(dokument.DataWplywu);
}

/// <summary>Metoda kasowa: obowiązek podatkowy i prawo do odliczenia dopiero z zapłatą (art. 21 ust. 1, art. 86 ust. 10e).</summary>
internal sealed class MetodaKasowaVat : IZasadaUjeciaVat
{
    public string Kod => "metoda_kasowa";

    public int Priorytet => 30;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => metodaKasowa;

    public UjecieVat Ustal(DokumentVat dokument) =>
        new(dokument.Dane.Rejestr == RejestrVat.Zakup ? OgolnaZakupVat.Prawo(dokument) : dokument.DataObowiazku, PowodyOczekiwaniaVat.Zaplata);
}

/// <summary>Zakup od dostawcy na metodzie kasowej: jego obowiązek podatkowy, a więc i prawo do odliczenia, powstaje z zapłatą, także gdy nabywca rozlicza się na zasadach ogólnych (art. 86 ust. 10 i 10b pkt 1, art. 21 ust. 1 pkt 1).</summary>
internal sealed class ZakupOdKasowegoVat : IZasadaUjeciaVat
{
    public string Kod => "zakup_od_kasowego";

    public int Priorytet => 25;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument is { SprzedawcaKasowy: true, SamoobliczenieNabywcy: false, Dane.Rejestr: RejestrVat.Zakup };

    public UjecieVat Ustal(DokumentVat dokument) => new(OgolnaZakupVat.Prawo(dokument), PowodyOczekiwaniaVat.Zaplata);
}

/// <summary>Sprzedaż na zasadach ogólnych: dzień dostawy, wykonania usługi albo otrzymania zaliczki (art. 19a ust. 1 i 8).</summary>
internal sealed class OgolnaSprzedazVat : IZasadaUjeciaVat
{
    public string Kod => "sprzedaz_ogolna";

    public int Priorytet => 100;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument.Dane.Rejestr == RejestrVat.Sprzedaz;

    public UjecieVat Ustal(DokumentVat dokument) => new(dokument.DataObowiazku);
}

/// <summary>Zakup na zasadach ogólnych: okres powstania obowiązku u sprzedawcy, nie wcześniej niż otrzymanie faktury (art. 86 ust. 10 i 10b pkt 1).</summary>
internal sealed class OgolnaZakupVat : IZasadaUjeciaVat
{
    public string Kod => "zakup_ogolny";

    public int Priorytet => 100;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument.Dane.Rejestr == RejestrVat.Zakup;

    public UjecieVat Ustal(DokumentVat dokument) => new(Prawo(dokument));

    internal static DateOnly Prawo(DokumentVat dokument) => dokument.DataWplywu > dokument.DataObowiazku ? dokument.DataWplywu : dokument.DataObowiazku;
}
