namespace MojeKpir.Domain.SharedKernel.Money;

/// <summary>Jedyne miejsce polityki zaokrągleń: od zera (AwayFromZero), precyzja per waluta; kursy 6 miejsc (ADR-007).</summary>
public static class Zaokraglanie
{
    public const MidpointRounding Tryb = MidpointRounding.AwayFromZero;

    public const int MiejscaKursu = 6;

    public static decimal Kwota(decimal wartosc, int miejsca) => Math.Round(wartosc, miejsca, Tryb);

    public static decimal Kurs(decimal wartosc) => Math.Round(wartosc, MiejscaKursu, Tryb);
}
