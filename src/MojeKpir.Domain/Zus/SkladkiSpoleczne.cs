namespace MojeKpir.Domain.Zus;

/// <summary>Dni miesiąca objęte ubezpieczeniami społecznymi i wariant, od którego liczy się podstawę.</summary>
public sealed record PrzebiegMiesiacaZus(IWariantSkladekSpolecznych Wariant, int DniUbezpieczenia, int DniMiesiaca);

public sealed record DaneSkladekSpolecznych(
    PrzebiegMiesiacaZus Przebieg, NajnizszaPodstawaZus Najnizsza, decimal? ZadeklarowanaPodstawa, bool DobrowolneChorobowe, decimal? StopaWypadkowa, bool BezFunduszy,
    decimal PodstawyOdPoczatkuRoku);

/// <summary>Składki społeczne i fundusze za miesiąc; <see cref="Podstawa"/> — podstawa emerytalnej i rentowych przed rocznym ograniczeniem.</summary>
public sealed record SkladkiSpoleczne(
    decimal Podstawa, decimal Emerytalna, decimal Rentowa, decimal Chorobowa, decimal Wypadkowa, decimal FunduszPracy, decimal FunduszSolidarnosciowy)
{
    public static readonly SkladkiSpoleczne Brak = new(0m, 0m, 0m, 0m, 0m, 0m, 0m);

    public decimal Razem => Emerytalna + Rentowa + Chorobowa + Wypadkowa;

    public decimal Fundusze => FunduszPracy + FunduszSolidarnosciowy;

    public static SkladkiSpoleczne Oblicz(DaneSkladekSpolecznych dane, ZasadySkladekZus zasady, KwotyRoczneZus kwoty, FunduszeZus fundusze)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        ArgumentNullException.ThrowIfNull(kwoty);
        ArgumentNullException.ThrowIfNull(fundusze);
        var p = dane.Przebieg;
        if (p.DniUbezpieczenia == 0 || p.Wariant.ZwolnionyZOplacania)
        {
            return Brak;
        }

        // Najniższą podstawę zmniejsza się proporcjonalnie, gdy ubezpieczenia trwały część miesiąca (art. 18 ust. 9).
        var najnizsza = p.DniUbezpieczenia == p.DniMiesiaca ? dane.Najnizsza.Podstawa : KwotaZus.Grosze(dane.Najnizsza.Podstawa / p.DniMiesiaca * p.DniUbezpieczenia);
        var podstawa = Math.Max(najnizsza, dane.ZadeklarowanaPodstawa ?? 0m);

        // Ograniczenie roczne dotyczy tylko emerytalnej i rentowych (art. 19 ust. 1, art. 20 ust. 2); dobrowolne chorobowe ma własny limit miesięczny (art. 20 ust. 3).
        var doLimitu = Math.Clamp((zasady.KrotnoscLimituRocznego * kwoty.PrognozowanePrzecietne) - dane.PodstawyOdPoczatkuRoku, 0m, podstawa);
        var chorobowa = dane.DobrowolneChorobowe ? Math.Min(podstawa, KwotaZus.Procent(kwoty.PrognozowanePrzecietne, zasady.LimitChorobowegoProc)) : 0m;

        // Fundusze: gdy podstawa w przeliczeniu na pełny miesiąc osiąga minimalne wynagrodzenie (art. 259 ust. 1 ustawy o rynku pracy i służbach zatrudnienia).
        var wMiesiacu = Math.Max(podstawa / p.DniUbezpieczenia * p.DniMiesiaca, Math.Max(dane.Najnizsza.Podstawa, dane.ZadeklarowanaPodstawa ?? 0m));
        var zFunduszami = !dane.BezFunduszy && KwotaZus.Grosze(wMiesiacu) >= kwoty.MinimalneWynagrodzenie;
        return new(
            podstawa, KwotaZus.Procent(doLimitu, zasady.StopaEmerytalna), KwotaZus.Procent(doLimitu, zasady.StopaRentowa), KwotaZus.Procent(chorobowa, zasady.StopaChorobowa),
            KwotaZus.Procent(podstawa, dane.StopaWypadkowa ?? zasady.StopaWypadkowaMalychPlatnikow), zFunduszami ? KwotaZus.Procent(podstawa, fundusze.StopaFunduszPracy) : 0m,
            zFunduszami ? KwotaZus.Procent(podstawa, fundusze.StopaFunduszSolidarnosciowy) : 0m);
    }
}
