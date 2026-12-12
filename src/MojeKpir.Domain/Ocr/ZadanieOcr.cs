using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ocr;

public readonly record struct ZadanieOcrId(Guid Value) : IStronglyTypedId;

/// <summary>Żądanie odczytu danych z załącznika; obsługuje je worker przez outbox (ADR-060).</summary>
[EventContract("ocr.job-requested", 1)]
public sealed record ZadanieOcrZaplanowane(Guid TenantId, Guid ZadanieId) : IDomainEvent;

/// <summary>Odczyt zakończony (sukces albo błąd); ładunek nie zawiera danych z dokumentu.</summary>
[EventContract("ocr.job-finished", 1)]
public sealed record ZadanieOcrZakonczone(Guid TenantId, Guid ZadanieId, string Status) : IDomainEvent;

/// <summary>Użytkownik zaakceptował szkic (ewentualnie z powiązanym kontrahentem); ładunek bez danych z dokumentu.</summary>
[EventContract("ocr.job-accepted", 1)]
public sealed record ZadanieOcrZaakceptowane(Guid TenantId, Guid ZadanieId, Guid? KontrahentId) : IDomainEvent;

public enum StatusZadaniaOcr
{
    /// <summary>Czeka w kolejce (outbox).</summary>
    Oczekuje = 0,

    Przetwarzanie = 1,

    /// <summary>Szkic gotowy do przeglądu (nic nie zostało zaksięgowane).</summary>
    Gotowe = 2,

    /// <summary>Błąd trwały (kod w <c>KodBledu</c>); można zlecić ponownie.</summary>
    Blad = 3,

    /// <summary>Człowiek zatwierdził (poprawiony) szkic.</summary>
    Zaakceptowane = 4,

    Odrzucone = 5,

    /// <summary>Wynik usunięty po okresie retencji.</summary>
    Wygaslo = 6,
}

/// <summary>
/// Zadanie odczytu danych dokumentu z załącznika (OCR / warstwa tekstowa PDF). Wynik (szkic) jest <b>propozycją</b> przechowywaną zaszyfrowaną (envelope);
/// agregat niczego nie księguje. Zaakceptowany szkic zostaje jako <c>SzkicDokumentu</c> dla przyszłego modułu dokumentów zakupu.
/// </summary>
public sealed class ZadanieOcr : AggregateRoot<ZadanieOcrId>, ITenantOwned
{
    public const int MaksKodBledu = 100;
    public const int MaksNazwaSilnika = 50;

    private ZadanieOcr()
        : base(new ZadanieOcrId(Guid.AllBitsSet))
    {
    }

    private ZadanieOcr(ZadanieOcrId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid ZalacznikId { get; private set; }

    public int NumerWersji { get; private set; }

    public StatusZadaniaOcr Status { get; private set; }

    /// <summary>Kod silnika tekstu (<c>pdf-tekst</c>, <c>tesseract</c>, plugin).</summary>
    public string? Silnik { get; private set; }

    /// <summary>Kody ekstraktorów użytych do szkicu (rozdzielone przecinkiem).</summary>
    public string? Ekstraktory { get; private set; }

    /// <summary>Szkic (JSON) zaszyfrowany DEK tenanta; <c>null</c> przed zakończeniem, po odrzuceniu i po retencji.</summary>
    public string? WynikZaszyfrowany { get; private set; }

    public string? KodBledu { get; private set; }

    public Guid? KontrahentId { get; private set; }

    public Guid? UtworzonoPrzez { get; private set; }

    public Guid? RozstrzygnietoPrzez { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    public DateTimeOffset? RozstrzygnietoO { get; private set; }

    /// <summary>Po tej chwili niezaakceptowany wynik jest usuwany przez job retencji.</summary>
    public DateTimeOffset WygasaO { get; private set; }

    public static Result<ZadanieOcr> Zaplanuj(
        ZadanieOcrId id, TenantId tenantId, Guid zalacznikId, int numerWersji, Guid? uzytkownik, DateTimeOffset teraz, int retencjaDni)
    {
        if (zalacznikId == Guid.Empty)
        {
            return Error.Validation("ocr.zalacznik", "Brak załącznika.");
        }

        if (numerWersji < 1)
        {
            return Error.Validation("ocr.wersja", "Numer wersji musi być dodatni.");
        }

        var z = new ZadanieOcr(id)
        {
            TenantId = tenantId,
            ZalacznikId = zalacznikId,
            NumerWersji = numerWersji,
            Status = StatusZadaniaOcr.Oczekuje,
            UtworzonoPrzez = uzytkownik,
            UtworzonoO = teraz,
            WygasaO = teraz.AddDays(Math.Clamp(retencjaDni, 1, 3650)),
        };
        z.Raise(new ZadanieOcrZaplanowane(tenantId.Value, id.Value));
        return z;
    }

    /// <summary>Można zlecić ponownie tylko zakończone błędem albo niepodjęte.</summary>
    public bool Otwarte => Status is StatusZadaniaOcr.Oczekuje or StatusZadaniaOcr.Przetwarzanie;

    public Result Rozpocznij()
    {
        if (!Otwarte)
        {
            return Error.BusinessRule("ocr.status", "Zadanie nie oczekuje na przetwarzanie.");
        }

        Status = StatusZadaniaOcr.Przetwarzanie;
        return Result.Success();
    }

    public Result ZapiszWynik(string silnik, string ekstraktory, string wynikZaszyfrowany, DateTimeOffset teraz)
    {
        if (!Otwarte)
        {
            return Error.BusinessRule("ocr.status", "Zadanie nie jest w toku.");
        }

        if (string.IsNullOrWhiteSpace(wynikZaszyfrowany))
        {
            return Error.Validation("ocr.wynik", "Pusty wynik.");
        }

        Silnik = Przytnij(silnik, MaksNazwaSilnika);
        Ekstraktory = Przytnij(ekstraktory, 200);
        WynikZaszyfrowany = wynikZaszyfrowany;
        KodBledu = null;
        ZakonczonoO = teraz;
        Status = StatusZadaniaOcr.Gotowe;
        Raise(new ZadanieOcrZakonczone(TenantId.Value, Id.Value, Status.ToString()));
        return Result.Success();
    }

    public Result ZapiszBlad(string kod, DateTimeOffset teraz)
    {
        if (!Otwarte)
        {
            return Error.BusinessRule("ocr.status", "Zadanie nie jest w toku.");
        }

        KodBledu = Przytnij(kod, MaksKodBledu);
        ZakonczonoO = teraz;
        Status = StatusZadaniaOcr.Blad;
        Raise(new ZadanieOcrZakonczone(TenantId.Value, Id.Value, Status.ToString()));
        return Result.Success();
    }

    /// <summary>Zatwierdza poprawiony przez człowieka szkic (zastępuje automatyczny); wynik zostaje jako <c>SzkicDokumentu</c>.</summary>
    public Result Akceptuj(string szkicZaszyfrowany, Guid? kontrahentId, Guid? uzytkownik, DateTimeOffset teraz)
    {
        if (Status != StatusZadaniaOcr.Gotowe)
        {
            return Error.BusinessRule("ocr.status", "Zaakceptować można tylko gotowy szkic.");
        }

        if (string.IsNullOrWhiteSpace(szkicZaszyfrowany))
        {
            return Error.Validation("ocr.wynik", "Pusty szkic.");
        }

        WynikZaszyfrowany = szkicZaszyfrowany;
        KontrahentId = kontrahentId;
        RozstrzygnietoPrzez = uzytkownik;
        RozstrzygnietoO = teraz;
        Status = StatusZadaniaOcr.Zaakceptowane;
        Raise(new ZadanieOcrZaakceptowane(TenantId.Value, Id.Value, kontrahentId));
        return Result.Success();
    }

    public Result Odrzuc(Guid? uzytkownik, DateTimeOffset teraz)
    {
        if (Status is not (StatusZadaniaOcr.Gotowe or StatusZadaniaOcr.Blad))
        {
            return Error.BusinessRule("ocr.status", "Odrzucić można tylko gotowy szkic albo zadanie z błędem.");
        }

        WynikZaszyfrowany = null;
        RozstrzygnietoPrzez = uzytkownik;
        RozstrzygnietoO = teraz;
        Status = StatusZadaniaOcr.Odrzucone;
        return Result.Success();
    }

    /// <summary>Retencja: usuwa wynik niezaakceptowanego zadania po terminie (zaakceptowany szkic zostaje).</summary>
    public bool Wygas(DateTimeOffset teraz)
    {
        if (teraz < WygasaO || Status is StatusZadaniaOcr.Zaakceptowane or StatusZadaniaOcr.Wygaslo || Otwarte)
        {
            return false;
        }

        WynikZaszyfrowany = null;
        Status = StatusZadaniaOcr.Wygaslo;
        return true;
    }

    /// <summary>Podmiana koperty po rotacji DEK (<c>IReencryptable</c>).</summary>
    public void PodmienWynik(string wynikZaszyfrowany) => WynikZaszyfrowany = wynikZaszyfrowany;

    private static string Przytnij(string tekst, int max) => tekst.Length <= max ? tekst : tekst[..max];
}
