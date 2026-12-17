using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct EwidencjaSprzedazyId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.sales_register_created", 1)]
public sealed record EwidencjaSprzedazyUtworzona(Guid TenantId, Guid EwidencjaId, string Rodzaj, int Rok, int Miesiac) : IDomainEvent;

[EventContract("kpir.sales_register_posted", 1)]
public sealed record EwidencjaSprzedazyWpisanaDoKsiegi(Guid TenantId, Guid EwidencjaId, int LiczbaZapisow) : IDomainEvent;

/// <summary>Rodzaj ewidencji towarzyszącej księdze, z której przychody trafiają do księgi (§ 11 ust. 1 pkt 2–3 rozporządzenia KPiR).</summary>
public enum RodzajEwidencjiSprzedazy
{
    /// <summary>Zestawienie sprzedaży (ewidencja sprzedaży) — § 17–18; przychody nieudokumentowane fakturą.</summary>
    ZestawienieSprzedazy = 1,

    /// <summary>Raporty fiskalne z kasy rejestrującej i ich korekty — § 12.</summary>
    KasaRejestrujaca = 2,
}

/// <summary>Sposób wpisu pozycji ewidencji do księgi.</summary>
public enum SposobWpisuEwidencji
{
    /// <summary>Suma pozycji miesiąca jedną pozycją na koniec miesiąca (§ 11 ust. 3 pkt 2).</summary>
    ZbiorczyMiesieczny = 1,

    /// <summary>Każda pozycja osobnym zapisem z jej datą (raport dobowy, raport miesięczny, korekta ze znakiem minus — § 12).</summary>
    KazdaPozycja = 2,
}

/// <summary>
/// Rodzaj pozycji ewidencji sprzedaży (reguła <c>kpir.rodzaje_pozycji_ewidencji_sprzedazy</c>): do jakiej ewidencji należy, znak w księdze, wymagane dane
/// i kolumna księgi (kod pola wzoru). Nowy rodzaj = nowy rekord danych, nie zmiana kodu (ADR-070).
/// </summary>
public sealed record RodzajPozycjiEwidencjiSprzedazy(
    string Kod,
    string Jednostka,
    RodzajEwidencjiSprzedazy Ewidencja,
    SposobWpisuEwidencji Wpis,
    string PoleKsiegi,
    int Znak = 1,
    bool WymagaNumeru = false,
    bool WymagaOznaczeniaRaportu = false,
    bool WymagaPrzyczyny = false,
    bool NaKoniecMiesiaca = false,
    IReadOnlyList<string>? Wyklucza = null) : IPozycjaSlownikaKpir;

public sealed record DanePozycjiEwidencjiSprzedazy(
    string? Rodzaj,
    DateOnly Data,
    decimal Kwota,
    string? Numer = null,
    string? OznaczenieRaportu = null,
    string? Przyczyna = null);

/// <summary>Pozycja po walidacji: <see cref="Lp"/> wg daty, <see cref="KwotaWKsiedze"/> ze znakiem z reguły rodzaju.</summary>
public sealed record PozycjaEwidencjiSprzedazy(
    int Lp,
    string Rodzaj,
    DateOnly Data,
    decimal Kwota,
    decimal KwotaWKsiedze,
    string? Numer,
    string? OznaczenieRaportu,
    string? Przyczyna);

public sealed record DaneEwidencjiSprzedazy(
    RodzajEwidencjiSprzedazy Rodzaj,
    int Rok,
    int Miesiac,
    IReadOnlyList<DanePozycjiEwidencjiSprzedazy>? Pozycje,
    string? Uwagi = null);

/// <summary>
/// Ewidencja sprzedaży miesiąca (ADR-070): zestawienie sprzedaży (§ 17–18) albo raporty fiskalne z korektami (§ 12) prowadzone poza księgą. Pozycje
/// i ich rodzaje są danymi z reguły; wpis do księgi tworzy zapisy w buforze (zestawienie — jeden zapis zbiorczy na koniec miesiąca, § 11 ust. 3 pkt 2;
/// raporty — zapis z każdego raportu, korekty ze znakiem minus, § 12 ust. 5). Po wpisie ewidencja jest niezmienialna, dopóki zapisy istnieją.
/// </summary>
public sealed class EwidencjaSprzedazyKpir : AggregateRoot<EwidencjaSprzedazyId>, ITenantOwned
{
    public const int MaksymalnaLiczbaPozycji = 1000;
    public const int MaksymalnaDlugoscNumeru = 64;
    public const int MaksymalnaDlugoscPrzyczyny = 200;
    public const int MaksymalnaDlugoscUwag = 1000;
    public const decimal MaksymalnaKwota = 999_999_999_999.99m;

    private List<PozycjaEwidencjiSprzedazy> _pozycje = [];
    private List<Guid> _wpisyKpir = [];

    private EwidencjaSprzedazyKpir()
        : base(new EwidencjaSprzedazyId(Guid.AllBitsSet))
    {
    }

    private EwidencjaSprzedazyKpir(EwidencjaSprzedazyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RodzajEwidencjiSprzedazy Rodzaj { get; private set; }

    public int Rok { get; private set; }

    public int Miesiac { get; private set; }

    public IReadOnlyList<PozycjaEwidencjiSprzedazy> Pozycje => _pozycje;

    /// <summary>Suma kwot w księdze (z uwzględnieniem znaku korekt).</summary>
    public decimal Suma { get; private set; }

    public string? Uwagi { get; private set; }

    /// <summary>Zapisy księgi (bufor/zaksięgowane) utworzone z ewidencji; puste przed wpisem do księgi.</summary>
    public IReadOnlyList<Guid> WpisyKpir => _wpisyKpir;

    public bool Wpisana => _wpisyKpir.Count > 0;

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateOnly KoniecMiesiaca => new DateOnly(Rok, Miesiac, 1).AddMonths(1).AddDays(-1);

    public static Result<EwidencjaSprzedazyKpir> Utworz(
        EwidencjaSprzedazyId id, TenantId tenantId, DaneEwidencjiSprzedazy dane, IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy> rodzaje, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (!Enum.IsDefined(dane.Rodzaj) || dane.Rok is < 2000 or > 2200 || dane.Miesiac is < 1 or > 12)
        {
            return Error.Validation(
                "kpir.ewidencja_niepoprawna", "Ewidencja sprzedaży jest niezgodna z § 12 i § 17 rozporządzenia.",
                new Dictionary<string, string[]>(StringComparer.Ordinal) { ["okres"] = ["Podaj rodzaj ewidencji, rok 2000–2200 i miesiąc 1–12."] });
        }

        var ewidencja = new EwidencjaSprzedazyKpir(id) { TenantId = tenantId, Rodzaj = dane.Rodzaj, Rok = dane.Rok, Miesiac = dane.Miesiac, UtworzonoO = teraz };
        var wynik = ewidencja.Ustaw(dane.Pozycje, dane.Uwagi, rodzaje);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        ewidencja.Raise(new EwidencjaSprzedazyUtworzona(tenantId.Value, id.Value, dane.Rodzaj.ToString(), dane.Rok, dane.Miesiac));
        return ewidencja;
    }

    /// <summary>Zmiana pozycji i uwag (rodzaj ewidencji i okres są stałe) — tylko przed wpisem do księgi.</summary>
    public Result Zmien(IReadOnlyList<DanePozycjiEwidencjiSprzedazy>? pozycje, string? uwagi, IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy> rodzaje)
    {
        var blad = SprawdzNiewpisana();
        return blad is not null ? blad : Ustaw(pozycje, uwagi, rodzaje);
    }

    public Result MoznaUsunac() => SprawdzNiewpisana() is { } blad ? blad : Result.Success();

    public Result PowiazZWpisami(IReadOnlyList<Guid> wpisy)
    {
        ArgumentNullException.ThrowIfNull(wpisy);
        if (Wpisana)
        {
            return Error.BusinessRule("kpir.ewidencja_wpisana", "Ewidencja jest już wpisana do księgi — usuń jej zapisy z bufora albo użyj storna.");
        }

        if (wpisy.Count == 0)
        {
            return Error.BusinessRule("kpir.ewidencja_pusta", "Ewidencja nie ma pozycji do wpisania do księgi.");
        }

        _wpisyKpir = [.. wpisy];
        Raise(new EwidencjaSprzedazyWpisanaDoKsiegi(TenantId.Value, Id.Value, wpisy.Count));
        return Result.Success();
    }

    /// <summary>Zwolnienie powiązania, gdy wszystkie zapisy z ewidencji usunięto z bufora (ewidencję można poprawić i wpisać ponownie).</summary>
    public void ZwolnijWpisy() => _wpisyKpir = [];

    private Error? SprawdzNiewpisana() => Wpisana
        ? Error.BusinessRule("kpir.ewidencja_wpisana", "Ewidencja jest już wpisana do księgi — usuń jej zapisy z bufora albo użyj storna.")
        : null;

    private static bool Tekst(string? wartosc, int max) => !string.IsNullOrEmpty(wartosc) && wartosc.Length <= max && !wartosc.Any(char.IsControl);

    private Result Ustaw(IReadOnlyList<DanePozycjiEwidencjiSprzedazy>? wejscie, string? uwagi, IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy> rodzaje)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string pole, string komunikat) => bledy[pole] = bledy.TryGetValue(pole, out var b) ? [.. b, komunikat] : [komunikat];

        uwagi = uwagi?.Trim();
        if (uwagi is { Length: > MaksymalnaDlugoscUwag })
        {
            Blad("uwagi", $"Uwagi mogą mieć najwyżej {MaksymalnaDlugoscUwag} znaków.");
        }

        var lista = wejscie ?? [];
        if (lista.Count > MaksymalnaLiczbaPozycji)
        {
            Blad("pozycje", $"Ewidencja miesiąca może mieć najwyżej {MaksymalnaLiczbaPozycji} pozycji.");
            lista = [];
        }

        var poczatek = new DateOnly(Rok, Miesiac, 1);
        var koniec = KoniecMiesiaca;
        var pozycje = new List<(int Indeks, DanePozycjiEwidencjiSprzedazy Dane, RodzajPozycjiEwidencjiSprzedazy Rodzaj)>(lista.Count);
        for (var i = 0; i < lista.Count; i++)
        {
            var p = lista[i];
            var prefiks = $"pozycje[{i}]";
            var bledow = bledy.Count;
            var rodzaj = rodzaje.FirstOrDefault(r => r.Kod == p.Rodzaj?.Trim() && r.Ewidencja == Rodzaj);
            if (rodzaj is null)
            {
                Blad($"{prefiks}.rodzaj", "Rodzaj pozycji spoza słownika tej ewidencji (§ 12, § 17 rozporządzenia).");
            }

            if (p.Data < poczatek || p.Data > koniec)
            {
                Blad($"{prefiks}.data", "Data pozycji musi należeć do miesiąca ewidencji.");
            }
            else if (rodzaj is { NaKoniecMiesiaca: true } && p.Data != koniec)
            {
                Blad($"{prefiks}.data", "Ten rodzaj pozycji ujmuje się na koniec miesiąca (§ 12 ust. 2).");
            }

            if (p.Kwota <= 0 || p.Kwota > MaksymalnaKwota || decimal.Round(p.Kwota, 2) != p.Kwota)
            {
                Blad($"{prefiks}.kwota", "Kwota dodatnia w złotych z dokładnością do grosza (znak wynika z rodzaju pozycji).");
            }

            var numer = p.Numer?.Trim();
            if (rodzaj is { WymagaNumeru: true } ? !Tekst(numer, MaksymalnaDlugoscNumeru) : numer is { Length: > 0 } && !Tekst(numer, MaksymalnaDlugoscNumeru))
            {
                Blad($"{prefiks}.numer", $"Numer raportu lub dowodu: 1–{MaksymalnaDlugoscNumeru} znaków.");
            }

            var oznaczenie = p.OznaczenieRaportu?.Trim();
            if (rodzaj is { WymagaOznaczeniaRaportu: true } ? !Tekst(oznaczenie, MaksymalnaDlugoscNumeru) : !string.IsNullOrEmpty(oznaczenie))
            {
                Blad($"{prefiks}.oznaczenieRaportu", "Oznaczenie korygowanego raportu fiskalnego podaje się tylko przy korekcie (§ 12 ust. 5).");
            }

            var przyczyna = p.Przyczyna?.Trim();
            if (rodzaj is { WymagaPrzyczyny: true } ? !Tekst(przyczyna, MaksymalnaDlugoscPrzyczyny) : !string.IsNullOrEmpty(przyczyna))
            {
                Blad($"{prefiks}.przyczyna", "Przyczynę podaje się tylko przy korekcie (§ 12 ust. 5).");
            }

            if (rodzaj is not null && bledy.Count == bledow)
            {
                pozycje.Add((i, p, rodzaj));
            }
        }

        var kody = pozycje.Select(p => p.Rodzaj.Kod).ToHashSet(StringComparer.Ordinal);
        foreach (var rodzaj in pozycje.Select(p => p.Rodzaj).DistinctBy(r => r.Kod))
        {
            if (rodzaj.Wyklucza?.FirstOrDefault(kody.Contains) is { } wykluczony)
            {
                Blad("pozycje", $"Pozycji „{rodzaj.Kod}” i „{wykluczony}” nie łączy się w jednym miesiącu (§ 12 ust. 1–2).");
            }
        }

        var suma = pozycje.Sum(p => p.Dane.Kwota * p.Rodzaj.Znak);
        if (Math.Abs(suma) > MaksymalnaKwota)
        {
            Blad("pozycje", "Suma ewidencji przekracza dopuszczalny zakres.");
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kpir.ewidencja_niepoprawna", "Ewidencja sprzedaży jest niezgodna z § 12 i § 17 rozporządzenia.", bledy);
        }

        _pozycje =
        [
            .. pozycje.OrderBy(p => p.Dane.Data).ThenBy(p => p.Indeks).Select((p, i) => new PozycjaEwidencjiSprzedazy(
                i + 1, p.Rodzaj.Kod, p.Dane.Data, p.Dane.Kwota + 0.00m, (p.Dane.Kwota * p.Rodzaj.Znak) + 0.00m,
                Pusty(p.Dane.Numer), Pusty(p.Dane.OznaczenieRaportu), Pusty(p.Dane.Przyczyna))),
        ];
        Suma = suma + 0.00m;
        Uwagi = string.IsNullOrEmpty(uwagi) ? null : uwagi;
        return Result.Success();
    }

    private static string? Pusty(string? wartosc) => string.IsNullOrWhiteSpace(wartosc) ? null : wartosc.Trim();
}
