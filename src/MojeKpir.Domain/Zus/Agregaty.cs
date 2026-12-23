using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Zus;

public readonly record struct UstawieniaZusId(Guid Value) : IStronglyTypedId;

public readonly record struct SkladkiZusId(Guid Value) : IStronglyTypedId;

public readonly record struct PlatnoscZusId(Guid Value) : IStronglyTypedId;

[EventContract("zus.contributions_approved", 1)]
public sealed record SkladkiZusZatwierdzone(Guid TenantId, Guid SkladkiId, string Miesiac, int Wersja, decimal Razem) : IDomainEvent;

[EventContract("zus.payment_registered", 1)]
public sealed record PlatnoscZusZarejestrowana(Guid TenantId, Guid PlatnoscId, string Miesiac, DateOnly Data, decimal Kwota) : IDomainEvent;

/// <summary>
/// Dane do ustawień ZUS. <paramref name="StopaWypadkowa"/> <c>null</c> — stopa dla płatnika zgłaszającego do 9 osób;
/// dane poprzedniego roku dotyczą roku, w którym ustawienie zaczyna obowiązywać (<c>null</c> — bierze się je z księgi).
/// </summary>
public sealed record DaneUstawienZus(
    bool DobrowolneChorobowe, decimal? StopaWypadkowa, decimal? ZadeklarowanaPodstawa, bool BezFunduszy, bool SkladkiWKosztach, bool ZdrowotnaWgPoprzedniegoRoku,
    decimal? PrzychodPoprzedniegoRoku, decimal? DochodPoprzedniegoRoku, int? DniPoprzedniegoRoku)
{
    public static readonly DaneUstawienZus Domyslne = new(false, null, null, false, false, false, null, null, null);
}

/// <summary>Punkt osi czasu ustawień ZUS firmy: obowiązuje od pierwszego dnia miesiąca do następnego punktu.</summary>
public sealed class UstawieniaZus : AggregateRoot<UstawieniaZusId>, ITenantOwned
{
    public const decimal MaksymalnaKwota = 999_999_999.99m;

    private UstawieniaZus()
        : base(new UstawieniaZusId(Guid.AllBitsSet))
    {
    }

    private UstawieniaZus(UstawieniaZusId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly ObowiazujeOd { get; private set; }

    public DaneUstawienZus Dane { get; private set; } = DaneUstawienZus.Domyslne;

    public static Result<UstawieniaZus> Utworz(UstawieniaZusId id, TenantId tenantId, DateOnly od, DaneUstawienZus dane, ZasadySkladekZus zasady)
    {
        if (od.Day != 1)
        {
            return Blad("obowiazujeOd", "Ustawienia zmieniają się od pierwszego dnia miesiąca.");
        }

        var u = new UstawieniaZus(id) { TenantId = tenantId, ObowiazujeOd = od };
        var wynik = u.Zmien(dane, zasady);
        return wynik.IsFailure ? wynik.Error : u;
    }

    public Result Zmien(DaneUstawienZus dane, ZasadySkladekZus zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var bledy = new Dictionary<string, string[]>();
        if (dane.StopaWypadkowa is { } stopa && (stopa < zasady.StopaWypadkowaMin || stopa > zasady.StopaWypadkowaMax || decimal.Round(stopa, 2) != stopa))
        {
            bledy["stopaWypadkowa"] = ["Stopa wypadkowa jest poza zakresem dopuszczonym ustawą."];
        }

        foreach (var (pole, kwota, ujemna) in new[]
        {
            ("zadeklarowanaPodstawa", dane.ZadeklarowanaPodstawa, false), ("przychodPoprzedniegoRoku", dane.PrzychodPoprzedniegoRoku, false),
            ("dochodPoprzedniegoRoku", dane.DochodPoprzedniegoRoku, true),
        })
        {
            if (kwota is { } k && (Math.Abs(k) > MaksymalnaKwota || (k < 0m && !ujemna) || decimal.Round(k, 2) != k))
            {
                bledy[pole] = ["Kwota jest niepoprawna."];
            }
        }

        if (dane.DniPoprzedniegoRoku is < 0 or > 366)
        {
            bledy["dniPoprzedniegoRoku"] = ["Liczba dni od 0 do 366."];
        }

        if (dane.ZdrowotnaWgPoprzedniegoRoku && dane.PrzychodPoprzedniegoRoku is null)
        {
            bledy["przychodPoprzedniegoRoku"] = ["Podaj przychód poprzedniego roku."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("zus.ustawienia_niepoprawne", "Ustawienia ZUS są niepoprawne.", bledy);
        }

        Dane = dane;
        return Result.Success();
    }

    private static Error Blad(string pole, string opis) =>
        Error.Validation("zus.ustawienia_niepoprawne", "Ustawienia ZUS są niepoprawne.", new Dictionary<string, string[]> { [pole] = [opis] });
}

/// <summary>Wyliczone składki miesiąca — migawka zapisywana przy zatwierdzeniu.</summary>
public sealed record KwotySkladekZus(
    string Wariant, string FormaOpodatkowania, int DniUbezpieczenia, SkladkiSpoleczne Spoleczne, decimal PodstawaObliczenZdrowotnej, decimal PodstawaZdrowotna, decimal Zdrowotna)
{
    public decimal Razem => Spoleczne.Razem + Spoleczne.Fundusze + Zdrowotna;
}

/// <summary>Zatwierdzona wersja składek miesiąca. Rekord jest tylko dopisywany: korekta to kolejna wersja z uzasadnieniem; wyliczenie robocze nie jest zapisywane.</summary>
public sealed class SkladkiZus : AggregateRoot<SkladkiZusId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUzasadnienia = 300;

    private SkladkiZus()
        : base(new SkladkiZusId(Guid.AllBitsSet))
    {
    }

    private SkladkiZus(SkladkiZusId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly Miesiac { get; private set; }

    public int Wersja { get; private set; }

    public KwotySkladekZus Kwoty { get; private set; } = null!;

    public decimal Razem { get; private set; }

    public string? Uzasadnienie { get; private set; }

    public DateTimeOffset ZatwierdzonoO { get; private set; }

    public static Result<SkladkiZus> Zatwierdz(
        SkladkiZusId id, TenantId tenantId, DateOnly miesiac, SkladkiZus? poprzednia, KwotySkladekZus kwoty, string? uzasadnienie, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(kwoty);
        if (poprzednia is not null)
        {
            if (poprzednia.Kwoty == kwoty)
            {
                return Error.BusinessRule("zus.skladki_bez_zmian", "Składki są zatwierdzone i nic się w nich nie zmieniło.");
            }

            if (string.IsNullOrWhiteSpace(uzasadnienie))
            {
                return Error.Validation(
                    "zus.skladki_niepoprawne", "Dane składek są niepoprawne.", new Dictionary<string, string[]> { ["uzasadnienie"] = ["Korekta wymaga uzasadnienia."] });
            }
        }

        var s = new SkladkiZus(id)
        {
            TenantId = tenantId, Miesiac = MiesiacZus.Poczatek(miesiac), Wersja = (poprzednia?.Wersja ?? 0) + 1, Kwoty = kwoty, Razem = kwoty.Razem, ZatwierdzonoO = teraz,
            Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim(),
        };
        s.Raise(new SkladkiZusZatwierdzone(tenantId.Value, id.Value, $"{s.Miesiac:yyyy-MM}", s.Wersja, s.Razem));
        return s;
    }
}

public enum RodzajPlatnosciZus
{
    Skladki = 1,
    RozliczenieRoczne = 2,
}

/// <summary>Podział wpłaty: społeczne odlicza się od dochodu, zdrowotną rozlicza osobno, fundusze są kosztem.</summary>
public sealed record PodzialPlatnosciZus(decimal Spoleczne, decimal Zdrowotna, decimal Fundusze)
{
    public decimal Razem => Spoleczne + Zdrowotna + Fundusze;

    /// <summary>Podział proporcjonalny do należnych składek; <c>null</c>, gdy nie ma czego dzielić.</summary>
    public static PodzialPlatnosciZus? Proporcjonalnie(decimal kwota, PodzialPlatnosciZus nalezne)
    {
        ArgumentNullException.ThrowIfNull(nalezne);
        if (nalezne.Razem <= 0m)
        {
            return null;
        }

        if (kwota == nalezne.Razem)
        {
            return nalezne;
        }

        var spoleczne = KwotaZus.Grosze(kwota * nalezne.Spoleczne / nalezne.Razem);
        var fundusze = Math.Min(KwotaZus.Grosze(kwota * nalezne.Fundusze / nalezne.Razem), kwota - spoleczne);
        return new(spoleczne, kwota - spoleczne - fundusze, fundusze);
    }
}

/// <summary>Wpłata do ZUS wpisana ręcznie. Dzień wpłaty decyduje, w którym miesiącu składki zmniejszają dochód.</summary>
public sealed class PlatnoscZus : AggregateRoot<PlatnoscZusId>, ITenantOwned
{
    public const int MaksymalnaDlugoscOpisu = 200;

    private PlatnoscZus()
        : base(new PlatnoscZusId(Guid.AllBitsSet))
    {
    }

    private PlatnoscZus(PlatnoscZusId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly Data { get; private set; }

    public DateOnly Miesiac { get; private set; }

    public RodzajPlatnosciZus Rodzaj { get; private set; }

    public decimal Kwota { get; private set; }

    public decimal Spoleczne { get; private set; }

    public decimal Zdrowotna { get; private set; }

    public decimal Fundusze { get; private set; }

    public string? Opis { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<PlatnoscZus> Utworz(
        PlatnoscZusId id, TenantId tenantId, DateOnly data, DateOnly miesiac, RodzajPlatnosciZus rodzaj, decimal kwota, PodzialPlatnosciZus? podzial, string? opis,
        DateOnly dzis, DateTimeOffset teraz)
    {
        var bledy = new Dictionary<string, string[]>();
        if (data > dzis)
        {
            bledy["data"] = ["Data wpłaty nie może być z przyszłości."];
        }

        if (kwota is <= 0m or > UstawieniaZus.MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
        {
            bledy["kwota"] = ["Podaj kwotę większą od zera, z dokładnością do groszy."];
        }
        else if (podzial is null)
        {
            bledy["spoleczne"] = ["Za ten miesiąc nie ma należnych składek — podaj podział wpłaty."];
        }
        else if (podzial.Spoleczne < 0m || podzial.Zdrowotna < 0m || podzial.Fundusze < 0m || podzial.Razem != kwota)
        {
            bledy["spoleczne"] = ["Podział wpłaty musi sumować się do jej kwoty."];
        }

        if (opis?.Trim().Length > MaksymalnaDlugoscOpisu)
        {
            bledy["opis"] = [$"Najwyżej {MaksymalnaDlugoscOpisu} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("zus.platnosc_niepoprawna", "Dane wpłaty są niepoprawne.", bledy);
        }

        var p = new PlatnoscZus(id)
        {
            TenantId = tenantId, Data = data, Miesiac = MiesiacZus.Poczatek(miesiac), Rodzaj = rodzaj, Kwota = kwota, Spoleczne = podzial!.Spoleczne, Zdrowotna = podzial.Zdrowotna,
            Fundusze = podzial.Fundusze, Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim(), UtworzonoO = teraz,
        };
        p.Raise(new PlatnoscZusZarejestrowana(tenantId.Value, id.Value, $"{p.Miesiac:yyyy-MM}", data, kwota));
        return p;
    }
}
