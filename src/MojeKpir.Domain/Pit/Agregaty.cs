using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Pit;

public readonly record struct ZaliczkaPitId(Guid Value) : IStronglyTypedId;

public readonly record struct WplataPitId(Guid Value) : IStronglyTypedId;

public readonly record struct OdliczeniePitId(Guid Value) : IStronglyTypedId;

[EventContract("pit.advance_approved", 1)]
public sealed record ZaliczkaPitZatwierdzona(Guid TenantId, Guid ZaliczkaId, string Okres, int Wersja, decimal Kwota) : IDomainEvent;

[EventContract("pit.payment_registered", 1)]
public sealed record WplataPitZarejestrowana(Guid TenantId, Guid WplataId, string Okres, DateOnly Data, decimal Kwota) : IDomainEvent;

/// <summary>Zatwierdzona wersja zaliczki. Rekord jest tylko dopisywany: korekta to kolejna wersja z uzasadnieniem.</summary>
public sealed class ZaliczkaPit : AggregateRoot<ZaliczkaPitId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUzasadnienia = 300;

    private ZaliczkaPit()
        : base(new ZaliczkaPitId(Guid.AllBitsSet))
    {
    }

    private ZaliczkaPit(ZaliczkaPitId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Kod okresu: <c>RRRR-MM</c> albo <c>RRRR-Qn</c>.</summary>
    public string Okres { get; private set; } = string.Empty;

    public int Rok { get; private set; }

    public int Wersja { get; private set; }

    public KwotyPit Kwoty { get; private set; } = null!;

    public decimal Poprzednie { get; private set; }

    public decimal Zaliczka { get; private set; }

    public string? Uzasadnienie { get; private set; }

    public DateTimeOffset ZatwierdzonoO { get; private set; }

    /// <summary>Podatek od początku roku pomniejszony o należne zaliczki za wcześniejsze okresy (art. 44 ust. 3 pkt 3, ust. 3f); nigdy ujemna.</summary>
    public static decimal DoZaplaty(KwotyPit kwoty, decimal poprzednie)
    {
        ArgumentNullException.ThrowIfNull(kwoty);
        return Math.Max(kwoty.Podatek - poprzednie, 0m);
    }

    public bool Zgodna(KwotyPit kwoty, decimal poprzednie) => Kwoty == kwoty && Poprzednie == poprzednie;

    public static Result<ZaliczkaPit> Zatwierdz(
        ZaliczkaPitId id, TenantId tenantId, OkresPodatkowy okres, ZaliczkaPit? ostatnia, KwotyPit kwoty, decimal poprzednie, string? uzasadnienie, DateTimeOffset teraz)
    {
        if (ostatnia is not null)
        {
            if (ostatnia.Zgodna(kwoty, poprzednie))
            {
                return Error.BusinessRule("pit.zaliczka_bez_zmian", "Zaliczka jest zatwierdzona i nic się w niej nie zmieniło.");
            }

            if (string.IsNullOrWhiteSpace(uzasadnienie))
            {
                return Error.Validation(
                    "pit.zaliczka_niepoprawna", "Dane zaliczki są niepoprawne.", new Dictionary<string, string[]> { ["uzasadnienie"] = ["Korekta wymaga uzasadnienia."] });
            }
        }

        var z = new ZaliczkaPit(id)
        {
            TenantId = tenantId, Okres = okres.ToString(), Rok = okres.Rok, Wersja = (ostatnia?.Wersja ?? 0) + 1, Kwoty = kwoty, Poprzednie = poprzednie,
            Zaliczka = DoZaplaty(kwoty, poprzednie), ZatwierdzonoO = teraz, Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim(),
        };
        z.Raise(new ZaliczkaPitZatwierdzona(tenantId.Value, id.Value, z.Okres, z.Wersja, z.Zaliczka));
        return z;
    }
}

/// <summary>Wpłata do urzędu: zaliczka za okres albo dopłata z zeznania (okres = rok).</summary>
public sealed class WplataPit : AggregateRoot<WplataPitId>, ITenantOwned
{
    public const int MaksymalnaDlugoscOpisu = 200;
    public const decimal MaksymalnaKwota = 999_999_999.99m;

    private WplataPit()
        : base(new WplataPitId(Guid.AllBitsSet))
    {
    }

    private WplataPit(WplataPitId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly Data { get; private set; }

    public string Okres { get; private set; } = string.Empty;

    public int Rok { get; private set; }

    public decimal Kwota { get; private set; }

    public string? Opis { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<WplataPit> Utworz(WplataPitId id, TenantId tenantId, DateOnly data, OkresPodatkowy okres, decimal kwota, string? opis, DateOnly dzis, DateTimeOffset teraz)
    {
        var bledy = new Dictionary<string, string[]>();
        if (data > dzis)
        {
            bledy["data"] = ["Data wpłaty nie może być z przyszłości."];
        }

        if (kwota is <= 0m or > MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
        {
            bledy["kwota"] = ["Podaj kwotę większą od zera, z dokładnością do groszy."];
        }

        if (opis?.Trim().Length > MaksymalnaDlugoscOpisu)
        {
            bledy["opis"] = [$"Najwyżej {MaksymalnaDlugoscOpisu} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("pit.wplata_niepoprawna", "Dane wpłaty są niepoprawne.", bledy);
        }

        var w = new WplataPit(id)
        {
            TenantId = tenantId, Data = data, Okres = okres.ToString(), Rok = okres.Rok, Kwota = kwota, Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim(), UtworzonoO = teraz,
        };
        w.Raise(new WplataPitZarejestrowana(tenantId.Value, id.Value, w.Okres, data, kwota));
        return w;
    }
}

/// <summary>Rodzaj odliczenia (rejestr, OCP): nowy rodzaj to nowa klasa.</summary>
public interface IRodzajOdliczeniaPit
{
    string Kod { get; }

    /// <summary>Odliczenie zmniejsza podatek zamiast dochodu.</summary>
    bool OdPodatku { get; }

    /// <summary>Dotyczy straty z wcześniejszego roku — wymaga jej roku i limitów.</summary>
    bool DotyczyStraty { get; }

    bool Dozwolone(string forma);

    /// <summary>Uwzględniane dopiero w rozliczeniu rocznym, nie w zaliczkach.</summary>
    bool TylkoRoczne(string forma);
}

public sealed class OdliczenieStratyPit : IRodzajOdliczeniaPit
{
    public string Kod => "Strata";

    public bool OdPodatku => false;

    public bool DotyczyStraty => true;

    public bool Dozwolone(string forma) => true;

    public bool TylkoRoczne(string forma) => false;
}

/// <summary>Wpłaty na IKZE: przy podatku liniowym (art. 30c ust. 3b) i ryczałcie (art. 26 ust. 6g ustawy o PIT w zw. z art. 11 ust. 2 ustawy o ryczałcie) tylko w zeznaniu.</summary>
public sealed class OdliczenieIkzePit : IRodzajOdliczeniaPit
{
    public string Kod => "Ikze";

    public bool OdPodatku => false;

    public bool DotyczyStraty => false;

    public bool Dozwolone(string forma) => true;

    public bool TylkoRoczne(string forma) => forma is "Liniowy" or "Ryczalt";
}

/// <summary>Inne odliczenia od dochodu przy skali (np. darowizny); ich warunki i limity sprawdza użytkownik.</summary>
public sealed class InneOdDochoduPit : IRodzajOdliczeniaPit
{
    public string Kod => "InneOdDochodu";

    public bool OdPodatku => false;

    public bool DotyczyStraty => false;

    public bool Dozwolone(string forma) => forma == "Skala";

    public bool TylkoRoczne(string forma) => false;
}

/// <summary>Inne odliczenia od przychodu przy ryczałcie (np. darowizny, internet); ich warunki i limity sprawdza użytkownik (art. 11 ust. 1 ustawy o ryczałcie).</summary>
public sealed class InneOdPrzychoduPit : IRodzajOdliczeniaPit
{
    public string Kod => "InneOdPrzychodu";

    public bool OdPodatku => false;

    public bool DotyczyStraty => false;

    public bool Dozwolone(string forma) => forma == "Ryczalt";

    public bool TylkoRoczne(string forma) => false;
}

/// <summary>Odliczenia od podatku przy skali (np. ulga na dzieci) — tylko w rozliczeniu rocznym.</summary>
public sealed class InneOdPodatkuPit : IRodzajOdliczeniaPit
{
    public string Kod => "InneOdPodatku";

    public bool OdPodatku => true;

    public bool DotyczyStraty => false;

    public bool Dozwolone(string forma) => forma == "Skala";

    public bool TylkoRoczne(string forma) => true;
}

/// <summary>Odliczenie w roku podatkowym. <see cref="OdMiesiaca"/> — od którego miesiąca działa w zaliczkach; <c>null</c> — dopiero w rozliczeniu rocznym.</summary>
public sealed class OdliczeniePit : AggregateRoot<OdliczeniePitId>, ITenantOwned
{
    private OdliczeniePit()
        : base(new OdliczeniePitId(Guid.AllBitsSet))
    {
    }

    private OdliczeniePit(OdliczeniePitId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Rok { get; private set; }

    public string Rodzaj { get; private set; } = string.Empty;

    public decimal Kwota { get; private set; }

    public int? OdMiesiaca { get; private set; }

    public int? RokStraty { get; private set; }

    public string? Opis { get; private set; }

    /// <summary><paramref name="limitStraty"/> — ile straty wolno jeszcze odliczyć w tym roku; <c>null</c>, gdy takiej straty nie ma.</summary>
    public static Result<OdliczeniePit> Utworz(
        OdliczeniePitId id, TenantId tenantId, int rok, IRodzajOdliczeniaPit rodzaj, string forma, decimal kwota, int? odMiesiaca, int? rokStraty, decimal? limitStraty, string? opis)
    {
        ArgumentNullException.ThrowIfNull(rodzaj);
        var bledy = new Dictionary<string, string[]>();
        if (kwota is <= 0m or > WplataPit.MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
        {
            bledy["kwota"] = ["Podaj kwotę większą od zera, z dokładnością do groszy."];
        }

        if (!rodzaj.Dozwolone(forma))
        {
            bledy["rodzaj"] = ["Tego odliczenia nie ma przy formie opodatkowania firmy w tym roku."];
        }

        if (odMiesiaca is < 1 or > 12)
        {
            bledy["odMiesiaca"] = ["Miesiąc od 1 do 12."];
        }
        else if (odMiesiaca is not null && rodzaj.TylkoRoczne(forma))
        {
            bledy["odMiesiaca"] = ["To odliczenie uwzględnia się dopiero w rozliczeniu rocznym — zostaw pole puste."];
        }

        if (rodzaj.DotyczyStraty)
        {
            if (rokStraty is null || limitStraty is null)
            {
                bledy["rokStraty"] = ["Wskaż rok, z którego jest strata."];
            }
            else if (kwota > limitStraty)
            {
                bledy["kwota"] = ["Kwota przekracza limit odliczenia tej straty w roku."];
            }
        }
        else if (rokStraty is not null)
        {
            bledy["rokStraty"] = ["Rok straty podaje się tylko przy odliczeniu straty."];
        }

        if (opis?.Trim().Length > WplataPit.MaksymalnaDlugoscOpisu)
        {
            bledy["opis"] = [$"Najwyżej {WplataPit.MaksymalnaDlugoscOpisu} znaków."];
        }

        return bledy.Count > 0
            ? Error.Validation("pit.odliczenie_niepoprawne", "Dane odliczenia są niepoprawne.", bledy)
            : new OdliczeniePit(id)
            {
                TenantId = tenantId, Rok = rok, Rodzaj = rodzaj.Kod, Kwota = kwota, OdMiesiaca = odMiesiaca, RokStraty = rokStraty,
                Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim(),
            };
    }
}
