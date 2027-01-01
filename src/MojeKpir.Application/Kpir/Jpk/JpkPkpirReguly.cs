using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>
/// Reguła generowania JPK_PKPIR (<c>kpir.jpk_pkpir</c>, ADR-067): identyfikacja schematu, spisy z natury ujmowane w węźle PKPIRSpis oraz uzupełnienia pól
/// obowiązkowych w schemacie, które objaśnienia wzoru księgi każą zostawić puste (K_3A, K_5A, K_5B — BACKLOG P-04). Mapowanie kolumn wzoru na elementy K_n
/// jest w <c>kpir.wzor</c> (<see cref="PoleKpir.PolaJpk"/>), nie tutaj.
/// </summary>
public sealed record RegulaJpkPkpir(
    string KodFormularza,
    string KodSystemowy,
    string WersjaSchemy,
    int Wariant,
    IReadOnlyList<string> PrzyczynySpisowWCiaguRoku,
    IReadOnlyDictionary<string, string> UzupelnienieBrakow)
{
    public const int MaksymalnaDlugoscUzupelnienia = 256;

    /// <summary>Spójność z wzorem i słownikiem przyczyn spisu: struktura JPK wzoru = schemat reguły; uzupełnienia dotyczą mapowanych pól tekstowych.</summary>
    public Result Waliduj(WzorKpir wzor, IReadOnlyList<PrzyczynaSpisuZNatury> przyczyny)
    {
        ArgumentNullException.ThrowIfNull(wzor);
        ArgumentNullException.ThrowIfNull(przyczyny);
        var niepoprawna = Error.Validation("kpir.jpk_regula_niepoprawna", "Reguła generowania JPK_PKPIR w danych jest niepoprawna.");
        if (string.IsNullOrWhiteSpace(KodFormularza) || string.IsNullOrWhiteSpace(KodSystemowy) || string.IsNullOrWhiteSpace(WersjaSchemy) || Wariant < 1
            || wzor.StrukturaJpk != KodSystemowy || PrzyczynySpisowWCiaguRoku is null || UzupelnienieBrakow is null)
        {
            return niepoprawna;
        }

        if (PrzyczynySpisowWCiaguRoku.Any(p => przyczyny.All(x => x.Kod != p)))
        {
            return niepoprawna;
        }

        var tekstowe = wzor.Pola.Where(p => p.Rodzaj == RodzajPolaKpir.Tekst).SelectMany(p => p.PolaJpk ?? []).ToHashSet(StringComparer.Ordinal);
        return UzupelnienieBrakow.Any(u => !tekstowe.Contains(u.Key) || string.IsNullOrWhiteSpace(u.Value) || u.Value.Length > MaksymalnaDlugoscUzupelnienia || u.Value.Any(char.IsControl))
            ? niepoprawna
            : Result.Success();
    }
}

/// <summary>Pierwszy rok, za który firma przesyła księgę: składający JPK_V7M i pozostali.</summary>
public sealed record PierwszyRokJpkPkpir(int PierwszyRokVatMiesieczny, int PierwszyRokPozostali);

/// <summary>Klucze reguł JPK_PKPIR (etap 07c) — wartości wyłącznie w danych <c>Reguly/Dane/kpir/jpk*.json</c>.</summary>
public static class KpirJpkRuleKeys
{
    public static readonly RuleKey<RegulaJpkPkpir> Pkpir = new("kpir.jpk_pkpir");

    public static readonly RuleKey<PierwszyRokJpkPkpir> Obowiazek = new("kpir.jpk_pkpir_obowiazek");
}

internal sealed class KpirJpkRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirJpkRuleKeys.Pkpir.Name, typeof(RegulaJpkPkpir), "Generowanie JPK_PKPIR: schemat, spisy w ciągu roku i uzupełnienia pól obowiązkowych", "wzór"),
        new(KpirJpkRuleKeys.Obowiazek.Name, typeof(PierwszyRokJpkPkpir), "JPK_PKPIR: pierwszy rok obowiązku wg sposobu rozliczania VAT", "rok"),
    ];
}
