using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>Dane uzgodnienia, lista sprzedaży z KSeF i zapisane wyjaśnienia (ADR-101).</summary>
public interface IUzgodnienieKsefRepository
{
    void Add(FakturaSprzedazyKsef faktura);

    void Add(WyjasnienieRoznicyKsef wyjasnienie);

    /// <summary>Które z podanych numerów KSeF są już na liście sprzedaży firmy.</summary>
    Task<IReadOnlySet<string>> ZnaneNumeryAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numery, CancellationToken cancellationToken);

    /// <summary>Obiekty z okresu i ich możliwe odpowiedniki spoza niego (bez śledzenia zmian).</summary>
    Task<DaneUzgodnienia> DaneAsync(SrodowiskoKsef srodowisko, DateOnly od, DateOnly doDnia, bool sprzedaz, bool zakupy, CancellationToken cancellationToken);

    /// <summary>Data wystawienia obiektu; <c>null</c> — firma go nie ma.</summary>
    Task<DateOnly?> DzienAsync(ObiektRoznicy obiekt, Guid id, CancellationToken cancellationToken);

    /// <summary>Wyjaśnienia podanych obiektów, od najnowszego.</summary>
    Task<IReadOnlyList<WyjasnienieRoznicyKsef>> WyjasnieniaAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<Guid> obiekty, CancellationToken cancellationToken);

    /// <summary>Obowiązujące wyjaśnienie różnicy (śledzone — do cofnięcia albo zastąpienia).</summary>
    Task<WyjasnienieRoznicyKsef?> AktywneAsync(SrodowiskoKsef srodowisko, string regula, Guid obiektId, Guid? drugiId, CancellationToken cancellationToken);
}

/// <summary>Różnica z regułą, stałym identyfikatorem i historią wyjaśnień. Wyjaśnienie działa, dopóki wartości są takie, jakie widział człowiek.</summary>
public sealed record WynikRoznicy(IRegulaRoznicyKsef Regula, RoznicaKsef Roznica, IReadOnlyList<WyjasnienieRoznicyKsef> Historia)
{
    public string Id => IdentyfikatorRoznicy.Zapisz(Regula.Kod, Roznica);

    public string Odcisk { get; } = IdentyfikatorRoznicy.Odcisk(Regula.Kod, Roznica);

    public WyjasnienieRoznicyKsef? Wyjasnienie => Historia.FirstOrDefault(w => w.Aktywne && w.Odcisk == Odcisk);

    /// <summary>Wyjaśnienie dotyczyło innych wartości — dane się zmieniły i różnicę trzeba obejrzeć ponownie.</summary>
    public WyjasnienieRoznicyKsef? Nieaktualne => Wyjasnienie is null ? Historia.FirstOrDefault(w => w.Aktywne) : null;

    public bool Otwarta => Wyjasnienie is null;
}

/// <summary>
/// Identyfikator różnicy: <c>{regula}~{obiekt}-{guid}[-{guid}]</c> (bez kropki, bo adres z kropką serwer uznaje za plik). Nie jest nigdzie zapisany — różnice liczymy na bieżąco, a identyfikator mówi, którą z nich policzyć.
/// </summary>
public sealed record IdentyfikatorRoznicy(string Regula, ObiektRoznicy Obiekt, Guid ObiektId, Guid? DrugiId)
{
    private const int DlugoscGuid = 32;

    public static string Zapisz(string regula, RoznicaKsef r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return $"{regula}~{(char)r.Obiekt}-{r.ObiektId:N}" + (r.DrugiId is { } d ? $"-{d:N}" : string.Empty);
    }

    public static IdentyfikatorRoznicy? Odczytaj(string? tekst)
    {
        var podzial = tekst?.LastIndexOf('~') ?? -1;
        if (podzial is < 1 or > WyjasnienieRoznicyKsef.MaksReguly || tekst![(podzial + 1)..].Split('-') is not { Length: 2 or 3 } czesci || czesci[0].Length != 1
            || !Enum.IsDefined((ObiektRoznicy)czesci[0][0]) || !TryGuid(czesci[1], out var id))
        {
            return null;
        }

        Guid? drugi = null;
        if (czesci.Length == 3)
        {
            if (!TryGuid(czesci[2], out var d))
            {
                return null;
            }

            drugi = d;
        }

        return new IdentyfikatorRoznicy(tekst[..podzial], (ObiektRoznicy)czesci[0][0], id, drugi);
    }

    /// <summary>Skrót tego, co człowiek widział. Bez identyfikatorów, żeby po odtworzeniu kopii w innej firmie wyjaśnienia nadal pasowały.</summary>
    public static string Odcisk(string regula, RoznicaKsef r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var tresc = new StringBuilder();
        void Pole(string? wartosc) => tresc.Append(CultureInfo.InvariantCulture, $"{wartosc?.Length ?? -1}:{wartosc}|");
        Pole(regula);
        Pole(r.Wariant);
        Pole(r.Numer);
        Pole(r.Data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Pole(r.Kwota?.ToString("0.00", CultureInfo.InvariantCulture));
        Pole(r.Waluta);
        foreach (var w in r.Wartosci)
        {
            Pole(w.Pole);
            Pole(w.Program);
            Pole(w.Ksef);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tresc.ToString())));
    }

    private static bool TryGuid(string tekst, out Guid id) => Guid.TryParseExact(tekst, "N", out id) && tekst.Length == DlugoscGuid;
}

/// <summary>Wynik porównania za okres; strona <c>null</c> — użytkownik nie może jej oglądać.</summary>
public sealed record WynikUzgodnienia(KontekstUzgodnienia Kontekst, bool Polaczenie, ImportKsef? ImportSprzedazy, ImportKsef? ImportZakupow, IReadOnlyList<WynikRoznicy> Roznice);

/// <summary>
/// Porównuje program z KSeF za wybrany okres na danych już zapisanych w bazie: nie wysyła żadnego żądania do KSeF i niczego nie zmienia w dokumentach, księgach ani rozliczeniach.
/// </summary>
public sealed class UzgadnianieKsef(
    IKsefRepository ksef, IKsefZakupyRepository zakupy, IUzgodnienieKsefRepository dane, RejestrRoznicKsef rejestr, IRuleSetResolver reguly, IBusinessCalendar kalendarz, TimeProvider time)
{
    public const int MaksDni = 366;

    public static Result Sprawdz(DateOnly od, DateOnly doDnia)
    {
        if (doDnia >= od && doDnia.DayNumber - od.DayNumber < MaksDni)
        {
            return Result.Success();
        }

        const string tekst = "Wybierz okres nie dłuższy niż rok; koniec nie może być przed początkiem.";
        return Error.Validation("ksef.uzgodnienie_okres", tekst, new Dictionary<string, string[]> { ["do"] = [tekst] });
    }

    /// <summary>Środowisko obecnego połączenia. Bez połączenia porównujemy z produkcją, bo tylko ona ma skutki prawne.</summary>
    public async Task<(SrodowiskoKsef Srodowisko, bool Polaczenie)> SrodowiskoAsync(CancellationToken cancellationToken) =>
        await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is { } p ? (p.Srodowisko, true) : (SrodowiskoKsef.Produkcja, false);

    public async Task<WynikUzgodnienia> PoliczAsync(DateOnly od, DateOnly doDnia, bool sprzedaz, bool zakup, CancellationToken cancellationToken)
    {
        var (srodowisko, polaczenie) = await SrodowiskoAsync(cancellationToken).ConfigureAwait(false);
        var importSprzedazy = await zakupy.ImportAsync(srodowisko, ZakresImportuKsef.Sprzedaz, cancellationToken).ConfigureAwait(false);
        var importZakupow = await zakupy.ImportAsync(srodowisko, ZakresImportuKsef.Zakup, cancellationToken).ConfigureAwait(false);
        var zebrane = await dane.DaneAsync(srodowisko, od, doDnia, sprzedaz, zakup, cancellationToken).ConfigureAwait(false);

        var obowiazki = new Dictionary<DateOnly, ObowiazekKsef>();
        foreach (var dzien in zebrane.Faktury.Select(f => f.DataWystawienia).Distinct())
        {
            if ((await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(KsefRuleKeys.Obowiazek) is { IsSuccess: true, Value: var o })
            {
                obowiazki[dzien] = o;
            }
        }

        var kontekst = new KontekstUzgodnienia(
            srodowisko, od, doDnia, zebrane, obowiazki, Pokrycie(importSprzedazy), Pokrycie(importZakupow), time.GetUtcNow(), kalendarz.ToBusinessDate);
        List<(IRegulaRoznicyKsef Regula, RoznicaKsef Roznica)> znalezione =
        [
            .. rejestr.Reguly.Where(r => r.Strona == StronaUzgodnienia.Sprzedaz ? sprzedaz : zakup).SelectMany(r => r.Sprawdz(kontekst).Select(x => (r, x))),
        ];
        var wyjasnienia = (await dane.WyjasnieniaAsync(srodowisko, [.. znalezione.Select(z => z.Roznica.ObiektId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToLookup(w => (w.Regula, w.ObiektId, w.DrugiId));
        return new WynikUzgodnienia(
            kontekst, polaczenie, importSprzedazy, importZakupow,
            [
                .. znalezione.Select(z => new WynikRoznicy(z.Regula, z.Roznica, [.. wyjasnienia[(z.Regula.Kod, z.Roznica.ObiektId, z.Roznica.DrugiId)]]))
                    .OrderBy(w => !w.Otwarta).ThenBy(w => w.Roznica.Waga).ThenByDescending(w => w.Roznica.Data).ThenBy(w => w.Id, StringComparer.Ordinal),
            ]);
    }

    /// <summary>Jedna różnica, policzona dla dnia jej obiektu; <c>null</c> — już nie występuje albo jej strona jest dla użytkownika niedostępna.</summary>
    public async Task<WynikRoznicy?> JednaAsync(string? id, bool sprzedaz, bool zakup, CancellationToken cancellationToken)
    {
        if (IdentyfikatorRoznicy.Odczytaj(id) is not { } i || rejestr.Znajdz(i.Regula) is not { } regula || !(regula.Strona == StronaUzgodnienia.Sprzedaz ? sprzedaz : zakup)
            || await dane.DzienAsync(i.Obiekt, i.ObiektId, cancellationToken).ConfigureAwait(false) is not { } dzien)
        {
            return null;
        }

        var strona = regula.Strona == StronaUzgodnienia.Sprzedaz;
        return (await PoliczAsync(dzien, dzien, strona, !strona, cancellationToken).ConfigureAwait(false)).Roznice.FirstOrDefault(r => r.Id == id);
    }

    private static PokrycieKsef? Pokrycie(ImportKsef? i) => i?.KompletnyO is null ? null : new PokrycieKsef(i.OdDnia, i.Punkt);
}
