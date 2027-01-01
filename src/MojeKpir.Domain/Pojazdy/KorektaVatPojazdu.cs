using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Pojazdy;

public readonly record struct KorektaVatPojazduId(Guid Value) : IStronglyTypedId;

/// <summary>Okres korekty podatku odliczonego przy nabyciu samochodu (art. 90b ust. 1 i 6 ustawy o VAT) — z danych reguły <c>pojazdy.korekta_vat</c>.</summary>
public sealed record ZasadyKorektyVatPojazdu(int Miesiace, decimal ProgWartosci, int MiesiacePonizejProgu)
{
    public int Okres(decimal wartosc) => wartosc <= ProgWartosci ? MiesiacePonizejProgu : Miesiace;
}

/// <summary>Nabycie samochodu: <paramref name="Vat"/> — cały podatek z faktury, niezależnie od odliczonej części.</summary>
public sealed record NabycieVatPojazdu(DateOnly Data, decimal Vat, decimal Wartosc, DateOnly? Sprzedaz);

/// <summary>Korekta wynikająca ze zmiany w danym miesiącu; <paramref name="Kwota"/> dodatnia zwiększa podatek do odliczenia.</summary>
public sealed record WyliczonaKorektaVat(DateOnly Miesiac, decimal ProcentPrzed, decimal ProcentPo, int Pozostalo, int Okres, decimal Kwota, bool Sprzedaz);

/// <summary>Korekta ujęta w ewidencji VAT (wskazuje ją zapis VAT). Niezmienna: poprawka osi używania daje kolejną korektę na różnicę.</summary>
public sealed class KorektaVatPojazdu : AggregateRoot<KorektaVatPojazduId>, ITenantOwned
{
    private KorektaVatPojazdu()
        : base(new KorektaVatPojazduId(Guid.AllBitsSet))
    {
    }

    private KorektaVatPojazdu(KorektaVatPojazduId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public PojazdId PojazdId { get; private set; }

    /// <summary>Pierwszy dzień miesiąca zmiany.</summary>
    public DateOnly Miesiac { get; private set; }

    public decimal Kwota { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static KorektaVatPojazdu Utworz(KorektaVatPojazduId id, TenantId tenantId, PojazdId pojazd, DateOnly miesiac, decimal kwota, DateTimeOffset teraz) =>
        new(id) { TenantId = tenantId, PojazdId = pojazd, Miesiac = miesiac, Kwota = kwota, UtworzonoO = teraz };
}

public static class KorektyVatPojazdu
{
    /// <summary>
    /// Korekty od nabycia do dziś (art. 90b ustawy o VAT). Miesiąc nabycia jest pierwszym miesiącem okresu, a miesiąc zmiany należy już do nowego sposobu używania, więc korekta
    /// obejmuje go w całości. Sprzedaż w okresie korekty oznacza używanie wyłącznie w działalności do jego końca. Informacja VAT-26 złożona po terminie działa jak zmiana
    /// w miesiącu złożenia (art. 90b ust. 3).
    /// </summary>
    public static IReadOnlyList<WyliczonaKorektaVat> Wylicz(Pojazd pojazd, NabycieVatPojazdu nabycie, DateOnly dzis, RegulyPojazdow reguly, ZasadyKorektyVatPojazdu zasady)
    {
        ArgumentNullException.ThrowIfNull(pojazd);
        ArgumentNullException.ThrowIfNull(nabycie);
        ArgumentNullException.ThrowIfNull(reguly);
        ArgumentNullException.ThrowIfNull(zasady);
        var okres = zasady.Okres(nabycie.Wartosc);
        var start = nabycie.Data > pojazd.DataOd ? nabycie.Data : pojazd.DataOd;
        var procent = RozliczaniePojazdu.ProcentVat(pojazd, start, dzis, reguly);
        var zmiany = pojazd.Okresy.Select(o => o.Od)
            .Concat(pojazd.Okresy.Where(o => o.Vat26 is not null).Select(o => new DateOnly(o.Vat26!.Value.Year, o.Vat26.Value.Month, 1)))
            .Where(d => d > start && d <= dzis && (nabycie.Sprzedaz is not { } s || d <= s)).Distinct().Order()
            .Select(d => (Dzien: d, Procent: RozliczaniePojazdu.ProcentVat(pojazd, d, dzis, reguly), Sprzedaz: false));
        if (nabycie.Sprzedaz is { } sprzedaz && sprzedaz >= start && sprzedaz <= dzis)
        {
            zmiany = zmiany.Append((sprzedaz, 100m, true));
        }

        var wynik = new List<WyliczonaKorektaVat>();
        foreach (var (dzien, nowy, przezSprzedaz) in zmiany.ToList())
        {
            var minelo = ((dzien.Year - nabycie.Data.Year) * 12) + dzien.Month - nabycie.Data.Month;
            if (minelo >= okres)
            {
                break;
            }

            if (nowy == procent)
            {
                continue;
            }

            var kwota = decimal.Round(nabycie.Vat * (nowy - procent) / 100m * (okres - minelo) / okres, 2, MidpointRounding.AwayFromZero);
            wynik.Add(new WyliczonaKorektaVat(new DateOnly(dzien.Year, dzien.Month, 1), procent, nowy, okres - minelo, okres, kwota, przezSprzedaz));
            procent = nowy;
        }

        return wynik;
    }
}
