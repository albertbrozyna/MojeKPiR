using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Pojazdy;

public readonly record struct PojazdId(Guid Value) : IStronglyTypedId;

[EventContract("pojazd.changed", 1)]
public sealed record PojazdZmieniony(Guid TenantId, Guid PojazdId) : IDomainEvent;

[EventContract("pojazd.deleted", 1)]
public sealed record PojazdUsuniety(Guid TenantId, Guid PojazdId) : IDomainEvent;

[EventContract("pojazd.usage_changed", 1)]
public sealed record SposobUzytkowaniaZmieniony(Guid TenantId, Guid PojazdId, DateOnly Od, string Sposob) : IDomainEvent;

[EventContract("pojazd.mileage_closed", 1)]
public sealed record EwidencjaPrzebieguZamknieta(Guid TenantId, Guid PojazdId, DateOnly Od, DateOnly Do, int Km) : IDomainEvent;

[EventContract("pojazd.mileage_reopened", 1)]
public sealed record EwidencjaPrzebieguOtwarta(Guid TenantId, Guid PojazdId, DateOnly Od, string Powod) : IDomainEvent;

public enum SposobUzytkowania
{
    Mieszany = 1,
    Wylaczny = 2,
}

/// <summary>Sposób używania od wskazanego dnia do początku następnego okresu. <paramref name="Ewidencja"/> — w tym okresie obowiązuje ewidencja przebiegu.</summary>
public sealed record OkresUzytkowania(
    DateOnly Od, SposobUzytkowania Sposob, string? Podstawa = null, bool Ewidencja = false, int? LicznikOd = null, DateOnly? PierwszyWydatek = null, DateOnly? Vat26 = null);

/// <summary>Zamknięty okres ewidencji: stany licznika, suma kilometrów i numery wpisów (art. 86a ust. 7 pkt 3 i 5 ustawy o VAT).</summary>
public sealed record ZamkniecieEwidencji(DateOnly Od, DateOnly Do, int LicznikOd, int LicznikDo, int PierwszyNumer, int LiczbaWpisow, DateTimeOffset ZamknietoO)
{
    public int Km => LicznikDo - LicznikOd;
}

public sealed record DanePojazdu(
    string? NumerRejestracyjny,
    string? Marka,
    string? Model,
    string? Rodzaj,
    string? Tytul,
    string? Naped,
    int? EmisjaCo2,
    DateOnly DataOd,
    decimal? Wartosc = null,
    decimal? WartoscUbezpieczenia = null,
    Guid? SrodekTrwalyId = null,
    string? Uwagi = null,
    DateOnly? DataNabycia = null,
    decimal? VatNabycia = null);

public sealed record DaneSposobuUzytkowania(DateOnly Od, SposobUzytkowania Sposob, string? Podstawa = null, int? Licznik = null, DateOnly? PierwszyWydatek = null);

/// <summary>
/// Pojazd używany w działalności (10b, ADR-091): cechy wpływające na limity, oś czasu sposobu używania i zamknięcia ewidencji przebiegu.
/// Bez wpisu na osi pojazd jest używany w sposób mieszany — pełne odliczenia wymagają jawnego wskazania podstawy.
/// </summary>
public sealed class Pojazd : AggregateRoot<PojazdId>, ITenantOwned
{
    public const string KodBezLeasingu = "pojazd.bez_leasingu";
    public const int MaksymalnaDlugoscNumeru = 16;
    public const int MaksymalnaDlugoscNazwy = 80;
    public const int MaksymalnaDlugoscKodu = 40;
    public const int MaksymalnaDlugoscUwag = 1000;
    public const int MaksymalnaDlugoscPowodu = 300;
    public const int MaksymalnaEmisja = 2000;
    public const int MaksymalnyLicznik = 9_999_999;
    public const int MaksymalnaLiczbaOkresow = 100;
    public const decimal MaksymalnaKwota = 999_999_999.99m;

    private List<OkresUzytkowania> _okresy = [];
    private List<ZamkniecieEwidencji> _zamkniecia = [];

    private Pojazd()
        : base(new PojazdId(Guid.AllBitsSet))
    {
    }

    private Pojazd(PojazdId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string NumerRejestracyjny { get; private set; } = string.Empty;

    public string Marka { get; private set; } = string.Empty;

    public string Model { get; private set; } = string.Empty;

    public string Rodzaj { get; private set; } = string.Empty;

    public string Tytul { get; private set; } = string.Empty;

    public string Naped { get; private set; } = string.Empty;

    /// <summary>Emisja CO2 w gramach na kilometr; <c>null</c> — brak danych w dokumentach.</summary>
    public int? EmisjaCo2 { get; private set; }

    /// <summary>Dzień rozpoczęcia używania w działalności.</summary>
    public DateOnly DataOd { get; private set; }

    /// <summary>Ostatni dzień używania w działalności; <c>null</c> — pojazd jest używany.</summary>
    public DateOnly? DataDo { get; private set; }

    /// <summary>Wartość samochodu razem z podatkiem, którego nie wolno odliczyć (art. 23 ust. 5a ustawy o PIT).</summary>
    public decimal? Wartosc { get; private set; }

    /// <summary>Wartość przyjęta dla celów ubezpieczenia.</summary>
    public decimal? WartoscUbezpieczenia { get; private set; }

    public Guid? SrodekTrwalyId { get; private set; }

    /// <summary>Dzień zakupu, importu albo oddania do używania — od jego miesiąca biegnie okres korekty VAT (art. 90b ustawy o VAT).</summary>
    public DateOnly? DataNabycia { get; private set; }

    /// <summary>Cały podatek z faktury zakupu, niezależnie od odliczonej części.</summary>
    public decimal? VatNabycia { get; private set; }

    /// <summary>Umowa leasingu operacyjnego; zostaje na karcie także po wykupie.</summary>
    public UmowaLeasingu? Leasing { get; private set; }

    public string? Uwagi { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    /// <summary>Licznik zmian wpisów: każda zmiana ewidencji zapisuje także pojazd, więc wpis i zamknięcie okresu nie miną się w czasie (ADR-007).</summary>
    public int WersjaEwidencji { get; private set; }

    /// <summary>Ostatni dzień zamkniętej ewidencji — wpisów do tego dnia nie wolno zmieniać.</summary>
    public DateOnly? EwidencjaZamknietaDo { get; private set; }

    public IReadOnlyList<OkresUzytkowania> Okresy => _okresy;

    public IReadOnlyList<ZamkniecieEwidencji> Zamkniecia => _zamkniecia;

    public string Nazwa => $"{Marka} {Model} ({NumerRejestracyjny})";

    public bool Uzywany => DataDo is null;

    /// <summary>Okres ewidencji, który można teraz uzupełniać; <c>null</c> — pojazd bez ewidencji albo wycofany.</summary>
    public OkresUzytkowania? BiezacaEwidencja => Uzywany && _okresy.LastOrDefault() is { Ewidencja: true } o ? o : null;

    public static string NormalizujNumer(string? numer) => new([.. (numer ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToUpperInvariant)]);

    public static Result<Pojazd> Utworz(PojazdId id, TenantId tenantId, DanePojazdu dane, RegulyPojazdow reguly, DateTimeOffset teraz)
    {
        var pojazd = new Pojazd(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = pojazd.Zmien(dane, reguly);
        return wynik.IsFailure ? wynik.Error : pojazd;
    }

    public Result Zmien(DanePojazdu dane, RegulyPojazdow reguly)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(reguly);
        var bledy = new Dictionary<string, string[]>();
        var numer = NormalizujNumer(dane.NumerRejestracyjny);
        if (numer.Length is 0 or > MaksymalnaDlugoscNumeru || !numer.All(char.IsLetterOrDigit))
        {
            bledy["numerRejestracyjny"] = [$"Numer rejestracyjny: litery i cyfry, do {MaksymalnaDlugoscNumeru} znaków."];
        }

        Tekst(dane.Marka, "marka", "Marka", bledy);
        Tekst(dane.Model, "model", "Model", bledy);
        var tytul = reguly.Tytuly.FirstOrDefault(t => t.Kod == dane.Tytul);
        if (reguly.Rodzaje.All(r => r.Kod != dane.Rodzaj))
        {
            bledy["rodzaj"] = ["Wybierz rodzaj pojazdu z listy."];
        }

        if (tytul is null)
        {
            bledy["tytul"] = ["Wybierz z listy, na jakiej podstawie używasz pojazdu."];
        }

        if (!reguly.Napedy.Contains(dane.Naped ?? string.Empty, StringComparer.Ordinal))
        {
            bledy["naped"] = ["Wybierz napęd z listy."];
        }

        if (dane.EmisjaCo2 is < 0 or > MaksymalnaEmisja)
        {
            bledy["emisjaCo2"] = [$"Emisja: od 0 do {MaksymalnaEmisja} g/km."];
        }

        Kwota(dane.Wartosc, "wartosc", bledy);
        Kwota(dane.WartoscUbezpieczenia, "wartoscUbezpieczenia", bledy);
        if (dane.SrodekTrwalyId is not null && tytul is { SrodekTrwaly: false })
        {
            bledy["srodekTrwalyId"] = ["Środek trwały dotyczy tylko pojazdu z ewidencji środków trwałych firmy."];
        }

        Kwota(dane.VatNabycia, "vatNabycia", bledy);
        if (tytul is { SrodekTrwaly: false })
        {
            foreach (var (pole, podane) in new[] { ("dataNabycia", dane.DataNabycia is not null), ("vatNabycia", dane.VatNabycia is not null) }.Where(x => x.Item2))
            {
                bledy[pole] = ["Dane zakupu dotyczą tylko pojazdu z majątku firmy."];
            }
        }

        if (dane.DataOd > DataDo || (_okresy.Count > 0 && dane.DataOd > _okresy[0].Od))
        {
            bledy["dataOd"] = ["Początek używania nie może być późniejszy niż sposób używania ani wycofanie pojazdu."];
        }

        if (dane.Uwagi?.Trim().Length > MaksymalnaDlugoscUwag)
        {
            bledy["uwagi"] = [$"Uwagi: do {MaksymalnaDlugoscUwag} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("pojazd.niepoprawny", "Dane pojazdu są niepoprawne.", bledy);
        }

        NumerRejestracyjny = numer;
        Marka = dane.Marka!.Trim();
        Model = dane.Model!.Trim();
        Rodzaj = dane.Rodzaj!;
        Tytul = dane.Tytul!;
        Naped = dane.Naped!;
        EmisjaCo2 = dane.EmisjaCo2;
        DataOd = dane.DataOd;
        Wartosc = dane.Wartosc;
        WartoscUbezpieczenia = dane.WartoscUbezpieczenia;
        SrodekTrwalyId = dane.SrodekTrwalyId;
        DataNabycia = dane.DataNabycia;
        VatNabycia = dane.VatNabycia;
        Uwagi = string.IsNullOrWhiteSpace(dane.Uwagi) ? null : dane.Uwagi.Trim();
        Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Zapisuje warunki umowy albo — dla <c>null</c> — usuwa je z karty.</summary>
    public Result UstawLeasing(UmowaLeasingu? umowa, RegulyPojazdow reguly)
    {
        ArgumentNullException.ThrowIfNull(reguly);
        if (umowa is null)
        {
            Leasing = null;
            Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
            return Result.Success();
        }

        if (!MoznaDodacLeasing(Tytul, reguly.Wydatki) && Leasing is null)
        {
            return Error.BusinessRule(KodBezLeasingu, "Umowę leasingu można dodać do pojazdu używanego na podstawie leasingu.");
        }

        var wynik = umowa.Sprawdz();
        if (wynik.IsSuccess)
        {
            Leasing = umowa;
            Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public static bool MoznaDodacLeasing(string tytul, IReadOnlyList<WydatekPojazdu> wydatki)
    {
        ArgumentNullException.ThrowIfNull(wydatki);
        return wydatki.Any(w => w.Kod == WydatekPojazdu.LeasingKapital && w.Dla(tytul));
    }

    public OkresUzytkowania? NaDzien(DateOnly dzien) => _okresy.LastOrDefault(o => o.Od <= dzien);

    /// <summary>
    /// Zmienia sposób używania od wskazanego dnia. Zmiana kończąca ewidencję przebiegu zamyka ją stanem licznika z dnia zmiany. Ten sam dzień co ostatnia zmiana
    /// poprawia ją, dopóki nie zamknięto żadnego jej miesiąca.
    /// </summary>
    public Result UstawSposob(DaneSposobuUzytkowania d, RegulyPojazdow reguly, IReadOnlyList<Przejazd> przejazdy, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(reguly);
        ArgumentNullException.ThrowIfNull(przejazdy);
        if (!Uzywany)
        {
            return Wycofany();
        }

        var bledy = new Dictionary<string, string[]>();
        var podstawa = d.Sposob == SposobUzytkowania.Wylaczny ? reguly.Podstawy.FirstOrDefault(p => p.Kod == d.Podstawa) : null;
        if (!Enum.IsDefined(d.Sposob))
        {
            bledy["sposob"] = ["Wybierz sposób używania."];
        }

        if (d.Sposob == SposobUzytkowania.Wylaczny && podstawa is null)
        {
            bledy["podstawa"] = ["Wskaż, co potwierdza używanie wyłącznie w działalności."];
        }

        var ostatni = _okresy.LastOrDefault();
        if (d.Od < DataOd)
        {
            bledy["od"] = ["Dzień nie może poprzedzać początku używania pojazdu."];
        }
        else if (d.Od < ostatni?.Od)
        {
            bledy["od"] = ["Zmiany dodaje się kolejno — podaj dzień nie wcześniejszy niż ostatnia zmiana."];
        }
        else if (d.Od <= EwidencjaZamknietaDo)
        {
            bledy["od"] = ["Ewidencja przebiegu za ten dzień jest zamknięta."];
        }

        if (d.Licznik is < 0 or > MaksymalnyLicznik)
        {
            bledy["licznik"] = [$"Stan licznika: od 0 do {MaksymalnyLicznik} km."];
        }
        else if (d.Licznik is null && (podstawa is { WymagaEwidencji: true } || (ostatni is { Ewidencja: true } && d.Od > ostatni.Od)))
        {
            bledy["licznik"] = ["Podaj stan licznika na początek dnia zmiany."];
        }

        if (d.PierwszyWydatek is { } wydatek && wydatek < d.Od)
        {
            bledy["pierwszyWydatek"] = ["Pierwszy wydatek nie może poprzedzać dnia zmiany."];
        }

        if (ostatni is not null && ostatni.Od != d.Od && _okresy.Count >= MaksymalnaLiczbaOkresow)
        {
            bledy["od"] = [$"Najwyżej {MaksymalnaLiczbaOkresow} zmian sposobu używania."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("pojazd.sposob_niepoprawny", "Zmiana sposobu używania jest niepoprawna.", bledy);
        }

        if (podstawa is not { WymagaEwidencji: true } && ostatni is { Ewidencja: true } && przejazdy.Any(p => p.Data >= d.Od))
        {
            return WpisyPoDniu();
        }

        if (ostatni?.Od == d.Od)
        {
            _okresy = [.. _okresy.Take(_okresy.Count - 1)];
        }
        else if (ostatni is { Ewidencja: true })
        {
            var koniec = ZakonczEwidencje(d.Od.AddDays(-1), d.Licznik!.Value, przejazdy, teraz);
            if (koniec.IsFailure)
            {
                return koniec;
            }
        }

        _okresy =
        [
            .. _okresy,
            new OkresUzytkowania(
                d.Od, d.Sposob, podstawa?.Kod, podstawa is { WymagaEwidencji: true }, podstawa is { WymagaEwidencji: true } ? d.Licznik : null,
                podstawa is { WymagaVat26: true } ? d.PierwszyWydatek : null),
        ];
        Raise(new SposobUzytkowaniaZmieniony(TenantId.Value, Id.Value, d.Od, d.Sposob.ToString()));
        return Result.Success();
    }

    /// <summary>Zapisuje dzień złożenia informacji VAT-26 dla bieżącego sposobu używania (<c>null</c> — cofnięcie pomyłki).</summary>
    public Result ZapiszVat26(DateOnly? zlozono, RegulyPojazdow reguly, DateOnly dzis)
    {
        ArgumentNullException.ThrowIfNull(reguly);
        if (_okresy.LastOrDefault() is not { Sposob: SposobUzytkowania.Wylaczny } okres || reguly.Podstawy.FirstOrDefault(p => p.Kod == okres.Podstawa) is not { WymagaVat26: true })
        {
            return Error.BusinessRule("pojazd.vat26_nie_dotyczy", "Informacja VAT-26 dotyczy pojazdu używanego wyłącznie w działalności, z ewidencją przebiegu.");
        }

        if (zlozono > dzis || zlozono < DataOd)
        {
            return Error.Validation(
                "pojazd.vat26_data", "Dzień złożenia VAT-26 jest niepoprawny.",
                new Dictionary<string, string[]> { ["data"] = ["Dzień złożenia: od początku używania pojazdu do dziś."] });
        }

        _okresy = [.. _okresy.Take(_okresy.Count - 1), okres with { Vat26 = zlozono }];
        Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Wycofuje pojazd z działalności (sprzedaż, zwrot, przekazanie); trwająca ewidencja jest zamykana stanem licznika z ostatniego dnia.</summary>
    public Result Wycofaj(DateOnly data, int? licznik, IReadOnlyList<Przejazd> przejazdy, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(przejazdy);
        if (!Uzywany)
        {
            return Wycofany();
        }

        var bledy = new Dictionary<string, string[]>();
        if (data < DataOd || data < _okresy.LastOrDefault()?.Od || data < EwidencjaZamknietaDo)
        {
            bledy["data"] = ["Dzień wycofania nie może poprzedzać ostatniej zmiany sposobu używania ani zamkniętej ewidencji."];
        }

        var ewidencja = BiezacaEwidencja is not null;
        if (ewidencja && licznik is null or < 0 or > MaksymalnyLicznik)
        {
            bledy["licznik"] = ["Podaj stan licznika na koniec tego dnia."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("pojazd.wycofanie_niepoprawne", "Wycofanie pojazdu jest niepoprawne.", bledy);
        }

        if (ewidencja)
        {
            if (przejazdy.Any(p => p.Data > data))
            {
                return WpisyPoDniu();
            }

            var koniec = ZakonczEwidencje(data, licznik!.Value, przejazdy, teraz);
            if (koniec.IsFailure)
            {
                return koniec;
            }
        }

        DataDo = data;
        Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Cofa omyłkowe wycofanie; ewidencję zamkniętą przy wycofaniu otwiera osobna operacja.</summary>
    public Result Przywroc()
    {
        if (Uzywany)
        {
            return Error.BusinessRule("pojazd.uzywany", "Pojazd nie jest wycofany.");
        }

        DataDo = null;
        Raise(new PojazdZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Sprawdza, czy wpis z tego dnia można dodać, zmienić albo usunąć.</summary>
    public Result MoznaZmienicWpis(DateOnly data)
    {
        if (BiezacaEwidencja is not { } okres)
        {
            return Error.BusinessRule("pojazd.bez_ewidencji", "Pojazd nie ma prowadzonej ewidencji przebiegu — ustaw używanie wyłącznie w działalności na podstawie ewidencji.");
        }

        if (data <= EwidencjaZamknietaDo)
        {
            return Error.BusinessRule("pojazd.ewidencja_zamknieta", "Ewidencja przebiegu za ten miesiąc jest zamknięta.");
        }

        return data < okres.Od
            ? Error.Validation("przejazd.niepoprawny", "Wpis ewidencji przebiegu jest niepoprawny.", new Dictionary<string, string[]> { ["data"] = ["Dzień poprzedza początek ewidencji."] })
            : Result.Success();
    }

    public void OdnotujZmianeWpisow() => WersjaEwidencji++;

    /// <summary>Pierwszy niezamknięty okres ewidencji (najwyżej miesiąc) wraz ze stanem licznika na jego początek.</summary>
    public (DateOnly Od, DateOnly Do, int Licznik)? DoZamkniecia()
    {
        if (BiezacaEwidencja is not { } okres)
        {
            return null;
        }

        var ostatnie = _zamkniecia.LastOrDefault(z => z.Od >= okres.Od);
        var od = ostatnie?.Do.AddDays(1) ?? okres.Od;
        return (od, KoniecMiesiaca(od), ostatnie?.LicznikDo ?? okres.LicznikOd ?? 0);
    }

    /// <summary>Czy miniony miesiąc ewidencji czeka na zamknięcie.</summary>
    public bool ZaleglaEwidencja(DateOnly dzis) => DoZamkniecia() is { } z && z.Do < new DateOnly(dzis.Year, dzis.Month, 1).AddMonths(-1);

    /// <summary>Zamyka kolejny miesiąc ewidencji. Suma kilometrów z wpisów musi się zgadzać z licznikiem.</summary>
    public Result ZamknijMiesiac(int rok, int miesiac, int licznik, IReadOnlyList<Przejazd> przejazdy, DateTimeOffset teraz, DateOnly dzis)
    {
        if (DoZamkniecia() is not { } okres)
        {
            return MoznaZmienicWpis(DateOnly.MaxValue) is { IsFailure: true } brak ? brak : Wycofany();
        }

        if (okres.Od.Year != rok || okres.Od.Month != miesiac)
        {
            return Error.BusinessRule("pojazd.kolejnosc_zamykania", $"Najpierw zamknij ewidencję za {okres.Od.Month:00}/{okres.Od.Year}.")
                .WithArgs(("rok", okres.Od.Year), ("miesiac", okres.Od.Month));
        }

        return okres.Do >= dzis
            ? Error.BusinessRule("pojazd.miesiac_trwa", "Ewidencję zamyka się po zakończeniu miesiąca.")
            : Zamknij(okres.Od, okres.Do, okres.Licznik, licznik, przejazdy, teraz);
    }

    /// <summary>Otwiera ostatnio zamknięty okres bieżącej ewidencji, żeby poprawić wpisy.</summary>
    public Result OtworzOstatni(string? powod)
    {
        var tekst = powod?.Trim() ?? string.Empty;
        if (tekst.Length is 0 or > MaksymalnaDlugoscPowodu)
        {
            return Error.Validation(
                "pojazd.powod", "Podaj powód.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany (do {MaksymalnaDlugoscPowodu} znaków)."] });
        }

        if (BiezacaEwidencja is not { } okres || _zamkniecia.LastOrDefault() is not { } ostatnie || ostatnie.Od < okres.Od)
        {
            return Error.BusinessRule("pojazd.brak_zamknietych", "Bieżąca ewidencja nie ma zamkniętego miesiąca.");
        }

        _zamkniecia = [.. _zamkniecia.Take(_zamkniecia.Count - 1)];
        EwidencjaZamknietaDo = _zamkniecia.LastOrDefault()?.Do;
        Raise(new EwidencjaPrzebieguOtwarta(TenantId.Value, Id.Value, ostatnie.Od, tekst));
        return Result.Success();
    }

    public Result OznaczUsuniecie(bool uzyty)
    {
        if (uzyty || _zamkniecia.Count > 0)
        {
            return Error.BusinessRule("pojazd.uzyty", "Pojazd ma wydatki albo wpisy przebiegu — wycofaj go zamiast usuwać.");
        }

        Raise(new PojazdUsuniety(TenantId.Value, Id.Value));
        return Result.Success();
    }

    private static Error Wycofany() => Error.BusinessRule("pojazd.wycofany", "Pojazd jest wycofany z działalności.");

    private static Error WpisyPoDniu() => Error.BusinessRule("pojazd.wpisy_po_dniu", "Ewidencja ma wpisy po tym dniu — usuń je albo popraw ich daty.");

    private static DateOnly KoniecMiesiaca(DateOnly d) => new DateOnly(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    private static void Tekst(string? wartosc, string pole, string nazwa, Dictionary<string, string[]> bledy)
    {
        if (string.IsNullOrWhiteSpace(wartosc) || wartosc.Trim().Length > MaksymalnaDlugoscNazwy)
        {
            bledy[pole] = [$"{nazwa}: od 1 do {MaksymalnaDlugoscNazwy} znaków."];
        }
    }

    private static void Kwota(decimal? kwota, string pole, Dictionary<string, string[]> bledy)
    {
        if (kwota is { } k && (k <= 0m || k > MaksymalnaKwota || decimal.Round(k, 2) != k))
        {
            bledy[pole] = ["Kwota większa od zera, najwyżej 2 miejsca po przecinku."];
        }
    }

    /// <summary>Zamyka ewidencję ostatniego dnia jej prowadzenia (stan licznika na dzień zakończenia).</summary>
    private Result ZakonczEwidencje(DateOnly ostatniDzien, int licznik, IReadOnlyList<Przejazd> przejazdy, DateTimeOffset teraz)
    {
        if (ostatniDzien == EwidencjaZamknietaDo)
        {
            var koncowy = _zamkniecia[^1].LicznikDo;
            return licznik == koncowy ? Result.Success() : NiezgodnyLicznik(koncowy - licznik);
        }

        var okres = DoZamkniecia()!.Value;
        return ostatniDzien > okres.Do
            ? Error.BusinessRule("pojazd.kolejnosc_zamykania", $"Najpierw zamknij ewidencję za {okres.Od.Month:00}/{okres.Od.Year}.")
                .WithArgs(("rok", okres.Od.Year), ("miesiac", okres.Od.Month))
            : Zamknij(okres.Od, ostatniDzien, okres.Licznik, licznik, przejazdy, teraz);
    }

    private Result Zamknij(DateOnly od, DateOnly doDnia, int licznikOd, int licznikDo, IReadOnlyList<Przejazd> przejazdy, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(przejazdy);
        var wpisy = przejazdy.Where(p => p.Data >= od && p.Data <= doDnia).ToList();
        var roznica = licznikDo - licznikOd - wpisy.Sum(p => p.Km);
        if (roznica != 0)
        {
            return NiezgodnyLicznik(roznica);
        }

        var poprzednie = _zamkniecia.LastOrDefault(z => z.Od >= _okresy[^1].Od);
        var numer = poprzednie is null ? 1 : poprzednie.PierwszyNumer + poprzednie.LiczbaWpisow;
        _zamkniecia = [.. _zamkniecia, new ZamkniecieEwidencji(od, doDnia, licznikOd, licznikDo, numer, wpisy.Count, teraz)];
        EwidencjaZamknietaDo = doDnia;
        Raise(new EwidencjaPrzebieguZamknieta(TenantId.Value, Id.Value, od, doDnia, licznikDo - licznikOd));
        return Result.Success();
    }

    private static Error NiezgodnyLicznik(int roznica) =>
        Error.BusinessRule("pojazd.licznik_niezgodny", $"Licznik nie zgadza się z wpisami — różnica {roznica} km. Uzupełnij brakujące przejazdy albo popraw stan licznika.")
            .WithArgs(("roznica", roznica));
}
