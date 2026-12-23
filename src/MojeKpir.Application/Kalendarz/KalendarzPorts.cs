using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kalendarz;

/// <summary>Opcje kalendarza i powiadomień (<c>Kalendarz</c>).</summary>
public sealed class KalendarzOptions
{
    public const string Section = "Kalendarz";

    /// <summary>Najdłuższy przedział widoku kalendarza (dni).</summary>
    public int MaksZakresDni { get; set; } = 400;

    /// <summary>Limit terminów własnych na firmę.</summary>
    public int MaksTerminow { get; set; } = 500;

    /// <summary>Przypomnienia „N dni wcześniej” dla terminów ze źródeł (rejestr <see cref="IDeadlineSource"/>); terminy własne mają własną listę.</summary>
    public int[] PrzypomnieniaZrodelDni { get; set; } = [7, 1];

    /// <summary>Cron (Quartz) joba materializującego przypomnienia — domyślnie co 15 minut.</summary>
    public string PrzypomnieniaCron { get; set; } = "0 0/15 * * * ?";

    /// <summary>Cron joba zestawień e-mail — domyślnie codziennie o 7:00 (czas serwera/UTC Quartz).</summary>
    public string ZestawienieCron { get; set; } = "0 0 7 * * ?";

    /// <summary>Limit powiadomień w skrzynce użytkownika; najstarsze przeczytane są usuwane przez job po przekroczeniu.</summary>
    public int MaksPowiadomienNaUzytkownika { get; set; } = 500;
}

public enum StatusZrodlaTerminow
{
    /// <summary>Terminy z potwierdzonym źródłem prawnym (data weryfikacji w opisie źródła).</summary>
    Zweryfikowane = 0,

    /// <summary>Przykład lub dane bez weryfikacji — oznaczane w UI i nie włączane domyślnie.</summary>
    Niezweryfikowane = 1,
}

/// <summary>Termin dostarczony przez źródło (np. katalog terminów podatkowych jako dane/plugin). <paramref name="Klucz"/> jest stabilny dla deduplikacji przypomnień.</summary>
public sealed record TerminZrodla(
    string Klucz, string Tytul, DateOnly Data, string? Opis = null, string? Podstawa = null, bool Wykonany = false, decimal? Kwota = null, string? Link = null);

/// <summary>
/// Rejestr źródeł terminów niezależnych od danych firmy (skan assembly rdzenia i pluginów — nowe źródło = nowa klasa).
/// Terminy liczone z danych firmy (VAT, ZUS, PIT) dostarczają moduły przez <see cref="IZrodloTerminowFirmy"/>.
/// </summary>
public interface IDeadlineSource
{
    /// <summary>Stabilny kod (małe litery, cyfry, myślnik), np. <c>podatkowe</c>.</summary>
    string Kod { get; }

    string Nazwa { get; }

    StatusZrodlaTerminow Status { get; }

    bool WlaczoneDomyslnie { get; }

    string? Uwagi { get; }

    /// <summary>Terminy w przedziale domkniętym <c>[od, do]</c>; <paramref name="czyWolny"/> pozwala przesuwać na dzień roboczy (<see cref="DzienRoboczy"/>).</summary>
    IReadOnlyList<TerminZrodla> Terminy(DateOnly od, DateOnly @do, Func<DateOnly, bool> czyWolny);
}

/// <summary>Zbiorczy dostęp do dni wolnych ze wszystkich zarejestrowanych źródeł <see cref="IDniWolneZrodlo"/> (święta ustawowe z danych reguł).</summary>
public sealed class DniWolneKatalog(IEnumerable<IDniWolneZrodlo> zrodla)
{
    private readonly Dictionary<int, HashSet<DateOnly>> _cache = [];
    private readonly Lock _lock = new();

    public bool CzyWolny(DateOnly data)
    {
        lock (_lock)
        {
            if (!_cache.TryGetValue(data.Year, out var dni))
            {
                dni = [.. zrodla.SelectMany(z => z.DniWolne(data.Year))];
                _cache[data.Year] = dni;
            }

            return dni.Contains(data);
        }
    }
}

public interface ITerminWlasnyRepository
{
    void Add(TerminWlasny termin);

    void Remove(TerminWlasny termin);

    Task<TerminWlasny?> GetAsync(TerminWlasnyId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TerminWlasny>> ListAsync(bool tylkoAktywne, CancellationToken cancellationToken);
}

public interface IUstawienieZrodlaRepository
{
    void Add(UstawienieZrodlaTerminow ustawienie);

    Task<IReadOnlyList<UstawienieZrodlaTerminow>> ListAsync(CancellationToken cancellationToken);
}

public interface IPowiadomienieRepository
{
    void Add(Powiadomienie powiadomienie);

    void Remove(Powiadomienie powiadomienie);

    /// <summary>Powiadomienie wskazanego użytkownika (cudze → <c>null</c>).</summary>
    Task<Powiadomienie?> GetAsync(PowiadomienieId id, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Powiadomienie>> ListAsync(Guid userId, bool tylkoNieprzeczytane, DateTimeOffset? przed, int limit, CancellationToken cancellationToken);

    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid userId, string kluczDedup, CancellationToken cancellationToken);

    /// <summary>Oznacza wszystkie nieprzeczytane powiadomienia użytkownika; zwraca liczbę zmienionych.</summary>
    Task<int> MarkAllReadAsync(Guid userId, DateTimeOffset teraz, CancellationToken cancellationToken);

    /// <summary>Powiadomienia użytkownika, których e-mail jeszcze nie wysłano (do zestawienia), od najstarszych.</summary>
    Task<IReadOnlyList<Powiadomienie>> ListUnsentEmailAsync(Guid userId, int limit, CancellationToken cancellationToken);

    /// <summary>Usuwa najstarsze przeczytane powiadomienia ponad limit na użytkownika (utrzymanie skrzynki).</summary>
    Task<int> TrimReadAsync(Guid userId, int zostaw, CancellationToken cancellationToken);
}

public interface IPreferencjePowiadomienRepository
{
    void Add(PreferencjePowiadomien preferencje);

    Task<PreferencjePowiadomien?> GetAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PreferencjePowiadomien>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>Żądanie powiadomienia jednego użytkownika bieżącej firmy; <see cref="KluczDedup"/> czyni wysyłkę idempotentną (ten sam klucz = jedno powiadomienie).</summary>
public sealed record NotificationRequest(
    Guid UserId, string Typ, string Tytul, string Tresc, string KluczDedup, PoziomPowiadomienia Poziom = PoziomPowiadomienia.Info, string? Link = null);

/// <summary>Wynik doręczenia przez kanał: <c>true</c> = wysłano teraz; <c>false</c> = pominięto lub odroczono (np. zestawienie).</summary>
public sealed record NotificationDelivery(Powiadomienie Powiadomienie, string? Email, TrybPowiadomienPocztowych Tryb);

/// <summary>Kanał powiadomień (rejestr po skanie assembly: nowy kanał = nowa klasa, np. webhook/SMS w pluginie). Skrzynka (in-app) jest zawsze zapisem źródłowym.</summary>
public interface INotificationChannel
{
    string Kod { get; }

    string Nazwa { get; }

    /// <summary>Kanał obowiązkowy nie może być wyłączony przez użytkownika (skrzynka).</summary>
    bool Obowiazkowy { get; }

    Task<bool> DeliverAsync(NotificationDelivery delivery, CancellationToken cancellationToken);
}

/// <summary>Publiczny port innych modułów: utworzenie powiadomienia w skrzynce użytkownika i doręczenie kanałami wybranymi w jego preferencjach.</summary>
public interface INotificationService
{
    /// <summary><c>true</c>, gdy utworzono nowe powiadomienie; <c>false</c> przy duplikacie (klucz) lub wyciszonym typie.</summary>
    Task<Result<bool>> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken);
}
