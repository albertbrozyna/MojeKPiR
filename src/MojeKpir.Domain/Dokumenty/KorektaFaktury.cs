namespace MojeKpir.Domain.Dokumenty;

/// <summary>
/// Kiedy powstała przyczyna korekty — decyduje o okresie ujęcia: pierwotna (błąd istniejący przy wystawieniu) cofa korektę do okresu dokumentu
/// pierwotnego, następcza (zdarzenie późniejsze) ujmowana jest na bieżąco (art. 29a ust. 13–17 ustawy o VAT, art. 14 ust. 1m ustawy o PIT).
/// Przypisanie do kodu przyczyny jest daną reguły <c>vat.przyczyny_korekt</c>.
/// </summary>
public enum CharakterPrzyczynyKorekty
{
    Pierwotna = 1,
    Nastepcza = 2,
}

/// <summary>Przyczyna korekty (art. 106j ust. 1 i ust. 2a pkt 2) — kod ze słownika reguł i opcjonalny opis.</summary>
public sealed record PrzyczynaKorekty(string Kod, CharakterPrzyczynyKorekty Charakter, string? Opis);

/// <summary>
/// Dane korekty (art. 106j ust. 2): identyfikacja faktury korygowanej i stan przed korektą. Pozycje samej faktury korygującej to stan po korekcie,
/// a jej podsumowanie i sumy to różnica (kwota korekty podstawy i podatku per stawka — ust. 2 pkt 5).
/// </summary>
public sealed record DaneKorektyFaktury(
    string KorygowanyNumer,
    DateOnly KorygowanaDataWystawienia,
    DateOnly? KorygowanaDataSprzedazy,
    string? KorygowanyNumerKsef,
    PrzyczynaKorekty? Przyczyna,
    StronaFaktury? NabywcaPrzed,
    IReadOnlyList<PozycjaFaktury> PozycjePrzed,
    IReadOnlyList<SumaStawki> PodsumowaniePrzed)
{
    /// <summary>Data zdarzenia faktury pierwotnej: dzień sprzedaży, nie później niż dzień wystawienia.</summary>
    public DateOnly DataPierwotna => KorygowanaDataSprzedazy is { } s && s < KorygowanaDataWystawienia ? s : KorygowanaDataWystawienia;
}
