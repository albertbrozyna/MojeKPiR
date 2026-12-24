using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Ksef;

public readonly record struct FakturaOfflineId(Guid Value) : IStronglyTypedId;

[EventContract("ksef.offline_invoice_issued", 1)]
public sealed record FakturaWystawionaOffline(Guid TenantId, Guid FakturaOfflineId, Guid FakturaId, string Srodowisko, string Tryb, DateOnly DataWystawienia) : IDomainEvent;

/// <summary>Minął termin dosłania, a faktury nie ma w KSeF.</summary>
[EventContract("ksef.offline_invoice_overdue", 1)]
public sealed record FakturaOfflinePrzeterminowana(Guid TenantId, Guid FakturaOfflineId, Guid FakturaId, string Srodowisko, DateOnly Termin) : IDomainEvent;

[EventContract("ksef.offline_technical_correction", 1)]
public sealed record KorektaTechnicznaZlecona(Guid TenantId, Guid FakturaOfflineId, Guid FakturaId, Guid WysylkaId) : IDomainEvent;

public enum TrybOfflineKsef
{
    /// <summary>Z wyboru podatnika — art. 106nda ustawy o VAT.</summary>
    Offline24 = 1,

    /// <summary>Niedostępność KSeF — art. 106nh.</summary>
    Niedostepnosc = 2,

    /// <summary>Tryb awaryjny — art. 106nf.</summary>
    Awaria = 3,
}

public enum StatusFakturyOffline
{
    /// <summary>Wystawiona, jeszcze nieprzesłana do KSeF.</summary>
    Wystawiona = 1,

    /// <summary>Przesłana (albo przesyłana) — czeka na numer.</summary>
    Oczekuje = 2,
    Przyjeta = 3,

    /// <summary>KSeF odrzucił plik — potrzebna korekta techniczna albo ponowne dosłanie.</summary>
    Odrzucona = 4,

    /// <summary>Minął termin, a faktury nie przesłano.</summary>
    Przeterminowana = 5,

    /// <summary>Ogłoszono awarię całkowitą — obowiązek dosłania ustał.</summary>
    Zwolniona = 6,
}

/// <summary>Liczby dni roboczych na dosłanie faktury — z reguły podatkowej.</summary>
public sealed record DniDoslania(int Offline24, int Niedostepnosc, int Awaria);

/// <summary>Termin dosłania; <c>null</c> — jeszcze nie biegnie, bo zdarzenie trwa.</summary>
public sealed record WynikTerminuDoslania(DateOnly? Termin, bool Zwolniona);

/// <summary>
/// Termin dosłania faktury offline (art. 106nda ust. 2, 106nf ust. 4, 5 i 7, 106nh ust. 2 i 3, 106nha ustawy o VAT; <c>tryby-offline.md</c>). Awaria ogłoszona przed upływem
/// terminu liczy go od nowa, od dnia jej zakończenia. Awaria całkowita znosi obowiązek. Awaria, która zaczęła i skończyła się w dniu wystawienia, niczego nie wydłuża —
/// program nie zna godzin, więc zostawia termin krótszy.
/// </summary>
public static class TerminDoslania
{
    public static WynikTerminuDoslania Policz(
        TrybOfflineKsef tryb, DateOnly dataWystawienia, KomunikatKsef? podstawa, IEnumerable<KomunikatKsef> komunikaty, DniDoslania dni, Func<DateOnly, bool> czyWolny)
    {
        ArgumentNullException.ThrowIfNull(komunikaty);
        ArgumentNullException.ThrowIfNull(dni);
        if (tryb != TrybOfflineKsef.Offline24 && podstawa is null)
        {
            throw new ArgumentException("Tryb wymaga komunikatu.", nameof(podstawa));
        }

        var odniesienie = tryb == TrybOfflineKsef.Offline24 ? dataWystawienia : podstawa!.Do;
        DateOnly? termin = odniesienie is { } o
            ? DzienRoboczy.Dodaj(o, tryb switch { TrybOfflineKsef.Offline24 => dni.Offline24, TrybOfflineKsef.Niedostepnosc => dni.Niedostepnosc, _ => dni.Awaria }, czyWolny)
            : null;
        var wazne = komunikaty.Where(k => !k.Uniewazniony).ToList();
        foreach (var awaria in wazne.Where(k => k.Rodzaj == RodzajKomunikatuKsef.Awaria && k.Id != podstawa?.Id).OrderBy(k => k.Od).ThenBy(k => k.Do ?? DateOnly.MaxValue))
        {
            // Bez terminu (trwa niedostępność albo awaria) kolejne zdarzenie nic nie zmienia, dopóki poprzednie się nie skończy.
            if (termin is not { } t || awaria.Od > t)
            {
                break;
            }

            if (awaria.Do is not { } koniec)
            {
                (odniesienie, termin) = (null, null);
            }
            else if (koniec > odniesienie)
            {
                (odniesienie, termin) = (koniec, DzienRoboczy.Dodaj(koniec, dni.Awaria, czyWolny));
            }
        }

        var zwolniona = wazne.Exists(k => k.Rodzaj == RodzajKomunikatuKsef.AwariaCalkowita && k.Od >= dataWystawienia && (termin is not { } t || k.Od <= t));
        return new WynikTerminuDoslania(zwolniona ? null : termin, zwolniona);
    }
}

/// <summary>Dane wystawienia faktury offline.</summary>
public sealed record WystawienieOffline(TrybOfflineKsef Tryb, KomunikatKsefId? KomunikatId, string Uzasadnienie, string AdresCertyfikatu, Guid? WystawilKto);

/// <summary>
/// Faktura wystawiona w trybie offline (ADR-099): tryb z podstawą, KOD II i termin dosłania. Treść pliku i przesyłanie należą do <see cref="WysylkaKsef"/> — tu jest tylko
/// obowiązek i jego stan. Wystawienie jest zleceniem dosłania.
/// </summary>
public sealed class FakturaOffline : AggregateRoot<FakturaOfflineId>, ITenantOwned
{
    public const int MaksUzasadnienia = 500;
    public const int MaksAdresu = 1024;

    /// <summary>Odrzucenie z powodu uprawnień albo zgody na załączniki — korekta techniczna ich nie dotyczy (<c>korekta-techniczna.md</c>); po nadaniu uprawnień dosyła się ten sam plik.</summary>
    private static readonly int[] KodyUprawnien = [410, 415];

    /// <summary>KSeF nie przyjmie korekty technicznej: ma już inną albo pierwotny plik został przyjęty (21166, 21167).</summary>
    private static readonly int[] KodyBezKorekty = [21166, 21167];

    private FakturaOffline()
        : base(new FakturaOfflineId(Guid.AllBitsSet))
    {
    }

    private FakturaOffline(FakturaOfflineId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid FakturaId { get; private set; }

    /// <summary>Bieżąca wysyłka; po odrzuceniu zastępuje ją następna.</summary>
    public WysylkaKsefId WysylkaId { get; private set; }

    public string NumerFaktury { get; private set; } = string.Empty;

    public DateOnly DataWystawienia { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    public TrybOfflineKsef Tryb { get; private set; }

    public KomunikatKsefId? KomunikatId { get; private set; }

    public string Uzasadnienie { get; private set; } = string.Empty;

    /// <summary>Skrót pliku, który dostał nabywca; na niego wskazuje korekta techniczna.</summary>
    public string SkrotPierwotny { get; private set; } = string.Empty;

    /// <summary>KOD II: podpisany adres weryfikacji certyfikatu wystawcy.</summary>
    public string AdresCertyfikatu { get; private set; } = string.Empty;

    public StatusFakturyOffline Status { get; private set; }

    public DateOnly? Termin { get; private set; }

    public bool PoTerminie { get; private set; }

    public Guid? WystawilKto { get; private set; }

    public DateTimeOffset WystawionoO { get; private set; }

    public static FakturaOffline Wystaw(FakturaOfflineId id, WysylkaKsef wysylka, WystawienieOffline w, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(wysylka);
        ArgumentNullException.ThrowIfNull(w);
        if (!wysylka.ZadeklarowanaOffline)
        {
            throw new InvalidOperationException("Wysyłka nie jest oznaczona jako offline.");
        }

        var f = new FakturaOffline(id)
        {
            TenantId = wysylka.TenantId, FakturaId = wysylka.FakturaId, WysylkaId = wysylka.Id, NumerFaktury = wysylka.NumerFaktury, DataWystawienia = wysylka.DataWystawienia,
            Srodowisko = wysylka.Srodowisko, Tryb = w.Tryb, KomunikatId = w.KomunikatId, Uzasadnienie = w.Uzasadnienie.Trim(), SkrotPierwotny = wysylka.Skrot,
            AdresCertyfikatu = w.AdresCertyfikatu, Status = StatusFakturyOffline.Wystawiona, WystawilKto = w.WystawilKto, WystawionoO = teraz,
        };
        f.Raise(new FakturaWystawionaOffline(f.TenantId.Value, id.Value, f.FakturaId, f.Srodowisko.ToString(), f.Tryb.ToString(), f.DataWystawienia));
        return f;
    }

    /// <summary>Odrzucenie, które usuwa korekta techniczna (nowy plik o tej samej treści).</summary>
    public static bool DoKorektyTechnicznej(WysylkaKsef wysylka) =>
        wysylka is { Status: StatusWysylkiKsef.Odrzucona } && (wysylka.KodBledu is not { } kod || (!KodyUprawnien.Contains(kod) && !KodyBezKorekty.Contains(kod)));

    /// <summary>Odrzucenie, po którym — już z uprawnieniami — dosyła się ten sam plik.</summary>
    public static bool DoPonownegoDoslania(WysylkaKsef wysylka) =>
        wysylka is { Status: StatusWysylkiKsef.Odrzucona, KodBledu: { } kod } && KodyUprawnien.Contains(kod);

    /// <summary>Podpina wysyłkę, która zastępuje odrzuconą.</summary>
    public void ZastapWysylke(WysylkaKsef odrzucona, WysylkaKsef nowa, string adresCertyfikatu)
    {
        ArgumentNullException.ThrowIfNull(odrzucona);
        ArgumentNullException.ThrowIfNull(nowa);
        if (odrzucona.Id != WysylkaId || odrzucona.Status != StatusWysylkiKsef.Odrzucona || !nowa.ZadeklarowanaOffline || nowa.FakturaId != FakturaId || nowa.Srodowisko != Srodowisko)
        {
            throw new InvalidOperationException("Zastąpić można tylko odrzuconą wysyłkę tej faktury.");
        }

        (WysylkaId, AdresCertyfikatu) = (nowa.Id, adresCertyfikatu);
        if (nowa.SkrotKorygowanej is not null)
        {
            Raise(new KorektaTechnicznaZlecona(TenantId.Value, Id.Value, FakturaId, nowa.Id.Value));
        }
    }

    /// <summary>Przelicza stan z wysyłki i terminu; <paramref name="dzienPrzeslania"/> — dzień (czas polski) odebrania pliku przez KSeF.</summary>
    public void Odswiez(WysylkaKsef wysylka, WynikTerminuDoslania termin, DateOnly? dzienPrzeslania, DateOnly dzis)
    {
        ArgumentNullException.ThrowIfNull(wysylka);
        ArgumentNullException.ThrowIfNull(termin);
        if (wysylka.Id != WysylkaId)
        {
            throw new InvalidOperationException("To nie jest bieżąca wysyłka tej faktury.");
        }

        if (Status == StatusFakturyOffline.Przyjeta)
        {
            return;
        }

        var wKsef = wysylka.Status is StatusWysylkiKsef.Przyjeta or StatusWysylkiKsef.Przetwarzana or StatusWysylkiKsef.Przesylana;
        if (termin.Zwolniona && !wKsef)
        {
            (Status, Termin, PoTerminie) = (StatusFakturyOffline.Zwolniona, null, false);
            return;
        }

        var poprzedni = Status;
        Termin = termin.Termin;
        PoTerminie = Termin is { } t && (wKsef ? dzienPrzeslania ?? dzis : dzis) > t;
        Status = wysylka.Status switch
        {
            StatusWysylkiKsef.Przyjeta => StatusFakturyOffline.Przyjeta,
            StatusWysylkiKsef.Przetwarzana or StatusWysylkiKsef.Przesylana => StatusFakturyOffline.Oczekuje,
            _ when PoTerminie => StatusFakturyOffline.Przeterminowana,
            StatusWysylkiKsef.Odrzucona => StatusFakturyOffline.Odrzucona,
            _ => StatusFakturyOffline.Wystawiona,
        };
        if (Status == StatusFakturyOffline.Przeterminowana && poprzedni != Status)
        {
            Raise(new FakturaOfflinePrzeterminowana(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString(), Termin!.Value));
        }
    }
}
