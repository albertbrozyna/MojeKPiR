using System.Globalization;
using MojeKpir.Domain.SharedKernel.Okresy;

namespace MojeKpir.Domain.Vat;

/// <summary>Pomocniki okresów VAT (miesiąc albo kwartał — art. 99 ust. 1–3 ustawy o VAT).</summary>
public static class OkresyVat
{
    public static DateOnly PoczatekMiesiaca(DateOnly dzien) => new(dzien.Year, dzien.Month, 1);

    /// <summary>O ile okresów tej samej długości <paramref name="pozniejszy"/> następuje po <paramref name="okres"/>.</summary>
    public static int Odstep(OkresPodatkowy okres, OkresPodatkowy pozniejszy) =>
        (((pozniejszy.Rok - okres.Rok) * 12) + pozniejszy.Poczatek.Month - okres.Poczatek.Month) / okres.Miesiace().Count;

    /// <summary>Miesiąc zapisany jako <c>RRRR-MM</c> (pierwszy dzień) albo <c>null</c>.</summary>
    public static DateOnly? ParsujMiesiac(string? kod) =>
        DateOnly.TryParseExact(kod, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 2000 and <= 2200 ? d : null;
}
