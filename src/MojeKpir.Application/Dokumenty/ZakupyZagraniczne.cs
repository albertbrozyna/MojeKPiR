using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Dokumenty;

public static class ZakupZagranicznyRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RodzajZakupuZagranicznego>> Rodzaje = new("vat.zakupy_zagraniczne");
}

internal sealed class ZakupZagranicznyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(ZakupZagranicznyRuleKeys.Rodzaje.Name, typeof(IReadOnlyList<RodzajZakupuZagranicznego>),
            "Zakupy z podatkiem rozliczanym przez nabywcę: WNT, import usług, dostawa przez podatnika zagranicznego — obowiązek i pola JPK", "lista"),
    ];
}

/// <summary>Zakup zagraniczny (ADR-086): rodzaj z reguł, dzień obowiązku podatkowego i kurs podstawy opodatkowania.</summary>
public sealed class ZakupyZagraniczne(KursFakturyService kursy)
{
    internal static IReadOnlyList<RodzajZakupuZagranicznego> Rodzaje(IRuleSet zestaw) =>
        zestaw.Get(ZakupZagranicznyRuleKeys.Rodzaje) is { IsSuccess: true } r ? r.Value : [];

    internal static RodzajZakupuZagranicznego? Znajdz(IRuleSet zestaw, string? kod, ITypDokumentuZakupu typ, Dictionary<string, string[]> bledy)
    {
        if (string.IsNullOrWhiteSpace(kod))
        {
            return null;
        }

        var rodzaje = Rodzaje(zestaw);
        var rodzaj = rodzaje.FirstOrDefault(r => string.Equals(r.Kod, kod.Trim(), StringComparison.OrdinalIgnoreCase));
        if (rodzaj is null)
        {
            bledy["rodzajZagraniczny"] = [$"Dozwolone: {string.Join(", ", rodzaje.Select(r => r.Kod))}."];
        }
        else if (!typ.CzyZagraniczny)
        {
            bledy["rodzajZagraniczny"] = ["Zakup zagraniczny wprowadź jako fakturę zakupu albo jej korektę."];
        }

        return rodzaj;
    }

    /// <summary>
    /// Kurs podstawy: dzień poprzedzający wystawienie faktury albo powstanie obowiązku — wcześniejszy z nich (art. 31a ust. 1 i 2 ustawy o VAT). Kurs podany
    /// ręcznie dotyczy też podatku, a korekta dokumentu z programu dziedziczy kurs pierwotny.
    /// </summary>
    internal async Task<SamoobliczenieVat> SamoobliczenieAsync(
        RodzajZakupuZagranicznego rodzaj, DokumentZakupuDane d, KorektaZakupu? korekta, string waluta, KursFaktury? kursKosztu, DokumentZakupu? pierwotny, CancellationToken ct)
    {
        // Korekta zmienia podstawę transakcji pierwotnej, więc dzień obowiązku i kurs pochodzą z dokumentu korygowanego.
        var wystawienie = korekta?.KorygowanaData ?? d.DataWystawienia;
        var obowiazek = pierwotny?.DzienObowiazkuVat ?? rodzaj.Obowiazek(korekta is null ? d.DataSprzedazy ?? wystawienie : wystawienie, wystawienie);
        if (waluta == Faktura.WalutaKrajowa)
        {
            return new(rodzaj.Kod, obowiazek, null);
        }

        if (kursKosztu is { CzyReczny: true } || pierwotny?.KursVat is not null)
        {
            return new(rodzaj.Kod, obowiazek, kursKosztu is { CzyReczny: true } ? kursKosztu : pierwotny?.KursVat);
        }

        var kurs = await kursy.UstalAsync(waluta, wystawienie, obowiazek, ct).ConfigureAwait(false);
        return new(rodzaj.Kod, obowiazek, kurs.IsSuccess ? kurs.Value : null);
    }
}
