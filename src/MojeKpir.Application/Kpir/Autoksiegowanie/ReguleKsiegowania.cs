using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Sposób ustalenia daty zdarzenia (przychodu) z dat dokumentu — wartość z danych reguły.</summary>
public enum DataPrzychoduKpir
{
    /// <summary>Dzień wydania rzeczy/wykonania usługi, nie później niż dzień wystawienia faktury (art. 14 ust. 1c ustawy o PIT).</summary>
    NajwczesniejszaZDatSprzedazyIWystawienia = 1,

    /// <summary>Data wystawienia dokumentu.</summary>
    DataWystawienia = 2,
}

/// <summary>Które kwoty dokumentu trafiają do kolumny.</summary>
public enum KwotaZrodlowaKpir
{
    Netto = 1,
    Brutto = 2,
}

/// <summary>
/// Wpis danych reguły księgowania (<c>kpir.reguly_ksiegowania</c>, ADR-074): którym kodem pola wzoru księgować (kod = <see cref="IPostingRule.Kod"/>).
/// Kody pól wskazują pola wzoru <c>kpir.wzor</c> obowiązującego w dniu zdarzenia — numery kolumn (7 vs 9 w 2025/2026) wynikają ze wzoru, nie z kodu.
/// </summary>
public sealed record RegulaKsiegowaniaKpir(
    string Kod,
    string PoleKwoty,
    KwotaZrodlowaKpir KwotaZrodlowa,
    DataPrzychoduKpir DataZdarzenia,
    string PoleNumeruDowodu,
    string? PoleNumeruKsef,
    string? PoleNazwyKontrahenta,
    string? PoleAdresuKontrahenta,
    string? PolePodatkowegoIdentyfikatora,
    string OpisKlucz);

/// <summary>Klucze reguł auto-księgowania (etap 07a-2) — wartości wyłącznie w danych <c>Reguly/Dane/kpir/autoksiegowanie.json</c>.</summary>
public static class KpirAutoksiegowanieRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowania = new("kpir.reguly_ksiegowania");
}

internal sealed class KpirAutoksiegowanieRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirAutoksiegowanieRuleKeys.RegulyKsiegowania.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły auto-księgowania dokumentów do KPiR: pola wzoru, data zdarzenia, kwota źródłowa", "reguły"),
    ];
}
