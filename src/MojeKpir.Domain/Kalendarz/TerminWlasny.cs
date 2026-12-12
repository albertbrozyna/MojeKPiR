using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kalendarz;

public readonly record struct TerminWlasnyId(Guid Value) : IStronglyTypedId;

public readonly record struct UstawienieZrodlaTerminowId(Guid Value) : IStronglyTypedId;

[EventContract("kalendarz.termin-changed", 1)]
public sealed record TerminWlasnyZmieniony(Guid TenantId, Guid TerminId) : IDomainEvent;

public static class ReguliKalendarza
{
    public const int MaksTytul = 120;
    public const int MaksOpis = 1000;
    public const int MaksPrzypomnien = 5;
    public const int MaksDniWczesniej = 365;
    public const int MaksKodZrodla = 60;
}

/// <summary>
/// Termin zdefiniowany przez użytkownika/firmę (nie przepis): data, opcjonalne powtarzanie, przesunięcie na dzień roboczy
/// i przypomnienia „N dni wcześniej”. Terminy podatkowe pochodzą z rejestru <c>IDeadlineSource</c>, nie z tej encji.
/// </summary>
public sealed class TerminWlasny : AggregateRoot<TerminWlasnyId>, ITenantOwned
{
    private TerminWlasny()
        : base(new TerminWlasnyId(Guid.AllBitsSet))
    {
    }

    private TerminWlasny(TerminWlasnyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Tytul { get; private set; } = string.Empty;

    public string? Opis { get; private set; }

    public DateOnly Data { get; private set; }

    public CzestotliwoscPowtarzania Czestotliwosc { get; private set; }

    public int Interwal { get; private set; } = 1;

    public DateOnly? PowtarzajDo { get; private set; }

    public int? LiczbaWystapien { get; private set; }

    public PrzesuniecieNaDzienRoboczy Przesuniecie { get; private set; }

    public IReadOnlyList<int> PrzypomnijDniWczesniej { get; private set; } = [];

    /// <summary>Adresat przypomnień; <c>null</c> = wszyscy aktywni członkowie firmy.</summary>
    public Guid? AdresatUserId { get; private set; }

    public bool Aktywny { get; private set; } = true;

    public DateTimeOffset? UkonczonoO { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public Powtarzanie Powtarzanie => new(Czestotliwosc, Interwal, PowtarzajDo, LiczbaWystapien);

    public static Result<TerminWlasny> Utworz(
        TerminWlasnyId id, TenantId tenantId, string tytul, string? opis, DateOnly data, Powtarzanie powtarzanie, PrzesuniecieNaDzienRoboczy przesuniecie,
        IReadOnlyCollection<int> przypomnienia, Guid? adresat, bool aktywny, DateTimeOffset teraz)
    {
        var t = new TerminWlasny(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = t.Ustaw(tytul, opis, data, powtarzanie, przesuniecie, przypomnienia, adresat, aktywny);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        t.Raise(new TerminWlasnyZmieniony(tenantId.Value, id.Value));
        return t;
    }

    public Result Zmien(
        string tytul, string? opis, DateOnly data, Powtarzanie powtarzanie, PrzesuniecieNaDzienRoboczy przesuniecie, IReadOnlyCollection<int> przypomnienia, Guid? adresat, bool aktywny)
    {
        var wynik = Ustaw(tytul, opis, data, powtarzanie, przesuniecie, przypomnienia, adresat, aktywny);
        if (wynik.IsSuccess)
        {
            UkonczonoO = null;
            Raise(new TerminWlasnyZmieniony(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    /// <summary>Oznacza termin jednorazowy jako wykonany (cykliczne wygasają przez datę końca lub dezaktywację).</summary>
    public Result Ukoncz(DateTimeOffset teraz)
    {
        if (Czestotliwosc != CzestotliwoscPowtarzania.Brak)
        {
            return Error.BusinessRule("kalendarz.ukoncz_cykliczny", "Termin cykliczny nie jest oznaczany jako wykonany — ustaw datę końca albo wyłącz termin.");
        }

        UkonczonoO ??= teraz;
        Raise(new TerminWlasnyZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public void OznaczUsuniety() => Raise(new TerminWlasnyZmieniony(TenantId.Value, Id.Value));

    /// <summary>Wystąpienia po przesunięciu na dzień roboczy w przedziale <c>[od, do]</c>; termin wykonany lub wyłączony nie ma wystąpień.</summary>
    public IReadOnlyList<DateOnly> Wystapienia(DateOnly od, DateOnly @do, Func<DateOnly, bool> czyWolny)
    {
        if (!Aktywny || UkonczonoO is not null)
        {
            return [];
        }

        // Przesunięcie może wynieść datę poza przedział, więc generujemy z zapasem i filtrujemy po przesunięciu.
        return [.. Powtarzanie.Wystapienia(Data, od.AddDays(-35), @do.AddDays(35))
            .Select(d => DzienRoboczy.Przesun(d, Przesuniecie, czyWolny))
            .Where(d => d >= od && d <= @do)
            .Distinct()
            .Order()];
    }

    private Result Ustaw(
        string tytul, string? opis, DateOnly data, Powtarzanie powtarzanie, PrzesuniecieNaDzienRoboczy przesuniecie, IReadOnlyCollection<int> przypomnienia, Guid? adresat, bool aktywny)
    {
        if (string.IsNullOrWhiteSpace(tytul) || tytul.Trim().Length > ReguliKalendarza.MaksTytul)
        {
            return Error.Validation("kalendarz.tytul", $"Tytuł: 1–{ReguliKalendarza.MaksTytul} znaków.");
        }

        if (opis is not null && opis.Length > ReguliKalendarza.MaksOpis)
        {
            return Error.Validation("kalendarz.opis", $"Opis: do {ReguliKalendarza.MaksOpis} znaków.");
        }

        if (data.Year is < 2000 or > 2200)
        {
            return Error.Validation("kalendarz.data", "Data poza zakresem 2000–2200.");
        }

        var cykl = (powtarzanie ?? Powtarzanie.Brak).Waliduj(data);
        if (cykl.IsFailure)
        {
            return cykl.Error;
        }

        if (!Enum.IsDefined(przesuniecie))
        {
            return Error.Validation("kalendarz.przesuniecie", "Nieznany sposób przesunięcia na dzień roboczy.");
        }

        var dni = przypomnienia?.Distinct().OrderDescending().ToList() ?? [];
        if (dni.Count > ReguliKalendarza.MaksPrzypomnien || dni.Any(d => d is < 0 or > ReguliKalendarza.MaksDniWczesniej))
        {
            return Error.Validation("kalendarz.przypomnienia", $"Przypomnienia: do {ReguliKalendarza.MaksPrzypomnien} wartości z zakresu 0–{ReguliKalendarza.MaksDniWczesniej} dni wcześniej.");
        }

        var p = powtarzanie ?? Powtarzanie.Brak;
        Tytul = tytul.Trim();
        Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim();
        Data = data;
        Czestotliwosc = p.Czestotliwosc;
        Interwal = p.Cykliczny ? p.Interwal : 1;
        PowtarzajDo = p.Cykliczny ? p.Do : null;
        LiczbaWystapien = p.Cykliczny ? p.Liczba : null;
        Przesuniecie = przesuniecie;
        PrzypomnijDniWczesniej = dni;
        AdresatUserId = adresat;
        Aktywny = aktywny;
        return Result.Success();
    }
}

/// <summary>Czy firma włączyła źródło terminów (rejestr <c>IDeadlineSource</c>); brak wiersza = domyślny stan źródła.</summary>
public sealed class UstawienieZrodlaTerminow : AggregateRoot<UstawienieZrodlaTerminowId>, ITenantOwned
{
    private UstawienieZrodlaTerminow()
        : base(new UstawienieZrodlaTerminowId(Guid.AllBitsSet))
    {
    }

    private UstawienieZrodlaTerminow(UstawienieZrodlaTerminowId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Kod { get; private set; } = string.Empty;

    public bool Wlaczone { get; private set; }

    public static UstawienieZrodlaTerminow Utworz(UstawienieZrodlaTerminowId id, TenantId tenantId, string kod, bool wlaczone) =>
        new(id) { TenantId = tenantId, Kod = kod, Wlaczone = wlaczone };

    public void Ustaw(bool wlaczone) => Wlaczone = wlaczone;
}
