using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.UkladyUI;

public readonly record struct UkladInterfejsuId(Guid Value) : IStronglyTypedId;

public readonly record struct UkladInterfejsuWersjaId(Guid Value) : IStronglyTypedId;

[EventContract("uklady.changed", 1)]
public sealed record UkladInterfejsuZmieniony(Guid TenantId, Guid UkladId, int Wersja) : IDomainEvent;

/// <summary>Ograniczenia układów interfejsu (ADR-062) — wspólne dla domeny i walidacji aplikacyjnej.</summary>
public static partial class ReguliUkladow
{
    public const int MaksNazwa = 80;
    public const int MaksKlucz = 64;
    public const int MaksRozmiarJson = 64 * 1024;
    public const int MaksWersjiHistorii = 100;
    public const int MaksUkladowNaZasob = 20;
    public const int AktualnaWersjaSchematu = 1;

    public static bool PoprawnyKluczZasobu(string? s) => s is not null && KluczRegex().IsMatch(s);

    [GeneratedRegex("^[a-z0-9][a-z0-9._:-]{0,63}$")]
    private static partial Regex KluczRegex();
}

/// <summary>
/// Układ interfejsu (formularza lub listy) dla zasobu: firmowy (<see cref="UzytkownikId"/> = <c>null</c>) albo osobisty. Treść układu to JSON
/// (parsowany i walidowany w Application przez port); agregat pilnuje nazwy, wersjonowania i limitu rozmiaru. Układ jest wyłącznie prezentacją —
/// nie nadaje uprawnień (ADR-062). Co najmniej jeden układ na zakres+zasób bywa aktywny (jeden aktywny, reszta to szkice/warianty).
/// </summary>
public sealed class UkladInterfejsu : AggregateRoot<UkladInterfejsuId>, ITenantOwned
{
    private UkladInterfejsu()
        : base(new UkladInterfejsuId(Guid.AllBitsSet))
    {
    }

    private UkladInterfejsu(UkladInterfejsuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Właściciel układu osobistego; <c>null</c> = układ całej firmy.</summary>
    public Guid? UzytkownikId { get; private set; }

    /// <summary>Klucz zasobu, np. <c>kontrahent.formularz</c>, <c>kontrahent.lista</c>.</summary>
    public string Zasob { get; private set; } = string.Empty;

    public string Nazwa { get; private set; } = string.Empty;

    public bool Aktywny { get; private set; }

    /// <summary>Numer bieżącej wersji (1 przy utworzeniu, +1 przy każdej zmianie treści/nazwy lub przywróceniu).</summary>
    public int Wersja { get; private set; }

    public int WersjaSchematu { get; private set; } = ReguliUkladow.AktualnaWersjaSchematu;

    public string Tresc { get; private set; } = "{}";

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static Result<(UkladInterfejsu Uklad, UkladInterfejsuWersja Snapshot)> Utworz(
        UkladInterfejsuId id, UkladInterfejsuWersjaId wersjaId, TenantId tenantId, Guid? uzytkownikId, string zasob, string nazwa, string tresc, int wersjaSchematu, bool aktywny, Guid? autor, DateTimeOffset teraz)
    {
        if (!ReguliUkladow.PoprawnyKluczZasobu(zasob))
        {
            return Error.Validation("uklady.zasob", "Klucz zasobu: małe litery, cyfry i . _ : - (do 64 znaków).");
        }

        var u = new UkladInterfejsu(id) { TenantId = tenantId, UzytkownikId = uzytkownikId, Zasob = zasob, Aktywny = aktywny, UtworzonoO = teraz };
        var wynik = u.Ustaw(nazwa, tresc, wersjaSchematu, teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var snapshot = u.Migawka(wersjaId, autor, teraz, "utworzenie");
        return (u, snapshot);
    }

    /// <summary>Zmienia nazwę/treść; wymaga zgodnej oczekiwanej wersji (optymistyczna współbieżność). Zwraca migawkę nowej wersji do historii.</summary>
    public Result<UkladInterfejsuWersja> Zmien(UkladInterfejsuWersjaId wersjaId, int oczekiwanaWersja, string nazwa, string tresc, int wersjaSchematu, Guid? autor, DateTimeOffset teraz)
    {
        if (oczekiwanaWersja != Wersja)
        {
            return Error.Conflict("uklady.konflikt_wersji", $"Układ ma już wersję {Wersja} (oczekiwano {oczekiwanaWersja}) — odśwież i spróbuj ponownie.");
        }

        var wynik = Ustaw(nazwa, tresc, wersjaSchematu, teraz);
        return wynik.IsFailure ? wynik.Error : Migawka(wersjaId, autor, teraz, "zmiana");
    }

    /// <summary>Przywraca treść z wersji historycznej jako nową wersję (historia nie jest nadpisywana).</summary>
    public Result<UkladInterfejsuWersja> Przywroc(UkladInterfejsuWersjaId wersjaId, UkladInterfejsuWersja zrodlo, Guid? autor, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(zrodlo);
        if (zrodlo.UkladId != Id)
        {
            return Error.NotFound("uklady.wersja_nie_istnieje", "Wersja układu nie istnieje.");
        }

        var wynik = Ustaw(zrodlo.Nazwa, zrodlo.Tresc, zrodlo.WersjaSchematu, teraz);
        return wynik.IsFailure ? wynik.Error : Migawka(wersjaId, autor, teraz, $"przywrócenie wersji {zrodlo.Numer}");
    }

    public void UstawAktywnosc(bool aktywny)
    {
        if (Aktywny == aktywny)
        {
            return;
        }

        Aktywny = aktywny;
        Raise(new UkladInterfejsuZmieniony(TenantId.Value, Id.Value, Wersja));
    }

    public void OznaczUsuniety() => Raise(new UkladInterfejsuZmieniony(TenantId.Value, Id.Value, Wersja));

    private Result Ustaw(string nazwa, string tresc, int wersjaSchematu, DateTimeOffset teraz)
    {
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > ReguliUkladow.MaksNazwa || nazwa.Any(char.IsControl) || nazwa.AsSpan().ContainsAny('<', '>'))
        {
            return Error.Validation("uklady.nazwa", $"Nazwa układu: 1–{ReguliUkladow.MaksNazwa} znaków, bez znaków sterujących i < >.");
        }

        if (string.IsNullOrWhiteSpace(tresc) || tresc.Length > ReguliUkladow.MaksRozmiarJson)
        {
            return Error.Validation("uklady.rozmiar", $"Treść układu: do {ReguliUkladow.MaksRozmiarJson / 1024} KB.");
        }

        if (wersjaSchematu is < 1 or > ReguliUkladow.AktualnaWersjaSchematu)
        {
            return Error.Validation("uklady.schemat", "Nieobsługiwana wersja schematu układu.");
        }

        Nazwa = nazwa.Trim();
        Tresc = tresc;
        WersjaSchematu = wersjaSchematu;
        Wersja++;
        ZmienionoO = teraz;
        Raise(new UkladInterfejsuZmieniony(TenantId.Value, Id.Value, Wersja));
        return Result.Success();
    }

    private UkladInterfejsuWersja Migawka(UkladInterfejsuWersjaId wersjaId, Guid? autor, DateTimeOffset teraz, string powod) =>
        UkladInterfejsuWersja.Z(wersjaId, this, autor, teraz, powod);
}

/// <summary>Niezmienna migawka układu (historia wersji, przywracanie).</summary>
public sealed class UkladInterfejsuWersja : Entity<UkladInterfejsuWersjaId>, ITenantOwned
{
    private UkladInterfejsuWersja()
        : base(new UkladInterfejsuWersjaId(Guid.AllBitsSet))
    {
    }

    private UkladInterfejsuWersja(UkladInterfejsuWersjaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public UkladInterfejsuId UkladId { get; private set; }

    /// <summary>Właściciel układu (kopia; <c>null</c> = firma) — pozwala filtrować historię osobistą przy restore kopii zapasowej.</summary>
    public Guid? UzytkownikId { get; private set; }

    public int Numer { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string Tresc { get; private set; } = "{}";

    public int WersjaSchematu { get; private set; }

    public Guid? Autor { get; private set; }

    public string Powod { get; private set; } = string.Empty;

    public DateTimeOffset UtworzonoO { get; private set; }

    internal static UkladInterfejsuWersja Z(UkladInterfejsuWersjaId id, UkladInterfejsu u, Guid? autor, DateTimeOffset teraz, string powod) => new(id)
    {
        TenantId = u.TenantId,
        UkladId = u.Id,
        UzytkownikId = u.UzytkownikId,
        Numer = u.Wersja,
        Nazwa = u.Nazwa,
        Tresc = u.Tresc,
        WersjaSchematu = u.WersjaSchematu,
        Autor = autor,
        Powod = powod,
        UtworzonoO = teraz,
    };
}
