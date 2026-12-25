using MojeKpir.Domain.Kalendarz;

namespace MojeKpir.Domain.Cykliczne;

public enum CzestotliwoscFaktur
{
    Tydzien = 1,
    Miesiac = 2,
    Kwartal = 3,
    Rok = 4,
}

/// <summary>Okres, którego dotyczy faktura, względem dnia terminu.</summary>
public enum OkresFaktury
{
    Biezacy = 1,
    Poprzedni = 2,
    Nastepny = 3,
}

/// <summary>Jeden termin harmonogramu: dzień z reguły powtarzania, dzień wystawienia (po przesunięciu na dzień roboczy) i okres, którego dotyczy faktura.</summary>
public sealed record TerminFaktury(DateOnly Termin, DateOnly DataWystawienia, DateOnly OkresOd, DateOnly OkresDo);

/// <summary>
/// Kiedy powstają faktury. <see cref="DzienMiesiaca"/> (miesiąc, kwartał, rok) większy niż długość miesiąca oznacza jego ostatni dzień, więc 31 to zawsze ostatni dzień miesiąca;
/// <see cref="DzienTygodnia"/> to 1 (poniedziałek) – 7 (niedziela). Bez dnia liczy się dzień z <see cref="Poczatek"/>.
/// </summary>
public sealed record RytmHarmonogramu(
    CzestotliwoscFaktur Czestotliwosc, int Co, DateOnly Poczatek, DateOnly? Koniec = null, int? DzienMiesiaca = null, int? DzienTygodnia = null,
    PrzesuniecieNaDzienRoboczy Przesuniecie = PrzesuniecieNaDzienRoboczy.Brak, OkresFaktury Okres = OkresFaktury.Biezacy)
{
    public const int MaksCo = 60;
    private const int DniTygodnia = 7;

    /// <summary>Najdalszy termin, jaki się wylicza (terminów dalszych i tak nikt nie sprawdzi, a data nie może wyjść poza zakres).</summary>
    private const int MaksLat = 100;

    public Dictionary<string, string[]> Bledy()
    {
        var bledy = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(Czestotliwosc))
        {
            bledy["czestotliwosc"] = ["Częstotliwość: tydzień, miesiąc, kwartał albo rok."];
        }

        if (Co is < 1 or > MaksCo)
        {
            bledy["co"] = [$"Co ile okresów: 1–{MaksCo}."];
        }

        if (Poczatek.Year is < 2000 or > 2100)
        {
            bledy["dataPoczatku"] = ["Data początku jest poza dopuszczalnym zakresem."];
        }

        if (Koniec < Poczatek)
        {
            bledy["dataKonca"] = ["Data końca nie może być wcześniejsza niż data początku."];
        }

        if (DzienMiesiaca is < 1 or > 31)
        {
            bledy["dzienMiesiaca"] = ["Dzień miesiąca: 1–31 (31 to zawsze ostatni dzień miesiąca)."];
        }

        if (DzienTygodnia is < 1 or > DniTygodnia)
        {
            bledy["dzienTygodnia"] = ["Dzień tygodnia: 1 (poniedziałek) – 7 (niedziela)."];
        }

        if (!Enum.IsDefined(Przesuniecie))
        {
            bledy["przesuniecie"] = ["Nieznany sposób przesunięcia na dzień roboczy."];
        }

        if (!Enum.IsDefined(Okres))
        {
            bledy["okres"] = ["Okres faktury: bieżący, poprzedni albo następny."];
        }

        return bledy;
    }

    /// <summary>Terminy od podanego dnia włącznie, rosnąco, aż do <see cref="Koniec"/>.</summary>
    public IEnumerable<TerminFaktury> Terminy(DateOnly od, Func<DateOnly, bool> czyWolny)
    {
        ArgumentNullException.ThrowIfNull(czyWolny);
        var granica = Koniec ?? DateOnly.FromDateTime(new DateTime(Math.Max(Poczatek.Year, od.Year) + MaksLat, 12, 31));
        return Dni(od, granica).Select(d => Termin(d, czyWolny));
    }

    private IEnumerable<DateOnly> Dni(DateOnly od, DateOnly granica)
    {
        if (Czestotliwosc == CzestotliwoscFaktur.Tydzien)
        {
            var przesuniecie = DzienTygodnia is { } t ? (t - Iso(Poczatek) + DniTygodnia) % DniTygodnia : 0;
            return new Powtarzanie(CzestotliwoscPowtarzania.Tygodniowo, Co).Wystapienia(Poczatek.AddDays(przesuniecie), od, granica);
        }

        // Kotwicą jest pierwszy dzień miesiąca, a dzień terminu dobiera się dopiero w każdym miesiącu — dzięki temu 31 stycznia → 28 lutego → 31 marca.
        var kotwica = Pierwszy(Poczatek);
        if (Dzien(kotwica) < Poczatek)
        {
            kotwica = kotwica.AddMonths(1);
        }

        var powtarzanie = Czestotliwosc == CzestotliwoscFaktur.Rok
            ? new Powtarzanie(CzestotliwoscPowtarzania.Rocznie, Co)
            : new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie, Co * MiesiaceJednostki);
        return powtarzanie.Wystapienia(kotwica, Pierwszy(od), granica).Select(Dzien).Where(d => d >= od && d <= granica);
    }

    private int MiesiaceJednostki => Czestotliwosc switch { CzestotliwoscFaktur.Kwartal => 3, CzestotliwoscFaktur.Rok => 12, _ => 1 };

    private TerminFaktury Termin(DateOnly dzien, Func<DateOnly, bool> czyWolny)
    {
        var krok = Okres switch { OkresFaktury.Poprzedni => -Co, OkresFaktury.Nastepny => Co, _ => 0 };
        var baza = Czestotliwosc switch
        {
            CzestotliwoscFaktur.Tydzien => dzien.AddDays(1 - Iso(dzien)),
            CzestotliwoscFaktur.Kwartal => new DateOnly(dzien.Year, (((dzien.Month - 1) / 3) * 3) + 1, 1),
            CzestotliwoscFaktur.Rok => new DateOnly(dzien.Year, 1, 1),
            _ => Pierwszy(dzien),
        };
        var okresOd = Dodaj(baza, krok);
        return new TerminFaktury(dzien, DzienRoboczy.Przesun(dzien, Przesuniecie, czyWolny), okresOd, Dodaj(okresOd, Co).AddDays(-1));
    }

    private DateOnly Dodaj(DateOnly data, int jednostki) =>
        Czestotliwosc == CzestotliwoscFaktur.Tydzien ? data.AddDays(jednostki * DniTygodnia) : data.AddMonths(jednostki * MiesiaceJednostki);

    private DateOnly Dzien(DateOnly miesiac) =>
        new(miesiac.Year, miesiac.Month, Math.Min(DzienMiesiaca ?? Poczatek.Day, DateTime.DaysInMonth(miesiac.Year, miesiac.Month)));

    private static DateOnly Pierwszy(DateOnly d) => new(d.Year, d.Month, 1);

    private static int Iso(DateOnly d) => d.DayOfWeek == DayOfWeek.Sunday ? DniTygodnia : (int)d.DayOfWeek;
}
