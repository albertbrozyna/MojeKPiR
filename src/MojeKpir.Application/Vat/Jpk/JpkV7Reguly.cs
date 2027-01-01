using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

/// <summary>Odmiana struktury: JPK_V7M (rozliczenie miesięczne) albo JPK_V7K (kwartalne) z identyfikacją części deklaracyjnej.</summary>
public sealed record OdmianaJpkV7(string KodSystemowy, string PrzestrzenNazw, string KodDeklaracji, string KodSystemowyDeklaracji, int WariantDeklaracji);

/// <summary>Numery pól stawki: <c>K_n</c> w ewidencji i <c>P_n</c> w deklaracji mają ten sam numer; <paramref name="WTym"/> — pole, w którym podstawę podaje się dodatkowo.</summary>
public sealed record StawkaJpkV7(string Stawka, int Netto, int? Podatek, int? WTym = null);

/// <summary>Struktura JPK_V7 w danych reguł (<c>vat.jpk_v7</c>, ADR-079): identyfikacja schematu, mapowanie stawek i zwrotów na pola oraz słowniki oznaczeń.</summary>
public sealed record RegulaJpkV7(
    string KodFormularza, int Wariant, string WersjaSchemy, OdmianaJpkV7 Miesieczny, OdmianaJpkV7 Kwartalny, IReadOnlyList<StawkaJpkV7> Stawki,
    IReadOnlyDictionary<string, string> TerminyZwrotu, IReadOnlyList<string> Dowody, string DowodDomyslny, IReadOnlyList<string> TypySprzedazy, IReadOnlyList<string> TypyZakupu,
    IReadOnlyList<string> KodyTowarow, IReadOnlyList<string> TypyBezKodowTowarow, IReadOnlyList<string> Procedury, IReadOnlyList<string> KategorieSrodkowTrwalych)
{
    public IEnumerable<string> Kody => KodyTowarow.Concat(Procedury);

    public IReadOnlyList<string> TypyDokumentow(RejestrVat rejestr) => rejestr == RejestrVat.Sprzedaz ? TypySprzedazy : TypyZakupu;

    /// <summary>Zgodność oznaczeń ze słownikami; klucze błędów odpowiadają polom formularza.</summary>
    public Result Sprawdz(OznaczeniaJpkVat oznaczenia, RejestrVat rejestr)
    {
        ArgumentNullException.ThrowIfNull(oznaczenia);
        var bledy = new Dictionary<string, string[]>();
        if (oznaczenia.Dowod is { } dowod && !Dowody.Contains(dowod))
        {
            bledy["dowod"] = [$"Dozwolone: {string.Join(", ", Dowody)}."];
        }

        if (oznaczenia.TypDokumentu is { } typ && !TypyDokumentow(rejestr).Contains(typ))
        {
            bledy["typDokumentu"] = [$"Dozwolone: {string.Join(", ", TypyDokumentow(rejestr))}."];
        }

        foreach (var kod in oznaczenia.Kody)
        {
            if (rejestr != RejestrVat.Sprzedaz || !Kody.Contains(kod))
            {
                bledy[$"kody.{kod}"] = ["Kod spoza słownika oznaczeń sprzedaży."];
            }
            else if (oznaczenia.TypDokumentu is { } t && TypyBezKodowTowarow.Contains(t) && KodyTowarow.Contains(kod))
            {
                bledy[$"kody.{kod}"] = [$"Kodów towarów i usług (GTU) nie stosuje się do dokumentów {t}."];
            }
        }

        return bledy.Count == 0 ? Result.Success() : Error.Validation("vat.oznaczenia_niepoprawne", "Oznaczenia JPK są niepoprawne.", bledy);
    }
}

public static class VatJpkRuleKeys
{
    public static readonly RuleKey<RegulaJpkV7> V7 = new("vat.jpk_v7");

    /// <summary>Oznaczenie zakupu od dostawcy na metodzie kasowej.</summary>
    public static readonly RuleKey<string> ZakupOdKasowego = new("vat.jpk_zakup_od_kasowego");
}

internal sealed class VatJpkRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(VatJpkRuleKeys.V7.Name, typeof(RegulaJpkV7), "JPK_V7M/JPK_V7K: schemat, pola stawek i zwrotów, słowniki oznaczeń", "struktura"),
        new(VatJpkRuleKeys.ZakupOdKasowego.Name, typeof(string), "JPK_V7: oznaczenie faktury od dostawcy na metodzie kasowej", "kod"),
    ];
}
