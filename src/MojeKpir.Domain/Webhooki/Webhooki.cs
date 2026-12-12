using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Webhooki;

public readonly record struct SubskrypcjaWebhookaId(Guid Value) : IStronglyTypedId;

public readonly record struct DostawaWebhookaId(Guid Value) : IStronglyTypedId;

[EventContract("webhooki.subscription-changed", 1)]
public sealed record SubskrypcjaWebhookaZmieniona(Guid TenantId, Guid SubskrypcjaId) : IDomainEvent;

/// <summary>Żądanie dostarczenia (lub ponowienia dostarczenia) zdarzenia na adres subskrypcji; obsługuje je handler dostaw przez outbox.</summary>
[EventContract("webhooki.delivery-requested", 1)]
public sealed record DostawaWebhookaZaplanowana(Guid TenantId, Guid DostawaId) : IDomainEvent;

/// <summary>Reguły pól webhooków wychodzących.</summary>
public static partial class ReguliWebhookow
{
    public const int MaksNazwa = 80;
    public const int MaksTypow = 50;
    public const int MaksUrl = 500;
    public const int MaksKodTypu = 100;
    public const int MaksOdpowiedz = 1000;
    public const int MaksLadunek = 64 * 1024;

    /// <summary>Prefiksy kontraktów, które nie są publikowane webhookami (dane tożsamości, same webhooki/akcje — ochrona przed pętlą i wyciekiem).</summary>
    public static readonly IReadOnlyList<string> WylaczonePrefiksy = ["identity.", "webhooki.", "akcje."];

    /// <summary>Syntetyczny typ zdarzenia wysyłany przez test-ping (nie jest w rejestrze kontraktów).</summary>
    public const string TypPing = "webhooki.ping.v1";

    public static bool PoprawnyTypZdarzenia(string? s) => s is not null && s.Length <= MaksKodTypu && TypRegex().IsMatch(s);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]*(\.[a-z0-9][a-z0-9-]*)+\.v[1-9][0-9]{0,2}$")]
    private static partial Regex TypRegex();
}

/// <summary>
/// Subskrypcja webhooka wychodzącego firmy: adres HTTPS, lista typów zdarzeń (kontrakty <c>nazwa.vN</c>) i sekret podpisu HMAC
/// (zaszyfrowany kopertowo, jawny tylko przy utworzeniu i rotacji).
/// </summary>
public sealed class SubskrypcjaWebhooka : AggregateRoot<SubskrypcjaWebhookaId>, ITenantOwned
{
    private SubskrypcjaWebhooka()
        : base(new SubskrypcjaWebhookaId(Guid.AllBitsSet))
    {
    }

    private SubskrypcjaWebhooka(SubskrypcjaWebhookaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string Url { get; private set; } = string.Empty;

    public IReadOnlyList<string> TypyZdarzen { get; private set; } = [];

    [Wrazliwe]
    public string SekretZaszyfrowany { get; private set; } = string.Empty;

    public bool Aktywna { get; private set; } = true;

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset SekretZmienionoO { get; private set; }

    public static Result<SubskrypcjaWebhooka> Utworz(
        SubskrypcjaWebhookaId id, TenantId tenantId, string nazwa, string url, IReadOnlyCollection<string> typy, bool aktywna, string sekretZaszyfrowany, DateTimeOffset teraz)
    {
        var s = new SubskrypcjaWebhooka(id) { TenantId = tenantId, SekretZaszyfrowany = sekretZaszyfrowany, UtworzonoO = teraz, SekretZmienionoO = teraz };
        var wynik = s.Ustaw(nazwa, url, typy, aktywna);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        s.Raise(new SubskrypcjaWebhookaZmieniona(tenantId.Value, id.Value));
        return s;
    }

    public Result Zmien(string nazwa, string url, IReadOnlyCollection<string> typy, bool aktywna)
    {
        var wynik = Ustaw(nazwa, url, typy, aktywna);
        if (wynik.IsSuccess)
        {
            Raise(new SubskrypcjaWebhookaZmieniona(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public void PodmienSekret(string sekretZaszyfrowany) => SekretZaszyfrowany = sekretZaszyfrowany;

    public void RotujSekret(string sekretZaszyfrowany, DateTimeOffset teraz)
    {
        SekretZaszyfrowany = sekretZaszyfrowany;
        SekretZmienionoO = teraz;
        Raise(new SubskrypcjaWebhookaZmieniona(TenantId.Value, Id.Value));
    }

    public void OznaczUsunieta() => Raise(new SubskrypcjaWebhookaZmieniona(TenantId.Value, Id.Value));

    public bool Obejmuje(string typZdarzenia) => Aktywna && TypyZdarzen.Contains(typZdarzenia, StringComparer.Ordinal);

    private Result Ustaw(string nazwa, string url, IReadOnlyCollection<string> typy, bool aktywna)
    {
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > ReguliWebhookow.MaksNazwa)
        {
            return Error.Validation("webhooki.nazwa", $"Nazwa: 1–{ReguliWebhookow.MaksNazwa} znaków.");
        }

        if (string.IsNullOrWhiteSpace(url) || url.Length > ReguliWebhookow.MaksUrl)
        {
            return Error.Validation("webhooki.url", $"Adres webhooka jest wymagany (do {ReguliWebhookow.MaksUrl} znaków).");
        }

        var lista = typy?.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() ?? [];
        if (lista.Count is 0 or > ReguliWebhookow.MaksTypow || lista.Any(t => !ReguliWebhookow.PoprawnyTypZdarzenia(t)))
        {
            return Error.Validation("webhooki.typy", $"Typy zdarzeń: 1–{ReguliWebhookow.MaksTypow} kontraktów w formacie „nazwa.vN”.");
        }

        Nazwa = nazwa.Trim();
        Url = url;
        TypyZdarzen = lista;
        Aktywna = aktywna;
        return Result.Success();
    }
}

public enum StatusDostawyWebhooka
{
    /// <summary>Czeka na pierwszą próbę.</summary>
    Oczekuje = 0,

    /// <summary>Próba zakończyła się błędem przejściowym; kolejna zostanie wykonana przez outbox z backoffem.</summary>
    Ponawianie = 1,

    Dostarczona = 2,

    /// <summary>Błąd trwały (np. 4xx, adres niedozwolony); bez ponowień, można ponowić ręcznie.</summary>
    Niepowodzenie = 3,

    /// <summary>Wyczerpano limit prób (dead-letter); widoczna w API, można ponowić ręcznie.</summary>
    Martwa = 4,
}

/// <summary>Dziennik jednej dostawy zdarzenia do subskrypcji: status, liczba prób i skrócona odpowiedź odbiorcy.</summary>
public sealed class DostawaWebhooka : AggregateRoot<DostawaWebhookaId>, ITenantOwned
{
    private DostawaWebhooka()
        : base(new DostawaWebhookaId(Guid.AllBitsSet))
    {
    }

    private DostawaWebhooka(DostawaWebhookaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SubskrypcjaWebhookaId SubskrypcjaId { get; private set; }

    public string TypZdarzenia { get; private set; } = string.Empty;

    /// <summary>Koperta JSON wysyłana odbiorcy (identyczna przy każdej próbie).</summary>
    public string Ladunek { get; private set; } = string.Empty;

    public bool Test { get; private set; }

    public StatusDostawyWebhooka Status { get; private set; }

    public int Proby { get; private set; }

    public int? KodHttp { get; private set; }

    /// <summary>Skrócona odpowiedź odbiorcy lub kod błędu (bez nagłówków i bez danych wrażliwych).</summary>
    public string? Odpowiedz { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? OstatniaProbaO { get; private set; }

    public DateTimeOffset? DostarczonoO { get; private set; }

    public static Result<DostawaWebhooka> Zaplanuj(
        DostawaWebhookaId id, TenantId tenantId, SubskrypcjaWebhookaId subskrypcjaId, string typZdarzenia, string ladunek, bool test, DateTimeOffset teraz)
    {
        if (ladunek.Length > ReguliWebhookow.MaksLadunek)
        {
            return Error.Validation("webhooki.ladunek", $"Ładunek zdarzenia przekracza {ReguliWebhookow.MaksLadunek} bajtów.");
        }

        var d = new DostawaWebhooka(id)
        {
            TenantId = tenantId, SubskrypcjaId = subskrypcjaId, TypZdarzenia = typZdarzenia, Ladunek = ladunek, Test = test, UtworzonoO = teraz, Status = StatusDostawyWebhooka.Oczekuje,
        };
        d.Raise(new DostawaWebhookaZaplanowana(tenantId.Value, id.Value));
        return d;
    }

    /// <summary>Wpis dziennika dla test-pingu: wysyłka była synchroniczna, bez ponowień i bez zdarzenia outboxa.</summary>
    public static DostawaWebhooka UtworzTest(
        DostawaWebhookaId id, TenantId tenantId, SubskrypcjaWebhookaId subskrypcjaId, string ladunek, WynikProbyWebhooka wynik, DateTimeOffset teraz)
    {
        var d = new DostawaWebhooka(id)
        {
            TenantId = tenantId, SubskrypcjaId = subskrypcjaId, TypZdarzenia = ReguliWebhookow.TypPing, Ladunek = ladunek, Test = true, UtworzonoO = teraz,
        };
        if (d.ZapiszProbe(wynik, 1, teraz) == StatusDostawyWebhooka.Martwa)
        {
            d.Status = StatusDostawyWebhooka.Niepowodzenie;
        }

        return d;
    }

    /// <summary>Zapisuje próbę; zwraca status po próbie.</summary>
    public StatusDostawyWebhooka ZapiszProbe(WynikProbyWebhooka wynik, int maksProb, DateTimeOffset teraz)
    {
        Proby++;
        OstatniaProbaO = teraz;
        KodHttp = wynik.KodHttp;
        Odpowiedz = Skroc(wynik.Odpowiedz);
        Status = wynik.Rodzaj switch
        {
            RodzajWynikuWebhooka.Sukces => StatusDostawyWebhooka.Dostarczona,
            RodzajWynikuWebhooka.Trwaly => StatusDostawyWebhooka.Niepowodzenie,
            _ => Proby >= maksProb ? StatusDostawyWebhooka.Martwa : StatusDostawyWebhooka.Ponawianie,
        };
        if (Status == StatusDostawyWebhooka.Dostarczona)
        {
            DostarczonoO = teraz;
        }

        return Status;
    }

    public void OznaczNiepowodzenie(string kod, DateTimeOffset teraz)
    {
        Status = StatusDostawyWebhooka.Niepowodzenie;
        Odpowiedz = Skroc(kod);
        OstatniaProbaO = teraz;
    }

    /// <summary>Ręczne ponowienie dostawy zakończonej niepowodzeniem lub w dead-letter.</summary>
    public Result Ponow()
    {
        if (Status is not (StatusDostawyWebhooka.Martwa or StatusDostawyWebhooka.Niepowodzenie))
        {
            return Error.BusinessRule("webhooki.ponowienie_niedozwolone", "Ponowić można tylko dostawę zakończoną niepowodzeniem lub w dead-letter.");
        }

        Status = StatusDostawyWebhooka.Oczekuje;
        Proby = 0;
        Raise(new DostawaWebhookaZaplanowana(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public static string? Skroc(string? tekst)
    {
        if (tekst is null)
        {
            return null;
        }

        var t = tekst.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.Length <= ReguliWebhookow.MaksOdpowiedz ? t : t[..ReguliWebhookow.MaksOdpowiedz];
    }
}

public enum RodzajWynikuWebhooka
{
    Sukces,
    Przejsciowy,
    Trwaly,
}

/// <summary>Wynik jednej próby wysyłki (bez sekretów).</summary>
public sealed record WynikProbyWebhooka(RodzajWynikuWebhooka Rodzaj, int? KodHttp, string? Odpowiedz);
