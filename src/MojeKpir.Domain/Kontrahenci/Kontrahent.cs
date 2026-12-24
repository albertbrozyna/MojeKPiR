using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using NipVo = MojeKpir.Domain.SharedKernel.Identyfikatory.Nip;
using NumerVatUeVo = MojeKpir.Domain.SharedKernel.Identyfikatory.NumerVatUe;

namespace MojeKpir.Domain.Kontrahenci;

public readonly record struct KontrahentId(Guid Value) : IStronglyTypedId;

public readonly record struct RachunekKontrahentaId(Guid Value) : IStronglyTypedId;

[EventContract("kontrahenci.created", 1)]
public sealed record KontrahentUtworzony(Guid TenantId, Guid KontrahentId) : IDomainEvent;

[EventContract("kontrahenci.changed", 1)]
public sealed record KontrahentZmieniony(Guid TenantId, Guid KontrahentId) : IDomainEvent;

[EventContract("kontrahenci.archived", 1)]
public sealed record KontrahentZarchiwizowany(Guid TenantId, Guid KontrahentId) : IDomainEvent;

[EventContract("kontrahenci.account-added", 1)]
public sealed record RachunekKontrahentaDodany(Guid TenantId, Guid KontrahentId, Guid RachunekId) : IDomainEvent;

[EventContract("kontrahenci.account-removed", 1)]
public sealed record RachunekKontrahentaUsuniety(Guid TenantId, Guid KontrahentId, Guid RachunekId) : IDomainEvent;

public enum RodzajKontrahenta
{
    Firma = 1,
    OsobaFizycznaNieprowadzacaDzialalnosci = 2,
    PodmiotZagraniczny = 3,
    JednostkaPubliczna = 4,
}

/// <summary>Wariant identyfikatora kontrahenta (kolumna KPiR „identyfikator”, FA(3)/JPK).</summary>
public enum RodzajIdentyfikatora
{
    Brak = 0,
    Nip = 1,
    NumerVatUe = 2,
    Zagraniczny = 3,
}

public sealed record DaneKontrahenta(
    RodzajKontrahenta Rodzaj, RodzajIdentyfikatora RodzajIdentyfikatora, string? Identyfikator, string? KrajIdentyfikatora,
    string Nazwa, Adres? Adres, string Kraj, string? Email, string? Telefon, bool Dostawca, bool Odbiorca,
    int? DomyslnyTerminPlatnosciDni, string? Notatki);

/// <summary>Kontrahent. Archiwizacja zamiast usunięcia (dane potrzebne do dokumentów i retencji); osoba fizyczna = dane osobowe (RODO, 13b).</summary>
public sealed class Kontrahent : AggregateRoot<KontrahentId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnyTermin = 365;

    private Kontrahent()
        : base(new KontrahentId(Guid.AllBitsSet))
    {
    }

    private Kontrahent(KontrahentId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RodzajKontrahenta Rodzaj { get; private set; }

    public RodzajIdentyfikatora RodzajIdentyfikatora { get; private set; }

    /// <summary>Znormalizowana wartość identyfikatora (NIP bez separatorów, numer VAT UE, identyfikator zagraniczny).</summary>
    public string? Identyfikator { get; private set; }

    public string? KrajIdentyfikatora { get; private set; }

    /// <summary>NIP w kolumnie jawnej (identyfikator publiczny firm) dla unikalności aktywnych kontrahentów; <c>null</c> dla innych wariantów.</summary>
    public string? Nip => RodzajIdentyfikatora == RodzajIdentyfikatora.Nip ? Identyfikator : null;

    public string Nazwa { get; private set; } = string.Empty;

    public Adres? Adres { get; private set; }

    public string Kraj { get; private set; } = "PL";

    public string? Email { get; private set; }

    public string? Telefon { get; private set; }

    public bool Dostawca { get; private set; }

    public bool Odbiorca { get; private set; }

    public int? DomyslnyTerminPlatnosciDni { get; private set; }

    public string? Notatki { get; private set; }

    public bool Zarchiwizowany { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<Kontrahent> Utworz(KontrahentId id, TenantId tenantId, DaneKontrahenta dane, DateTimeOffset teraz)
    {
        var kontrahent = new Kontrahent(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = kontrahent.Ustaw(dane);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        kontrahent.Raise(new KontrahentUtworzony(tenantId.Value, id.Value));
        return kontrahent;
    }

    public Result Zmien(DaneKontrahenta dane)
    {
        if (Zarchiwizowany)
        {
            return Error.BusinessRule("kontrahent.zarchiwizowany", "Kontrahent jest zarchiwizowany — najpierw go przywróć.").WithKey("kontrahent.zarchiwizowany.edycja");
        }

        var wynik = Ustaw(dane);
        if (wynik.IsSuccess)
        {
            Raise(new KontrahentZmieniony(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public Result Archiwizuj()
    {
        if (Zarchiwizowany)
        {
            return Error.BusinessRule("kontrahent.zarchiwizowany", "Kontrahent jest już zarchiwizowany.");
        }

        Zarchiwizowany = true;
        Raise(new KontrahentZarchiwizowany(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result Przywroc()
    {
        if (!Zarchiwizowany)
        {
            return Error.BusinessRule("kontrahent.aktywny", "Kontrahent nie jest zarchiwizowany.");
        }

        Zarchiwizowany = false;
        Raise(new KontrahentZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    private Result Ustaw(DaneKontrahenta d)
    {
        var bledy = new Dictionary<string, string[]>();
        var nazwa = d.Nazwa?.Trim();
        if (string.IsNullOrEmpty(nazwa) || nazwa.Length > MaksymalnaDlugoscNazwy)
        {
            bledy["nazwa"] = [$"Nazwa jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków."];
        }

        if (!Enum.IsDefined(d.Rodzaj))
        {
            bledy["rodzaj"] = ["Nieznany rodzaj kontrahenta."];
        }

        var kraj = SharedKernel.Adresy.KodKraju.Create(d.Kraj);
        if (kraj.IsFailure)
        {
            bledy["kraj"] = [kraj.Error.Message];
        }

        var (identyfikator, krajId, blad) = NormalizujIdentyfikator(d);
        if (blad is not null)
        {
            bledy["identyfikator"] = [blad];
        }

        if (d.DomyslnyTerminPlatnosciDni is < 0 or > MaksymalnyTermin)
        {
            bledy["domyslnyTerminPlatnosciDni"] = [$"Termin płatności: 0–{MaksymalnyTermin} dni."];
        }

        if (!d.Dostawca && !d.Odbiorca)
        {
            bledy["oznaczenia"] = ["Kontrahent musi być dostawcą lub odbiorcą (albo obydwoma)."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kontrahent.niepoprawny", "Dane kontrahenta są niepoprawne.", bledy);
        }

        Rodzaj = d.Rodzaj;
        RodzajIdentyfikatora = d.RodzajIdentyfikatora;
        Identyfikator = identyfikator;
        KrajIdentyfikatora = krajId;
        Nazwa = nazwa!;
        Adres = d.Adres;
        Kraj = kraj.Value.Value;
        Email = d.Email?.Trim();
        Telefon = d.Telefon?.Trim();
        Dostawca = d.Dostawca;
        Odbiorca = d.Odbiorca;
        DomyslnyTerminPlatnosciDni = d.DomyslnyTerminPlatnosciDni;
        Notatki = d.Notatki?.Trim();
        return Result.Success();
    }

    private static (string? Wartosc, string? Kraj, string? Blad) NormalizujIdentyfikator(DaneKontrahenta d)
    {
        switch (d.RodzajIdentyfikatora)
        {
            case RodzajIdentyfikatora.Nip:
                var nip = NipVo.Create(d.Identyfikator);
                return nip.IsFailure ? (null, null, nip.Error.Message) : (nip.Value.Value, "PL", null);
            case RodzajIdentyfikatora.NumerVatUe:
                var vat = NumerVatUeVo.Create(d.Identyfikator);
                return vat.IsFailure ? (null, null, vat.Error.Message) : (vat.Value.Value, vat.Value.Prefiks, null);
            case RodzajIdentyfikatora.Zagraniczny:
                var krajId = SharedKernel.Adresy.KodKraju.Create(d.KrajIdentyfikatora);
                var wartosc = d.Identyfikator?.Trim();
                if (krajId.IsFailure || string.IsNullOrEmpty(wartosc) || wartosc.Length > 40)
                {
                    return (null, null, "Identyfikator zagraniczny wymaga kraju i wartości (do 40 znaków).");
                }

                return (wartosc, krajId.Value.Value, null);
            case RodzajIdentyfikatora.Brak:
                // Brak identyfikatora dopuszczalny tylko dla osoby fizycznej nieprowadzącej działalności i jednostki publicznej.
                return d.Rodzaj is RodzajKontrahenta.Firma or RodzajKontrahenta.PodmiotZagraniczny
                    ? (null, null, "Ten rodzaj kontrahenta wymaga identyfikatora (NIP, numer VAT UE lub identyfikator zagraniczny).")
                    : (null, null, null);
            default:
                return (null, null, "Nieznany rodzaj identyfikatora.");
        }
    }
}

/// <summary>Rachunek bankowy kontrahenta; numer zaszyfrowany (envelope) + indeks ślepy.</summary>
public sealed class RachunekKontrahenta : AggregateRoot<RachunekKontrahentaId>, ITenantOwned
{
    public const int MaksymalnaLiczbaRachunkow = 20;

    private RachunekKontrahenta()
        : base(new RachunekKontrahentaId(Guid.AllBitsSet))
    {
    }

    private RachunekKontrahenta(RachunekKontrahentaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public KontrahentId KontrahentId { get; private set; }

    public string NumerZaszyfrowany { get; private set; } = string.Empty;

    public string NumerIndeks { get; private set; } = string.Empty;

    public string NumerMaskowany { get; private set; } = string.Empty;

    public string Waluta { get; private set; } = "PLN";

    /// <summary>Kiedy dodano numer. Numeru nie można zmienić, tylko dodać nowy, więc świeża data oznacza zmianę rachunku do zapłaty (ADR-098).</summary>
    public DateTimeOffset DodanoO { get; private set; }

    /// <summary>Wobec wykazu podatników VAT — wartości <see cref="StatusRachunku"/>.</summary>
    public string StatusWeryfikacji { get; private set; } = StatusRachunku.DoWeryfikacji;

    public DateOnly? OstatniaWeryfikacja { get; private set; }

    public static RachunekKontrahenta Utworz(
        RachunekKontrahentaId id, TenantId tenantId, KontrahentId kontrahentId, string numerZaszyfrowany, string numerIndeks, string numerMaskowany, string waluta,
        DateTimeOffset dodanoO)
    {
        var r = new RachunekKontrahenta(id)
        {
            TenantId = tenantId,
            KontrahentId = kontrahentId,
            NumerZaszyfrowany = numerZaszyfrowany,
            NumerIndeks = numerIndeks,
            NumerMaskowany = numerMaskowany,
            Waluta = waluta,
            DodanoO = dodanoO,
        };
        r.Raise(new RachunekKontrahentaDodany(tenantId.Value, kontrahentId.Value, id.Value));
        return r;
    }

    /// <summary>Zapisuje wynik sprawdzenia; wcześniejszy dzień nie nadpisuje późniejszego.</summary>
    public void UstawWeryfikacje(string status, DateOnly naDzien)
    {
        if (OstatniaWeryfikacja > naDzien)
        {
            return;
        }

        if (status == StatusRachunku.SpozaWykazu && StatusWeryfikacji != StatusRachunku.SpozaWykazu)
        {
            Raise(new RachunekSpozaBialejListyWykryty(TenantId.Value, KontrahentId.Value, Id.Value, naDzien));
        }

        StatusWeryfikacji = status;
        OstatniaWeryfikacja = naDzien;
    }

    public void OznaczUsuniety() => Raise(new RachunekKontrahentaUsuniety(TenantId.Value, KontrahentId.Value, Id.Value));

    public void PodmienSzyfrogram(string numerZaszyfrowany) => NumerZaszyfrowany = numerZaszyfrowany;
}
