using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct AutoksiegowanieId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.autoposting_rejected", 1)]
public sealed record AutoksiegowanieOdrzucone(Guid TenantId, Guid DokumentId, string Regula, string KodPowodu) : IDomainEvent;

[EventContract("kpir.autoposting_done", 1)]
public sealed record AutoksiegowanieWykonane(Guid TenantId, Guid DokumentId, string Regula, Guid WpisId) : IDomainEvent;

/// <summary>Wynik próby auto-księgowania dokumentu regułą.</summary>
public enum StatusAutoksiegowania
{
    /// <summary>Utworzono zapis roboczy w buforze księgi.</summary>
    WpisUtworzony = 1,

    /// <summary>Świadomie pominięto (np. metoda kasowa — przychód powstaje przy uregulowaniu należności, art. 14c ust. 2).</summary>
    Pominiety = 2,

    /// <summary>Nie utworzono zapisu z przyczyny, którą można usunąć (okres zamknięty, brak reguły/wzoru, dane dokumentu) — do ponowienia.</summary>
    Odrzucony = 3,
}

/// <summary>
/// Rejestr (dokument, reguła) → wynik auto-księgowania (ADR-074): daje idempotencję obok skrzynki odbiorczej, ślad odrzuceń i pominięć
/// oraz podstawę ręcznego ponowienia, bez wyjątków wywracających outbox.
/// </summary>
public sealed class AutoksiegowanieDokumentu : AggregateRoot<AutoksiegowanieId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKodu = 128;

    private AutoksiegowanieDokumentu()
        : base(new AutoksiegowanieId(Guid.AllBitsSet))
    {
    }

    private AutoksiegowanieDokumentu(AutoksiegowanieId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid DokumentId { get; private set; }

    public string Regula { get; private set; } = string.Empty;

    public StatusAutoksiegowania Status { get; private set; }

    /// <summary>Kod przyczyny pominięcia/odrzucenia (klucz tłumaczenia błędu), <c>null</c> przy utworzonym zapisie.</summary>
    public string? KodPowodu { get; private set; }

    public Guid? WpisId { get; private set; }

    public DateOnly? DataZdarzenia { get; private set; }

    public int LiczbaProb { get; private set; }

    /// <summary>Użytkownik wyłączył dokument z metody kasowej (art. 14c ust. 5–6 ustawy o PIT).</summary>
    public bool BezMetodyKasowej { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static AutoksiegowanieDokumentu Rozpocznij(AutoksiegowanieId id, TenantId tenantId, Guid dokumentId, string regula, DateTimeOffset teraz) =>
        new(id) { TenantId = tenantId, DokumentId = dokumentId, Regula = regula, LiczbaProb = 0, UtworzonoO = teraz, ZmienionoO = teraz, Status = StatusAutoksiegowania.Odrzucony };

    public void OznaczWpis(Guid wpisId, DateOnly dataZdarzenia, DateTimeOffset teraz)
    {
        LiczbaProb++;
        Status = StatusAutoksiegowania.WpisUtworzony;
        KodPowodu = null;
        WpisId = wpisId;
        DataZdarzenia = dataZdarzenia;
        ZmienionoO = teraz;
        Raise(new AutoksiegowanieWykonane(TenantId.Value, DokumentId, Regula, wpisId));
    }

    public void Pomin(string kodPowodu, DateTimeOffset teraz)
    {
        LiczbaProb++;
        Status = StatusAutoksiegowania.Pominiety;
        KodPowodu = Przytnij(kodPowodu);
        WpisId = null;
        ZmienionoO = teraz;
    }

    public void Odrzuc(string kodPowodu, DateOnly? dataZdarzenia, DateTimeOffset teraz)
    {
        LiczbaProb++;
        Status = StatusAutoksiegowania.Odrzucony;
        KodPowodu = Przytnij(kodPowodu);
        WpisId = null;
        DataZdarzenia = dataZdarzenia;
        ZmienionoO = teraz;
        Raise(new AutoksiegowanieOdrzucone(TenantId.Value, DokumentId, Regula, KodPowodu));
    }

    /// <summary>Wyłącza dokument z metody kasowej albo obejmuje go nią z powrotem; samo księgowanie dopasowuje serwis.</summary>
    public void UstawMetodeKasowa(bool stosuj) => BezMetodyKasowej = !stosuj;

    /// <summary>Otwiera pominięty rekord do ponownego księgowania.</summary>
    public void Wznow(DateTimeOffset teraz)
    {
        Status = StatusAutoksiegowania.Odrzucony;
        ZmienionoO = teraz;
    }

    /// <summary>Ponowienie ma sens tylko dla odrzuconego — utworzony zapis i świadome pominięcie nie są powtarzane.</summary>
    public Result MoznaPonowic() => Status == StatusAutoksiegowania.Odrzucony
        ? Result.Success()
        : Error.BusinessRule("kpir.autoksiegowanie_nie_do_ponowienia", "Ponowić można tylko odrzucone auto-księgowanie.");

    private static string Przytnij(string kod) => kod.Length > MaksymalnaDlugoscKodu ? kod[..MaksymalnaDlugoscKodu] : kod;
}
