using System.Security.Cryptography;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct WysylkaKsefId(Guid Value) : IStronglyTypedId;

public readonly record struct PlikKsefId(Guid Value) : IStronglyTypedId;

[EventContract("ksef.invoice_queued", 1)]
public sealed record WysylkaKsefZlecona(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko) : IDomainEvent;

[EventContract("ksef.invoice_sent", 1)]
public sealed record FakturaWyslanaDoKsef(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko) : IDomainEvent;

/// <summary>Nadano numer KSeF; skutek prawny ma tylko środowisko <see cref="SrodowiskoKsef.Produkcja"/>.</summary>
[EventContract("ksef.invoice_accepted", 1)]
public sealed record FakturaPrzyjetaPrzezKsef(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko, string NumerKsef) : IDomainEvent;

[EventContract("ksef.invoice_rejected", 1)]
public sealed record FakturaOdrzuconaPrzezKsef(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko, int? Kod) : IDomainEvent;

[EventContract("ksef.upo_stored", 1)]
public sealed record UpoPobrane(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko) : IDomainEvent;

[EventContract("ksef.invoice_dead_lettered", 1)]
public sealed record WysylkaKsefWstrzymana(Guid TenantId, Guid WysylkaId, Guid FakturaId, string Srodowisko) : IDomainEvent;

public enum StatusWysylkiKsef
{
    Oczekuje = 1,

    /// <summary>
    /// Program rozpoczął przesyłanie i nie ma potwierdzenia odbioru. Zapisywany <b>przed</b> żądaniem do KSeF — po awarii w tym stanie najpierw sprawdzamy sesję,
    /// nigdy nie wysyłamy ponownie w ciemno.
    /// </summary>
    Przesylana = 2,

    /// <summary>KSeF odebrał plik i nadał mu numer referencyjny.</summary>
    Przetwarzana = 3,
    Przyjeta = 4,
    Odrzucona = 5,

    /// <summary>Wyczerpano próby (dead-letter) — czeka na decyzję człowieka.</summary>
    Wstrzymana = 6,
}

public enum RodzajPlikuKsef
{
    Faktura = 1,
    Upo = 2,
}

/// <summary>Archiwalny plik wysyłki: dokładnie te bajty, które przesłano do KSeF, albo UPO otrzymane z KSeF. Niezmienny (także w bazie).</summary>
public sealed class PlikKsef : Entity<PlikKsefId>, ITenantOwned
{
    private PlikKsef()
        : base(new PlikKsefId(Guid.AllBitsSet))
    {
    }

    public PlikKsef(PlikKsefId id, TenantId tenantId, WysylkaKsefId wysylkaId, RodzajPlikuKsef rodzaj, byte[] tresc, DateTimeOffset teraz)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        (TenantId, WysylkaId, Rodzaj, Tresc, UtworzonoO) = (tenantId, wysylkaId, rodzaj, tresc, teraz);
        Skrot = SkrotPliku(tresc);
    }

    public TenantId TenantId { get; private set; }

    public WysylkaKsefId WysylkaId { get; private set; }

    public RodzajPlikuKsef Rodzaj { get; private set; }

    /// <summary>SHA-256 treści w Base64 — w tej postaci używa go KSeF.</summary>
    public string Skrot { get; private set; } = string.Empty;

    public byte[] Tresc { get; private set; } = [];

    public DateTimeOffset UtworzonoO { get; private set; }

    public static string SkrotPliku(byte[] tresc) => Convert.ToBase64String(SHA256.HashData(tresc));
}

/// <summary>Struktura pliku podawana przy otwarciu sesji (<c>formCode</c>).</summary>
public sealed record FormularzKsef(string KodSystemowy, string WersjaSchemy, string Kod);

/// <summary>
/// Dane zlecenia wysyłki — migawka z faktury. <paramref name="Offline"/> — faktura wystawiona w trybie offline; <paramref name="SkrotKorygowanej"/> — skrót odrzuconego pliku,
/// który zastępuje korekta techniczna.
/// </summary>
public sealed record ZlecenieKsef(
    Guid FakturaId, string NumerFaktury, DateOnly DataWystawienia, string NipSprzedawcy, SrodowiskoKsef Srodowisko, FormularzKsef Formularz, string Skrot, int Rozmiar, Guid? ZleconoPrzez,
    bool Offline = false, string? SkrotKorygowanej = null);

/// <summary>
/// Wysyłka jednej faktury do jednego środowiska KSeF: <c>Oczekuje → Przesylana → Przetwarzana → Przyjeta | Odrzucona | Wstrzymana</c>. Dla faktury i środowiska istnieje
/// najwyżej jedna wysyłka nieodrzucona (indeks unikalny), a nowe przesłanie jest możliwe dopiero, gdy KSeF potwierdził, że poprzedniego nie przyjął.
/// </summary>
public sealed class WysylkaKsef : AggregateRoot<WysylkaKsefId>, ITenantOwned
{
    public const int MaksOpisuBledu = 2000;

    private WysylkaKsef()
        : base(new WysylkaKsefId(Guid.AllBitsSet))
    {
    }

    private WysylkaKsef(WysylkaKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid FakturaId { get; private set; }

    public string NumerFaktury { get; private set; } = string.Empty;

    public DateOnly DataWystawienia { get; private set; }

    public string NipSprzedawcy { get; private set; } = string.Empty;

    public SrodowiskoKsef Srodowisko { get; private set; }

    public FormularzKsef Formularz { get; private set; } = new(string.Empty, string.Empty, string.Empty);

    /// <summary>SHA-256 przesyłanego pliku (Base64); po nim rozpoznajemy fakturę w sesji i budujemy kod QR.</summary>
    public string Skrot { get; private set; } = string.Empty;

    public int Rozmiar { get; private set; }

    public StatusWysylkiKsef Status { get; private set; }

    /// <summary>Kolejne nieudane próby w bieżącym stanie; zeruje je postęp i ręczne ponowienie.</summary>
    public int Proby { get; private set; }

    /// <summary>Kiedy program ma się zająć wysyłką; <c>null</c>, gdy nie ma nic do zrobienia.</summary>
    public DateTimeOffset? NastepnaProbaO { get; private set; }

    /// <summary>Sesja, w której mogła zostać przesłana; <c>null</c> — na pewno nie ma jej w KSeF.</summary>
    public SesjaKsefId? SesjaId { get; private set; }

    /// <summary>Referencja sesji z plikiem w KSeF. Dla rozpoznanego duplikatu — sesji, w której fakturę przyjęto pierwotnie.</summary>
    public string? RefSesji { get; private set; }

    /// <summary>Numer referencyjny faktury w sesji.</summary>
    public string? RefFaktury { get; private set; }

    public string? NumerKsef { get; private set; }

    /// <summary>Chwila nadania numeru KSeF — zarazem data otrzymania faktury przez nabywcę.</summary>
    public DateTimeOffset? DataNadania { get; private set; }

    /// <summary>KSeF oznaczył fakturę jako offline (data wystawienia wcześniejsza niż dzień przesłania).</summary>
    public bool Offline { get; private set; }

    /// <summary>Fakturę wystawiono w trybie offline — przesyłamy ją z <c>offlineMode</c>.</summary>
    public bool ZadeklarowanaOffline { get; private set; }

    /// <summary>Skrót pliku zastępowanego korektą techniczną (<c>hashOfCorrectedInvoice</c>).</summary>
    public string? SkrotKorygowanej { get; private set; }

    /// <summary>KSeF na pewno nie ma tego pliku i nic go teraz nie przesyła.</summary>
    public bool PrzedPrzeslaniem => Status is StatusWysylkiKsef.Oczekuje or StatusWysylkiKsef.Wstrzymana && SesjaId is null;

    public int? KodBledu { get; private set; }

    public string? OpisBledu { get; private set; }

    public bool MaUpo { get; private set; }

    public Guid? ZleconoPrzez { get; private set; }

    public DateTimeOffset ZleconoO { get; private set; }

    public DateTimeOffset? PrzeslanoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    public static WysylkaKsef Zlec(WysylkaKsefId id, TenantId tenantId, ZlecenieKsef z, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(z);
        var w = new WysylkaKsef(id)
        {
            TenantId = tenantId, FakturaId = z.FakturaId, NumerFaktury = z.NumerFaktury, DataWystawienia = z.DataWystawienia, NipSprzedawcy = z.NipSprzedawcy,
            Srodowisko = z.Srodowisko, Formularz = z.Formularz, Skrot = z.Skrot, Rozmiar = z.Rozmiar, ZleconoPrzez = z.ZleconoPrzez, ZleconoO = teraz,
            Status = StatusWysylkiKsef.Oczekuje, NastepnaProbaO = teraz, ZadeklarowanaOffline = z.Offline, SkrotKorygowanej = z.SkrotKorygowanej,
        };
        if (z is { Offline: false, SkrotKorygowanej: not null })
        {
            throw new ArgumentException("Korekta techniczna dotyczy tylko faktur offline.", nameof(z));
        }

        w.Raise(new WysylkaKsefZlecona(tenantId.Value, id.Value, z.FakturaId, z.Srodowisko.ToString()));
        return w;
    }

    /// <summary>Zamiar przesłania w danej sesji — utrwalany przed żądaniem do KSeF.</summary>
    public void RozpocznijPrzesylanie(SesjaKsef sesja, DateTimeOffset nastepneSprawdzenie)
    {
        ArgumentNullException.ThrowIfNull(sesja);
        Wymagaj(StatusWysylkiKsef.Oczekuje);
        if (sesja.Srodowisko != Srodowisko)
        {
            throw new InvalidOperationException("Sesja należy do innego środowiska KSeF.");
        }

        (Status, SesjaId, RefSesji, RefFaktury, NastepnaProbaO) = (StatusWysylkiKsef.Przesylana, sesja.Id, sesja.Referencja, null, nastepneSprawdzenie);
    }

    /// <summary>KSeF potwierdził odbiór pliku.</summary>
    public void PotwierdzOdbior(string refFaktury, DateTimeOffset teraz, DateTimeOffset nastepneSprawdzenie)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refFaktury);
        Wymagaj(StatusWysylkiKsef.Przesylana);
        (Status, RefFaktury, PrzeslanoO, Proby, KodBledu, OpisBledu, NastepnaProbaO) = (StatusWysylkiKsef.Przetwarzana, refFaktury, teraz, 0, null, null, nastepneSprawdzenie);
        Raise(new FakturaWyslanaDoKsef(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString()));
    }

    /// <summary>KSeF na pewno nie ma tej faktury (odmowa odbioru, faktury nie ma w zakończonej sesji, przerwane przetwarzanie) — można ją przesłać ponownie.</summary>
    /// <param name="kod">Kod z KSeF albo stan HTTP.</param>
    /// <param name="opis">Opis błędu.</param>
    /// <param name="nastepnaProba">Kiedy spróbować ponownie.</param>
    /// <param name="maksProb">Po tylu nieudanych próbach wysyłka zostaje wstrzymana.</param>
    /// <param name="zuzyjProbe"><c>false</c> dla przeszkód niezależnych od faktury: limitu żądań i błędu połączenia.</param>
    public void NieOdebrano(int? kod, string? opis, DateTimeOffset nastepnaProba, int maksProb, bool zuzyjProbe = true)
    {
        Wymagaj(StatusWysylkiKsef.Oczekuje, StatusWysylkiKsef.Przesylana, StatusWysylkiKsef.Przetwarzana);
        (Status, SesjaId, RefSesji, RefFaktury) = (StatusWysylkiKsef.Oczekuje, null, null, null);
        if (zuzyjProbe)
        {
            ZapiszNiepowodzenie(kod, opis, nastepnaProba, maksProb);
        }
        else
        {
            NastepnaProbaO = nastepnaProba;
        }
    }

    /// <summary>Nie wiadomo, czy KSeF ma fakturę, albo nie udało się sprawdzić jej stanu — stan zostaje, sprawdzimy ponownie.</summary>
    public void Nierozstrzygnieta(int? kod, string? opis, DateTimeOffset nastepnaProba, int maksProb)
    {
        Wymagaj(StatusWysylkiKsef.Przesylana, StatusWysylkiKsef.Przetwarzana);
        ZapiszNiepowodzenie(kod, opis, nastepnaProba, maksProb);
    }

    /// <summary>Fakturę, która czekała na zwykłą wysyłkę, wystawiono w trybie offline: plik zostaje ten sam, zmienia się tylko sposób przesłania.</summary>
    public void OznaczOffline(DateTimeOffset teraz)
    {
        if (!PrzedPrzeslaniem)
        {
            throw new InvalidOperationException("Faktura mogła już trafić do KSeF.");
        }

        ZadeklarowanaOffline = true;
        (Status, Proby, NastepnaProbaO) = (StatusWysylkiKsef.Oczekuje, 0, teraz);
    }

    /// <summary>Awaria całkowita zniosła obowiązek dosłania — program nie przesyła tej faktury (art. 106nf ust. 7, 106nh ust. 3 pkt 2, 106nha pkt 2 ustawy o VAT).</summary>
    public void ZwolnijZDoslania()
    {
        if (!ZadeklarowanaOffline || !PrzedPrzeslaniem)
        {
            throw new InvalidOperationException("Zwolnić można tylko nieprzesłaną fakturę offline.");
        }

        (Status, NastepnaProbaO) = (StatusWysylkiKsef.Wstrzymana, null);
    }

    /// <summary>Zdarzenie po stronie KSeF się skończyło — próbujemy od razu, nie czekając na odłożony termin.</summary>
    public void Przyspiesz(DateTimeOffset teraz)
    {
        if (Status == StatusWysylkiKsef.Oczekuje && NastepnaProbaO > teraz)
        {
            NastepnaProbaO = teraz;
        }
    }

    /// <summary>Odłożenie bez zużycia próby: limit żądań KSeF, brak działającego połączenia, trwające przetwarzanie.</summary>
    public void Odloz(DateTimeOffset nastepnaProba)
    {
        if (NastepnaProbaO is not null)
        {
            NastepnaProbaO = nastepnaProba;
        }
    }

    public Result Przyjmij(string numerKsef, DateTimeOffset dataNadania, bool offline, DateTimeOffset teraz, string? refSesji = null, string? refFaktury = null)
    {
        Wymagaj(StatusWysylkiKsef.Przetwarzana);
        var numer = SharedKernel.Identyfikatory.NumerKsef.Create(numerKsef);
        if (numer.IsFailure)
        {
            return numer.Error;
        }

        if (numer.Value.NipSprzedawcy != NipSprzedawcy)
        {
            return Error.BusinessRule("ksef.numer_obcy", "Numer KSeF należy do innego sprzedawcy.");
        }

        (Status, NumerKsef, DataNadania, Offline, ZakonczonoO) = (StatusWysylkiKsef.Przyjeta, numer.Value.Value, dataNadania, offline, teraz);
        (RefSesji, RefFaktury) = (refSesji ?? RefSesji, refFaktury ?? RefFaktury);

        // Zostaje jeszcze pobranie UPO.
        (Proby, KodBledu, OpisBledu, NastepnaProbaO) = (0, null, null, teraz);
        Raise(new FakturaPrzyjetaPrzezKsef(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString(), NumerKsef));
        return Result.Success();
    }

    /// <summary>Decyzja KSeF o nieprzyjęciu faktury — bez automatycznych ponowień.</summary>
    public void Odrzuc(int? kod, string? opis, DateTimeOffset teraz)
    {
        Wymagaj(StatusWysylkiKsef.Przesylana, StatusWysylkiKsef.Przetwarzana);
        (Status, KodBledu, OpisBledu, NastepnaProbaO, ZakonczonoO) = (StatusWysylkiKsef.Odrzucona, kod, TekstKsef.Skroc(opis, MaksOpisuBledu), null, teraz);
        Raise(new FakturaOdrzuconaPrzezKsef(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString(), kod));
    }

    public void ZapiszUpo()
    {
        Wymagaj(StatusWysylkiKsef.Przyjeta);
        (MaUpo, NastepnaProbaO, Proby, KodBledu, OpisBledu) = (true, null, 0, null, null);
        Raise(new UpoPobrane(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString()));
    }

    /// <summary>UPO chwilowo niedostępne; po wyczerpaniu prób program przestaje pytać, a faktura pozostaje przyjęta.</summary>
    public void UpoNiedostepne(DateTimeOffset nastepnaProba, int maksProb)
    {
        Wymagaj(StatusWysylkiKsef.Przyjeta);
        Proby++;
        NastepnaProbaO = Proby >= maksProb ? null : nastepnaProba;
    }

    /// <summary>
    /// Ponowienie przez człowieka: wstrzymana wysyłka wraca do stanu, w którym ją przerwano — jeżeli mogła trafić do KSeF, najpierw nastąpi sprawdzenie. Dla przyjętej bez UPO —
    /// ponowne pobranie UPO.
    /// </summary>
    public Result Ponow(DateTimeOffset teraz)
    {
        if (Status == StatusWysylkiKsef.Przyjeta && !MaUpo)
        {
            (Proby, NastepnaProbaO) = (0, teraz);
            return Result.Success();
        }

        if (Status != StatusWysylkiKsef.Wstrzymana)
        {
            return Error.BusinessRule("ksef.ponowienie_niedozwolone", "Ponowić można tylko wstrzymaną wysyłkę. Odrzuconą fakturę wyślij jeszcze raz z jej karty.");
        }

        Status = SesjaId is null ? StatusWysylkiKsef.Oczekuje : RefFaktury is null ? StatusWysylkiKsef.Przesylana : StatusWysylkiKsef.Przetwarzana;
        (Proby, NastepnaProbaO, ZakonczonoO) = (0, teraz, null);
        return Result.Success();
    }

    private void ZapiszNiepowodzenie(int? kod, string? opis, DateTimeOffset nastepnaProba, int maksProb)
    {
        Proby++;
        (KodBledu, OpisBledu, NastepnaProbaO) = (kod, TekstKsef.Skroc(opis, MaksOpisuBledu), nastepnaProba);
        if (Proby >= maksProb)
        {
            (Status, NastepnaProbaO) = (StatusWysylkiKsef.Wstrzymana, null);
            Raise(new WysylkaKsefWstrzymana(TenantId.Value, Id.Value, FakturaId, Srodowisko.ToString()));
        }
    }

    private void Wymagaj(params ReadOnlySpan<StatusWysylkiKsef> dozwolone)
    {
        if (!dozwolone.Contains(Status))
        {
            throw new InvalidOperationException($"Przejście niedozwolone w stanie {Status}.");
        }
    }
}
