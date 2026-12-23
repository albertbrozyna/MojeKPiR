using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Dowód wewnętrzny (§ 8 rozporządzenia KPiR) — własny dowód firmy, numerowany z serii typu <c>DW</c>, bez podatku VAT.</summary>
internal sealed class DowodWewnetrznyTypDokumentu : TypZakupu
{
    public const string KodTypu = "DW";

    public override string Kod => KodTypu;

    public override bool CzyZVat => false;

    public override bool CzyDowodWewnetrzny => true;
}

/// <summary>Nota księgowa otrzymana od kontrahenta (§ 7 pkt 1 rozporządzenia KPiR) — bez podatku VAT.</summary>
internal sealed class NotaKsiegowaTypDokumentu : TypZakupu
{
    public override string Kod => "NOTA";

    public override bool CzyZVat => false;
}

/// <summary>Dowód opłaty bankowej lub pocztowej, np. wyciąg (§ 7 pkt 2 rozporządzenia KPiR) — bez podatku VAT.</summary>
internal sealed class DowodOplatyTypDokumentu : TypZakupu
{
    public override string Kod => "WB";

    public override bool CzyZVat => false;
}

public sealed record DowodWewnetrznyDane(string? Podstawa, IReadOnlyDictionary<string, string?>? Dane = null);

public sealed record DowodWewnetrznyDto(string Podstawa, IReadOnlyDictionary<string, string> Dane);

/// <summary>
/// Wymagania dowodu wewnętrznego ponad słownik podstaw (<c>kpir.podstawy_dowodu_wewnetrznego</c>): dane wspólne, dane dodatkowe wg podstawy oraz podstawy
/// zakupu, przy których trzeba podać ilość i cenę jednostkową (§ 8 ust. 1).
/// </summary>
public sealed record WymaganiaDowoduWewnetrznego(
    IReadOnlyList<string> DaneWspolne, IReadOnlyDictionary<string, IReadOnlyList<string>> DaneDodatkowe, IReadOnlyList<string> PodstawyZIloscia)
{
    public IReadOnlyList<string> Wymagane(PodstawaDowoduWewnetrznego podstawa)
    {
        ArgumentNullException.ThrowIfNull(podstawa);
        return [.. (podstawa.WymaganePola ?? []).Concat(DaneDodatkowe.GetValueOrDefault(podstawa.Kod) ?? []).Concat(DaneWspolne).Distinct(StringComparer.Ordinal)];
    }
}

public static class DowodWewnetrznyRuleKeys
{
    public static readonly RuleKey<WymaganiaDowoduWewnetrznego> Wymagania = new("zakup.dowod_wewnetrzny");
}

internal sealed class DowodWewnetrznyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(DowodWewnetrznyRuleKeys.Wymagania.Name, typeof(WymaganiaDowoduWewnetrznego), "Dane wymagane na dowodzie wewnętrznym (§ 8 rozporządzenia KPiR)", "zasady")];
}

/// <summary>Buduje dane dowodu wewnętrznego: podstawa z zamkniętej listy, tylko znane dane, komplet wymaganych.</summary>
public sealed class DowodyWewnetrzne(IRuleSetResolver reguly)
{
    /// <summary>Podstawy i wymagania na dzień; puste, gdy brak danych reguł.</summary>
    public async Task<(IReadOnlyList<PodstawaDowoduWewnetrznego> Podstawy, WymaganiaDowoduWewnetrznego Wymagania)> SlownikAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var podstawy = zestaw.Get(KpirRuleKeys.PodstawyDowoduWewnetrznego);
        var wymagania = zestaw.Get(DowodWewnetrznyRuleKeys.Wymagania);
        return podstawy.IsSuccess && wymagania.IsSuccess
            ? (podstawy.Value, wymagania.Value)
            : ([], new WymaganiaDowoduWewnetrznego([], new Dictionary<string, IReadOnlyList<string>>(), []));
    }

    internal async Task<DowodWewnetrzny?> ZbudujAsync(DokumentZakupuDane d, ITypDokumentuZakupu typ, Dictionary<string, string[]> bledy, CancellationToken ct)
    {
        if (!typ.CzyDowodWewnetrzny)
        {
            if (d.DowodWewnetrzny is not null)
            {
                bledy["dowodWewnetrzny"] = ["Ten rodzaj dokumentu nie jest dowodem wewnętrznym."];
            }

            return null;
        }

        var (podstawy, wymagania) = await SlownikAsync(d.DataWystawienia, ct).ConfigureAwait(false);
        if (podstawy.FirstOrDefault(p => p.Kod == d.DowodWewnetrzny?.Podstawa?.Trim()) is not { } podstawa)
        {
            bledy["dowodWewnetrzny.podstawa"] = ["Wybierz podstawę z listy — dowód wewnętrzny można sporządzić tylko w przypadkach z § 8 ust. 2 rozporządzenia."];
            return null;
        }

        var wymagane = wymagania.Wymagane(podstawa);
        var dane = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var klucz in wymagane)
        {
            var wartosc = d.DowodWewnetrzny!.Dane?.GetValueOrDefault(klucz)?.Trim();
            if (string.IsNullOrEmpty(wartosc))
            {
                bledy[$"dowodWewnetrzny.dane.{klucz}"] = ["Dana wymagana dla tej podstawy dowodu."];
            }
            else if (wartosc.Length > DowodWewnetrzny.MaksymalnaDlugoscDanej)
            {
                bledy[$"dowodWewnetrzny.dane.{klucz}"] = [$"Najwyżej {DowodWewnetrzny.MaksymalnaDlugoscDanej} znaków."];
            }
            else
            {
                dane[klucz] = wartosc;
            }
        }

        // Pola ukryte po zmianie podstawy mogą przyjść wypełnione — nieznane klucze odrzucamy, znane z innej podstawy pomijamy.
        var znane = podstawy.SelectMany(wymagania.Wymagane).ToHashSet(StringComparer.Ordinal);
        if (d.DowodWewnetrzny!.Dane?.Keys.FirstOrDefault(k => !znane.Contains(k)) is { } nieznany)
        {
            bledy["dowodWewnetrzny.dane"] = [$"Nieznana dana dowodu: {(nieznany.Length > 40 ? nieznany[..40] : nieznany)}."];
        }

        if (wymagania.PodstawyZIloscia.Contains(podstawa.Kod))
        {
            for (var i = 0; i < (d.Pozycje?.Count ?? 0); i++)
            {
                if (d.Pozycje![i].Ilosc is null)
                {
                    bledy[$"pozycje[{i}].ilosc"] = ["Przy zakupie podaj ilość (§ 8 ust. 1 rozporządzenia)."];
                }

                if (d.Pozycje[i].CenaJednostkowa is null)
                {
                    bledy[$"pozycje[{i}].cenaJednostkowa"] = ["Przy zakupie podaj cenę jednostkową (§ 8 ust. 1 rozporządzenia)."];
                }
            }
        }

        return new DowodWewnetrzny(podstawa.Kod, dane);
    }
}
