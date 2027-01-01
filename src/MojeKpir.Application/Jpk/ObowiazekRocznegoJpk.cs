using MojeKpir.Domain.Firmy;

namespace MojeKpir.Application.Jpk;

/// <summary>Od którego roku firma przesyła roczną księgę albo ewidencję: składający JPK_V7M zaczynają rok wcześniej niż pozostali (art. 66 ust. 1 ustawy z 29.10.2021).</summary>
internal static class ObowiazekRocznegoJpk
{
    public static bool Obejmuje(Firma? firma, int rok, int pierwszyRokVatMiesieczny, int pierwszyRokPozostali)
    {
        var koniec = new DateOnly(rok, 12, 31);
        var miesieczny = firma?.NaDzien(RodzajUstawienia.StatusVat, koniec)?.Wartosc == "CzynnyPodatnik" && firma.NaDzien(RodzajUstawienia.OkresVat, koniec)?.Wartosc != "Kwartalny";
        return rok >= (miesieczny ? pierwszyRokVatMiesieczny : pierwszyRokPozostali);
    }
}
