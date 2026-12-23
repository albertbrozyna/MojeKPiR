using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Domain.Dokumenty;

/// <summary>
/// Zakup, od którego podatek należny rozlicza nabywca (reguła <c>vat.zakupy_zagraniczne</c>, ADR-086): WNT, import usług albo dostawa w kraju przez podatnika
/// zagranicznego. <paramref name="PoleNetto"/> i <paramref name="PolePodatek"/> — pola podatku należnego w JPK_V7 (ten sam numer w ewidencji i deklaracji).
/// </summary>
public sealed record RodzajZakupuZagranicznego(
    string Kod, bool WymagaNumeruVatUe, IReadOnlyList<string> WykluczonePrefiksy, int? DzienObowiazku, int PoleNetto, int PolePodatek, string Jednostka)
{
    /// <summary>Numer dostawcy ważny co do formatu i wydany w innym państwie UE (istnienie numeru potwierdza dopiero VIES).</summary>
    public bool NumerWlasciwy(string? numer) =>
        NumerVatUe.Create(numer) is { IsSuccess: true, Value: var n } && !WykluczonePrefiksy.Contains(n.Prefiks, StringComparer.Ordinal);

    public DateOnly Obowiazek(DateOnly dostawa, DateOnly wystawienie) => ObowiazekGraniczny.Dzien(DzienObowiazku, dostawa, wystawienie);
}

/// <summary>Samoobliczenie podatku na dokumencie zakupu: rodzaj, dzień powstania obowiązku i kurs do podstawy opodatkowania (art. 31a ustawy o VAT).</summary>
public sealed record SamoobliczenieVat(string Rodzaj, DateOnly DzienObowiazku, KursFaktury? Kurs);
