namespace MojeKpir.Domain.Dokumenty;

/// <summary>
/// Korekta otrzymana od dostawcy (05c-2, ADR-080): numer i data dokumentu korygowanego oraz przyczyna
/// (odwołanie do dokumentu z programu: <see cref="DokumentZakupu.KorygowanyId"/>). Pozycje takiego dokumentu to
/// różnice ze znakiem. Przyczyna następcza zmienia koszty okresu otrzymania korekty (art. 22 ust. 7c ustawy o PIT), błąd istniejący od początku — okresu
/// dokumentu pierwotnego.
/// </summary>
public sealed record KorektaZakupu(string KorygowanyNumer, DateOnly KorygowanaData, PrzyczynaKorekty? Przyczyna);

/// <summary>
/// Dane dowodu wewnętrznego (§ 8 rozporządzenia KPiR): podstawa z zamkniętej listy (reguła <c>kpir.podstawy_dowodu_wewnetrznego</c>) i dane wymagane dla niej.
/// Dokument z tymi danymi jest dowodem własnym — numer nadaje firma przy zatwierdzeniu, a dostawca nie jest wymagany.
/// </summary>
public sealed record DowodWewnetrzny(string Podstawa, IReadOnlyDictionary<string, string> Dane)
{
    public const int MaksymalnaDlugoscPodstawy = 64;
    public const int MaksymalnaDlugoscDanej = 200;
}
