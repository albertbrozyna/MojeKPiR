using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Akcje;

public readonly record struct DostosowanieAkcjiId(Guid Value) : IStronglyTypedId;

public readonly record struct AkcjaWlasnaId(Guid Value) : IStronglyTypedId;

[EventContract("akcje.customization-changed", 1)]
public sealed record DostosowanieAkcjiZmienione(Guid TenantId, Guid DostosowanieId) : IDomainEvent;

[EventContract("akcje.custom-changed", 1)]
public sealed record AkcjaWlasnaZmieniona(Guid TenantId, Guid AkcjaId) : IDomainEvent;

/// <summary>Żądanie uruchomienia akcji własnej; obsługuje je handler danego typu (np. webhook) przez outbox.</summary>
[EventContract("akcje.custom-invoked", 1)]
public sealed record AkcjaWlasnaUruchomiona(Guid TenantId, Guid AkcjaId, Guid WywolanieId, string TypZasobu, string? ZasobId, Guid? UzytkownikId, long KiedyUnixMs) : IDomainEvent;

/// <summary>Dozwolone wartości i ograniczenia pól dostosowania akcji (wspólne dla dostosowań i akcji własnych).</summary>
public static partial class ReguliAkcji
{
    public const int MaksEtykieta = 80;
    public const int MaksGrupa = 64;
    public const int MaksPotwierdzenie = 300;
    public const int MaksKod = 64;

    /// <summary>Style przycisku (mapowane po stronie UI na wygląd); lista zamknięta, by nie wstrzykiwać dowolnych klas CSS.</summary>
    public static readonly IReadOnlySet<string> Style = new HashSet<string>(["default", "primary", "secondary", "success", "warning", "danger"], StringComparer.Ordinal);

    public static bool PoprawnyKodZasobu(string? s) => s is not null && KodRegex().IsMatch(s);

    public static bool PoprawnyKodAkcji(string? s) => s is not null && KodRegex().IsMatch(s);

    public static bool PoprawnaIkona(string? s) => s is not null && IkonaRegex().IsMatch(s);

    public static bool PoprawnySkrot(string? s) => s is not null && SkrotRegex().IsMatch(s);

    [GeneratedRegex("^[a-z0-9][a-z0-9._:-]{0,63}$")]
    private static partial Regex KodRegex();

    [GeneratedRegex("^[a-z0-9_]{1,48}$")]
    private static partial Regex IkonaRegex();

    [GeneratedRegex("^((Ctrl|Alt|Shift)\\+){0,3}[A-Z0-9]$")]
    private static partial Regex SkrotRegex();
}

/// <summary>Dane dostosowania pojedynczej akcji; <c>null</c> = bez zmiany wartości domyślnej.</summary>
public sealed record DaneDostosowania(
    bool Ukryta, string? Etykieta, int? Kolejnosc, string? Grupa, string? Ikona, string? Potwierdzenie, string? Skrot, string? Styl);

/// <summary>
/// Dostosowanie akcji (przycisku) dla pary (typ zasobu, kod akcji): firmy (<see cref="UzytkownikId"/> = <c>null</c>) albo jednego użytkownika.
/// Dostosowanie zmienia wyłącznie prezentację; nie nadaje uprawnień (stosowane po filtrowaniu uprawnień i stanu).
/// </summary>
public sealed class DostosowanieAkcji : AggregateRoot<DostosowanieAkcjiId>, ITenantOwned
{
    private DostosowanieAkcji()
        : base(new DostosowanieAkcjiId(Guid.AllBitsSet))
    {
    }

    private DostosowanieAkcji(DostosowanieAkcjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Właściciel dostosowania osobistego; <c>null</c> = dostosowanie całej firmy.</summary>
    public Guid? UzytkownikId { get; private set; }

    public string TypZasobu { get; private set; } = string.Empty;

    public string KodAkcji { get; private set; } = string.Empty;

    public bool Ukryta { get; private set; }

    public string? Etykieta { get; private set; }

    public int? Kolejnosc { get; private set; }

    public string? Grupa { get; private set; }

    public string? Ikona { get; private set; }

    public string? Potwierdzenie { get; private set; }

    public string? Skrot { get; private set; }

    public string? Styl { get; private set; }

    public static Result<DostosowanieAkcji> Utworz(DostosowanieAkcjiId id, TenantId tenantId, Guid? uzytkownikId, string typZasobu, string kodAkcji, DaneDostosowania dane)
    {
        if (!ReguliAkcji.PoprawnyKodZasobu(typZasobu))
        {
            return Error.Validation("akcje.typ_zasobu", "Typ zasobu: małe litery, cyfry i . _ : - (do 64 znaków).");
        }

        if (!ReguliAkcji.PoprawnyKodAkcji(kodAkcji))
        {
            return Error.Validation("akcje.kod_akcji", "Kod akcji: małe litery, cyfry i . _ : - (do 64 znaków).");
        }

        var d = new DostosowanieAkcji(id) { TenantId = tenantId, UzytkownikId = uzytkownikId, TypZasobu = typZasobu, KodAkcji = kodAkcji };
        var wynik = d.Ustaw(dane);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        d.Raise(new DostosowanieAkcjiZmienione(tenantId.Value, id.Value));
        return d;
    }

    public Result Zmien(DaneDostosowania dane)
    {
        var wynik = Ustaw(dane);
        if (wynik.IsSuccess)
        {
            Raise(new DostosowanieAkcjiZmienione(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    /// <summary>Oznacza usunięcie (zdarzenie dla konsumentów).</summary>
    public void OznaczUsuniete() => Raise(new DostosowanieAkcjiZmienione(TenantId.Value, Id.Value));

    internal static Result Waliduj(DaneDostosowania d)
    {
        var bledy = new Dictionary<string, string[]>();
        if (d.Etykieta is { } e && (string.IsNullOrWhiteSpace(e) || e.Length > ReguliAkcji.MaksEtykieta))
        {
            bledy["etykieta"] = [$"Etykieta: 1–{ReguliAkcji.MaksEtykieta} znaków."];
        }

        if (d.Kolejnosc is { } k && k is < -1000 or > 1000)
        {
            bledy["kolejnosc"] = ["Kolejność: -1000…1000."];
        }

        if (d.Grupa is { } g && (string.IsNullOrWhiteSpace(g) || g.Length > ReguliAkcji.MaksGrupa))
        {
            bledy["grupa"] = [$"Grupa: 1–{ReguliAkcji.MaksGrupa} znaków."];
        }

        if (d.Ikona is { } i && !ReguliAkcji.PoprawnaIkona(i))
        {
            bledy["ikona"] = ["Ikona: nazwa [a-z0-9_] (do 48 znaków)."];
        }

        if (d.Potwierdzenie is { } p && (string.IsNullOrWhiteSpace(p) || p.Length > ReguliAkcji.MaksPotwierdzenie))
        {
            bledy["potwierdzenie"] = [$"Tekst potwierdzenia: 1–{ReguliAkcji.MaksPotwierdzenie} znaków."];
        }

        if (d.Skrot is { } s && !ReguliAkcji.PoprawnySkrot(s))
        {
            bledy["skrot"] = ["Skrót: np. Ctrl+Shift+K (modyfikatory Ctrl/Alt/Shift + jeden znak A-Z lub 0-9)."];
        }

        if (d.Styl is { } st && !ReguliAkcji.Style.Contains(st))
        {
            bledy["styl"] = [$"Styl: {string.Join(", ", ReguliAkcji.Style.Order(StringComparer.Ordinal))}."];
        }

        return bledy.Count == 0 ? Result.Success() : Error.Validation("akcje.dostosowanie_niepoprawne", "Niepoprawne dane dostosowania.", bledy);
    }

    private Result Ustaw(DaneDostosowania d)
    {
        var wynik = Waliduj(d);
        if (wynik.IsFailure)
        {
            return wynik;
        }

        Ukryta = d.Ukryta;
        Etykieta = d.Etykieta?.Trim();
        Kolejnosc = d.Kolejnosc;
        Grupa = d.Grupa?.Trim();
        Ikona = d.Ikona;
        Potwierdzenie = d.Potwierdzenie?.Trim();
        Skrot = d.Skrot;
        Styl = d.Styl;
        return Result.Success();
    }
}

/// <summary>
/// Akcja własna firmy zdefiniowana konfiguracją: po uruchomieniu wywołuje handler danego typu (np. <c>webhook</c>) asynchronicznie przez outbox.
/// Konfiguracja jest jawnym JSON-em (np. URL); sekret podpisu jest zaszyfrowany (envelope encryption) i nigdy nie wraca w odczycie.
/// </summary>
public sealed class AkcjaWlasna : AggregateRoot<AkcjaWlasnaId>, ITenantOwned
{
    public const string PrefiksKodu = "wlasna.";

    private AkcjaWlasna()
        : base(new AkcjaWlasnaId(Guid.AllBitsSet))
    {
    }

    private AkcjaWlasna(AkcjaWlasnaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string TypZasobu { get; private set; } = string.Empty;

    /// <summary>Kod akcji w katalogu (<c>wlasna.xxx</c>) — nie koliduje z akcjami wbudowanymi.</summary>
    public string Kod { get; private set; } = string.Empty;

    public string Etykieta { get; private set; } = string.Empty;

    /// <summary>Kod typu handlera z rejestru (<c>webhook</c> lub typ z pluginu).</summary>
    public string TypHandlera { get; private set; } = string.Empty;

    /// <summary>Konfiguracja handlera jako JSON (dla webhooka: adres URL).</summary>
    public string Konfiguracja { get; private set; } = "{}";

    [Wrazliwe]
    public string? SekretZaszyfrowany { get; private set; }

    public bool Wlaczona { get; private set; } = true;

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<AkcjaWlasna> Utworz(
        AkcjaWlasnaId id, TenantId tenantId, string typZasobu, string kod, string etykieta, string typHandlera, string konfiguracja, string? sekretZaszyfrowany, DateTimeOffset teraz)
    {
        var a = new AkcjaWlasna(id) { TenantId = tenantId, SekretZaszyfrowany = sekretZaszyfrowany, UtworzonoO = teraz };
        var wynik = a.Ustaw(typZasobu, kod, etykieta, typHandlera, konfiguracja);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        a.Raise(new AkcjaWlasnaZmieniona(tenantId.Value, id.Value));
        return a;
    }

    public Result Zmien(string typZasobu, string etykieta, string typHandlera, string konfiguracja, bool wlaczona)
    {
        var wynik = Ustaw(typZasobu, Kod, etykieta, typHandlera, konfiguracja);
        if (wynik.IsFailure)
        {
            return wynik;
        }

        Wlaczona = wlaczona;
        Raise(new AkcjaWlasnaZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public void PodmienSekret(string sekretZaszyfrowany) => SekretZaszyfrowany = sekretZaszyfrowany;

    public void OznaczUsunieta() => Raise(new AkcjaWlasnaZmieniona(TenantId.Value, Id.Value));

    /// <summary>Rejestruje uruchomienie (zdarzenie trafia do outboxa i jest obsłużone asynchronicznie).</summary>
    public Result Uruchom(Guid wywolanieId, string? zasobId, Guid? uzytkownikId, DateTimeOffset teraz)
    {
        if (!Wlaczona)
        {
            return Error.BusinessRule("akcje.wlasna_wylaczona", "Akcja własna jest wyłączona.");
        }

        Raise(new AkcjaWlasnaUruchomiona(TenantId.Value, Id.Value, wywolanieId, TypZasobu, zasobId, uzytkownikId, teraz.ToUnixTimeMilliseconds()));
        return Result.Success();
    }

    private Result Ustaw(string typZasobu, string kod, string etykieta, string typHandlera, string konfiguracja)
    {
        if (!ReguliAkcji.PoprawnyKodZasobu(typZasobu))
        {
            return Error.Validation("akcje.typ_zasobu", "Typ zasobu: małe litery, cyfry i . _ : - (do 64 znaków).");
        }

        if (!kod.StartsWith(PrefiksKodu, StringComparison.Ordinal) || !ReguliAkcji.PoprawnyKodAkcji(kod))
        {
            return Error.Validation("akcje.kod_wlasnej", $"Kod akcji własnej musi zaczynać się od „{PrefiksKodu}” (małe litery, cyfry, . _ : -).");
        }

        if (string.IsNullOrWhiteSpace(etykieta) || etykieta.Length > ReguliAkcji.MaksEtykieta)
        {
            return Error.Validation("akcje.etykieta", $"Etykieta: 1–{ReguliAkcji.MaksEtykieta} znaków.");
        }

        if (!ReguliAkcji.PoprawnyKodAkcji(typHandlera))
        {
            return Error.Validation("akcje.typ_handlera", "Niepoprawny typ handlera.");
        }

        if (konfiguracja.Length > 2000)
        {
            return Error.Validation("akcje.konfiguracja", "Konfiguracja: do 2000 znaków.");
        }

        TypZasobu = typZasobu;
        Kod = kod;
        Etykieta = etykieta.Trim();
        TypHandlera = typHandlera;
        Konfiguracja = konfiguracja;
        return Result.Success();
    }
}
