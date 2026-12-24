using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Przelewy;

public readonly record struct PaczkaPrzelewowId(Guid Value) : IStronglyTypedId;

public enum StanPaczki
{
    /// <summary>Do zmiany; po sprawdzeniu zostaje w tym stanie, dopóki coś blokuje przelewy.</summary>
    Robocza = 1,

    /// <summary>Sprawdzona i nic nie blokuje — można wygenerować plik.</summary>
    Zweryfikowana = 2,

    /// <summary>Plik gotowy do wgrania w banku; paczki nie da się już zmienić.</summary>
    Wygenerowana = 3,

    /// <summary>Bank wykonał przelewy.</summary>
    Zrealizowana = 4,
    Anulowana = 5,
}

[EventContract("przelewy.batch_verified", 1)]
public sealed record PaczkaZweryfikowana(Guid TenantId, Guid PaczkaId, bool Gotowa) : IDomainEvent;

[EventContract("przelewy.risk_accepted", 1)]
public sealed record RyzykoPrzelewuZaakceptowane(Guid TenantId, Guid PaczkaId, Guid PozycjaId, string Kody) : IDomainEvent;

[EventContract("przelewy.batch_generated", 1)]
public sealed record PaczkaWygenerowana(Guid TenantId, Guid PaczkaId, string Format, int LiczbaPozycji, decimal Suma) : IDomainEvent;

[EventContract("przelewy.batch_settled", 1)]
public sealed record PaczkaZrealizowana(Guid TenantId, Guid PaczkaId, DateOnly DataZaplaty) : IDomainEvent;

[EventContract("przelewy.batch_cancelled", 1)]
public sealed record PaczkaAnulowana(Guid TenantId, Guid PaczkaId) : IDomainEvent;

public static class BledyPaczki
{
    public static readonly Error Niezmienna = Error.BusinessRule("przelewy.niezmienna", "Plik tej paczki już powstał albo paczkę anulowano — nie można jej zmienić.");
    public static readonly Error Niezweryfikowana = Error.BusinessRule("przelewy.niezweryfikowana", "Paczka nie jest sprawdzona albo coś ją blokuje — sprawdź ją przed utworzeniem pliku.");
    public static readonly Error Nieaktualna = Error.BusinessRule("przelewy.weryfikacja_nieaktualna", "Paczkę sprawdzono innego dnia — wykaz podatników VAT obowiązuje na dzień zlecenia, więc sprawdź ją ponownie.");
    public static readonly Error MinionyDzien = Error.BusinessRule("przelewy.miniony_dzien", "Dzień realizacji już minął — zmień go i sprawdź paczkę ponownie.");
    public static readonly Error BezPliku = Error.BusinessRule("przelewy.bez_pliku", "Najpierw utwórz plik przelewów.");
    public static readonly Error NicDoAkceptacji = Error.BusinessRule("przelewy.nic_do_akceptacji", "Ta pozycja nie ma ryzyka, które można zaakceptować.");
    public static readonly Error PozycjaNieIstnieje = Error.NotFound("przelewy.pozycja_nie_istnieje", "Pozycja paczki nie istnieje.");
}

public sealed record DanePaczki(string? Nazwa, Guid RachunekFirmyId, DateOnly DataRealizacji, string Format);

/// <summary>
/// Paczka przelewów (ADR-098): <c>Robocza → Zweryfikowana → Wygenerowana → Zrealizowana</c>, z możliwością anulowania. Program tylko tworzy plik — wgrywa go człowiek.
/// Każda zmiana danych cofa paczkę do <see cref="StanPaczki.Robocza"/> razem z wynikami sprawdzenia i zaakceptowanym ryzykiem.
/// </summary>
public sealed class PaczkaPrzelewow : AggregateRoot<PaczkaPrzelewowId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 100;
    public const int MaksymalnaDlugoscFormatu = 40;
    public const int MaksymalnaDlugoscPowodu = 300;
    public const int MaksymalnaLiczbaPozycji = 500;
    public const int MaksymalnieDniNaprzod = 365;

    private readonly List<PozycjaPaczki> _pozycje = [];

    private PaczkaPrzelewow()
        : base(new PaczkaPrzelewowId(Guid.AllBitsSet))
    {
    }

    private PaczkaPrzelewow(PaczkaPrzelewowId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string? Nazwa { get; private set; }

    public Guid RachunekFirmyId { get; private set; }

    public DateOnly DataRealizacji { get; private set; }

    /// <summary>Kod formatu pliku z rejestru formatów.</summary>
    public string Format { get; private set; } = string.Empty;

    public StanPaczki Stan { get; private set; }

    public IReadOnlyList<PozycjaPaczki> Pozycje => _pozycje;

    public int LiczbaPozycji { get; private set; }

    public decimal Suma { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public Guid? UtworzylId { get; private set; }

    /// <summary>Dzień ostatniego sprawdzenia bieżącej treści; <c>null</c> — nie sprawdzano od ostatniej zmiany.</summary>
    public DateOnly? DzienWeryfikacji { get; private set; }

    public string? NazwaPliku { get; private set; }

    /// <summary>SHA-256 pliku (szesnastkowo) — pozwala sprawdzić, że do banku trafił ten sam plik.</summary>
    public string? SkrotPliku { get; private set; }

    public DateTimeOffset? WygenerowanoO { get; private set; }

    public Guid? WygenerowalId { get; private set; }

    public DateOnly? DataZaplaty { get; private set; }

    public string? PowodAnulowania { get; private set; }

    public DateTimeOffset? AnulowanoO { get; private set; }

    public static Result<PaczkaPrzelewow> Utworz(PaczkaPrzelewowId id, TenantId tenantId, DanePaczki dane, IReadOnlyList<PozycjaPaczki> pozycje, DateOnly dzis, Guid? autor, DateTimeOffset teraz)
    {
        var p = new PaczkaPrzelewow(id) { TenantId = tenantId, Stan = StanPaczki.Robocza, UtworzonoO = teraz, UtworzylId = autor };
        var wynik = p.Zmien(dane, pozycje, dzis);
        return wynik.IsFailure ? wynik.Error : p;
    }

    /// <summary>Zastępuje dane i pozycje; unieważnia sprawdzenie i akceptacje.</summary>
    public Result Zmien(DanePaczki dane, IReadOnlyList<PozycjaPaczki> pozycje, DateOnly dzis)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(pozycje);
        if (Stan is not (StanPaczki.Robocza or StanPaczki.Zweryfikowana))
        {
            return BledyPaczki.Niezmienna;
        }

        var bledy = new Dictionary<string, string[]>();
        if (dane.Nazwa?.Trim().Length > MaksymalnaDlugoscNazwy)
        {
            bledy["nazwa"] = [$"Nazwa ma najwyżej {MaksymalnaDlugoscNazwy} znaków."];
        }

        if (dane.DataRealizacji < dzis || dane.DataRealizacji > dzis.AddDays(MaksymalnieDniNaprzod))
        {
            bledy["dataRealizacji"] = ["Dzień realizacji: od dziś do roku naprzód."];
        }

        if (pozycje.Count is 0 or > MaksymalnaLiczbaPozycji)
        {
            bledy["pozycje"] = [$"Paczka musi mieć od 1 do {MaksymalnaLiczbaPozycji} przelewów."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("przelewy.nieprawidlowa", "Dane paczki przelewów są nieprawidłowe.", bledy);
        }

        Nazwa = string.IsNullOrWhiteSpace(dane.Nazwa) ? null : dane.Nazwa.Trim();
        RachunekFirmyId = dane.RachunekFirmyId;
        DataRealizacji = dane.DataRealizacji;
        Format = dane.Format;
        _pozycje.Clear();
        _pozycje.AddRange(pozycje);
        for (var i = 0; i < _pozycje.Count; i++)
        {
            _pozycje[i].UstawLp(Id, i + 1);
        }

        LiczbaPozycji = _pozycje.Count;
        Suma = _pozycje.Sum(p => p.Kwota);
        Stan = StanPaczki.Robocza;
        DzienWeryfikacji = null;
        return Result.Success();
    }

    /// <summary>
    /// Zapisuje wyniki sprawdzenia. <paramref name="obowiazkowa"/> = <c>false</c>: błędy nie blokują (blokady zawsze). Akceptacja ryzyka zostaje tylko wtedy,
    /// gdy pozycja nie ma ryzyka, którego akceptujący nie widział.
    /// </summary>
    public Result Zweryfikuj(IReadOnlyDictionary<PozycjaPaczkiId, IReadOnlyList<WynikSprawdzeniaPrzelewu>> wyniki, bool obowiazkowa, DateOnly dzis)
    {
        ArgumentNullException.ThrowIfNull(wyniki);
        if (Stan is not (StanPaczki.Robocza or StanPaczki.Zweryfikowana))
        {
            return BledyPaczki.Niezmienna;
        }

        foreach (var p in _pozycje)
        {
            p.UstawWyniki(wyniki.GetValueOrDefault(p.Id) ?? []);
        }

        DzienWeryfikacji = dzis;
        UstalStan(obowiazkowa);
        Raise(new PaczkaZweryfikowana(TenantId.Value, Id.Value, Stan == StanPaczki.Zweryfikowana));
        return Result.Success();
    }

    public Result AkceptujRyzyko(PozycjaPaczkiId pozycjaId, string? uzasadnienie, Guid uzytkownik, bool obowiazkowa, DateTimeOffset teraz)
    {
        if (Stan is not (StanPaczki.Robocza or StanPaczki.Zweryfikowana))
        {
            return BledyPaczki.Niezmienna;
        }

        if (_pozycje.Find(p => p.Id == pozycjaId) is not { } pozycja)
        {
            return BledyPaczki.PozycjaNieIstnieje;
        }

        var wynik = pozycja.Akceptuj(uzasadnienie, uzytkownik, teraz);
        if (wynik.IsFailure)
        {
            return wynik;
        }

        UstalStan(obowiazkowa);
        Raise(new RyzykoPrzelewuZaakceptowane(TenantId.Value, Id.Value, pozycjaId.Value, string.Join(',', pozycja.Akceptacja!.Kody)));
        return Result.Success();
    }

    /// <summary>Czy wolno teraz utworzyć plik.</summary>
    public Result MoznaWygenerowac(DateOnly dzis) =>
        Stan switch
        {
            StanPaczki.Wygenerowana or StanPaczki.Zrealizowana or StanPaczki.Anulowana => BledyPaczki.Niezmienna,
            StanPaczki.Robocza => BledyPaczki.Niezweryfikowana,
            _ when DzienWeryfikacji != dzis => BledyPaczki.Nieaktualna,
            _ when DataRealizacji < dzis => BledyPaczki.MinionyDzien,
            _ => Result.Success(),
        };

    public Result Wygeneruj(string nazwaPliku, string skrot, Guid? uzytkownik, DateOnly dzis, DateTimeOffset teraz)
    {
        if (MoznaWygenerowac(dzis) is { IsFailure: true } blad)
        {
            return blad;
        }

        Stan = StanPaczki.Wygenerowana;
        NazwaPliku = nazwaPliku;
        SkrotPliku = skrot;
        WygenerowanoO = teraz;
        WygenerowalId = uzytkownik;
        Raise(new PaczkaWygenerowana(TenantId.Value, Id.Value, Format, LiczbaPozycji, Suma));
        return Result.Success();
    }

    /// <summary>Bank wykonał przelewy; zapisy zapłat pozycji ustawia wcześniej <see cref="PozycjaPaczki.PowiazZapis"/>.</summary>
    public Result Zrealizuj(DateOnly dataZaplaty, DateOnly dzis)
    {
        if (Stan != StanPaczki.Wygenerowana)
        {
            return BledyPaczki.BezPliku;
        }

        if (dataZaplaty > dzis || dataZaplaty < DataRealizacji)
        {
            return Error.Validation(
                "przelewy.data_zaplaty", "Dzień zapłaty jest nieprawidłowy.",
                new Dictionary<string, string[]> { ["dataZaplaty"] = ["Dzień zapłaty: od dnia realizacji paczki do dziś."] });
        }

        Stan = StanPaczki.Zrealizowana;
        DataZaplaty = dataZaplaty;
        Raise(new PaczkaZrealizowana(TenantId.Value, Id.Value, dataZaplaty));
        return Result.Success();
    }

    public Result Anuluj(string? powod, DateTimeOffset teraz)
    {
        if (Stan is StanPaczki.Zrealizowana or StanPaczki.Anulowana)
        {
            return Error.BusinessRule("przelewy.anulowanie_niedozwolone", "Zrealizowanej paczki nie można anulować — cofnij jej płatności w rozrachunkach.");
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > MaksymalnaDlugoscPowodu)
        {
            return Error.Validation(
                "przelewy.powod", "Podaj powód anulowania.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany (do {MaksymalnaDlugoscPowodu} znaków)."] });
        }

        Stan = StanPaczki.Anulowana;
        PowodAnulowania = powod.Trim();
        AnulowanoO = teraz;
        Raise(new PaczkaAnulowana(TenantId.Value, Id.Value));
        return Result.Success();
    }

    private void UstalStan(bool obowiazkowa) =>
        Stan = DzienWeryfikacji is not null && _pozycje.TrueForAll(p => !p.Zablokowana(obowiazkowa)) ? StanPaczki.Zweryfikowana : StanPaczki.Robocza;
}
