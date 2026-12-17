using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct FakturaKasowaId(Guid Value) : IStronglyTypedId;

public readonly record struct MetodaKasowaKpirId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.cash_invoice_registered", 1)]
public sealed record FakturaKasowaZarejestrowana(Guid TenantId, Guid FakturaId) : IDomainEvent;

[EventContract("kpir.cash_method_declared", 1)]
public sealed record MetodaKasowaZadeklarowana(Guid TenantId, int Rok) : IDomainEvent;

/// <summary>
/// Warunki metody kasowej rozliczania przychodów (reguła <c>kpir.metoda_kasowa</c> z datą obowiązywania; art. 14c ustawy o PIT): limit przychodów
/// z roku poprzedniego, termin oświadczenia (dzień i miesiąc roku podatkowego; dla rozpoczynających — dzień miesiąca następnego) i najdłuższy okres
/// od wystawienia faktury do powstania przychodu.
/// </summary>
public sealed record RegulaMetodyKasowej(decimal LimitPrzychodowPoprzedniegoRoku, int TerminOswiadczeniaMiesiac, int TerminOswiadczeniaDzien, int LataDoPowstaniaPrzychodu)
{
    public Result Waliduj() =>
        LimitPrzychodowPoprzedniegoRoku <= 0 || TerminOswiadczeniaMiesiac is < 1 or > 12 || TerminOswiadczeniaDzien is < 1 or > 28 || LataDoPowstaniaPrzychodu is < 1 or > 10
            ? Error.Validation("kpir.metoda_kasowa_regula", "Reguła metody kasowej w danych jest niepoprawna.")
            : Result.Success();

    /// <summary>Termin oświadczenia (art. 14c ust. 1 pkt 3): w roku podatkowym albo — przy rozpoczęciu działalności w roku — dzień miesiąca następnego (grudzień: koniec roku).</summary>
    public DateOnly TerminOswiadczenia(int rok, DateOnly? rozpoczecieDzialalnosci) => rozpoczecieDzialalnosci is { } start && start.Year == rok
        ? start.Month == 12 ? new DateOnly(rok, 12, 31) : new DateOnly(rok, start.Month, TerminOswiadczeniaDzien).AddMonths(1)
        : new DateOnly(rok, TerminOswiadczeniaMiesiac, TerminOswiadczeniaDzien);
}

public sealed record DaneMetodyKasowej(decimal PrzychodPoprzedniegoRoku, DateOnly? DataOswiadczenia, bool Kontynuacja, DateOnly? RozpoczecieDzialalnosci, string? Uwagi);

/// <summary>
/// Znacznik metody kasowej PIT na rok podatkowy (art. 14c) — oświadczenie albo kontynuacja wyboru z lat poprzednich (ust. 11) z kontrolą limitu
/// przychodów i terminu z reguły. Warunki niesprawdzalne danymi (działalność samodzielna, brak ksiąg rachunkowych) potwierdza użytkownik oświadczeniem.
/// </summary>
public sealed class MetodaKasowaKpir : AggregateRoot<MetodaKasowaKpirId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUwag = 1000;

    private MetodaKasowaKpir()
        : base(new MetodaKasowaKpirId(Guid.AllBitsSet))
    {
    }

    private MetodaKasowaKpir(MetodaKasowaKpirId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Rok { get; private set; }

    public decimal PrzychodPoprzedniegoRoku { get; private set; }

    public DateOnly? DataOswiadczenia { get; private set; }

    public bool Kontynuacja { get; private set; }

    public DateOnly? RozpoczecieDzialalnosci { get; private set; }

    public string? Uwagi { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static Result<MetodaKasowaKpir> Utworz(MetodaKasowaKpirId id, TenantId tenantId, int rok, DaneMetodyKasowej dane, RegulaMetodyKasowej regula, DateTimeOffset teraz)
    {
        var metoda = new MetodaKasowaKpir(id) { TenantId = tenantId, Rok = rok };
        var wynik = metoda.Zmien(dane, regula, teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        metoda.Raise(new MetodaKasowaZadeklarowana(tenantId.Value, rok));
        return metoda;
    }

    public Result Zmien(DaneMetodyKasowej d, RegulaMetodyKasowej regula, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(regula);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Rok is < 2000 or > 2200)
        {
            bledy["rok"] = ["Rok 2000–2200."];
        }

        if (d.PrzychodPoprzedniegoRoku < 0 || d.PrzychodPoprzedniegoRoku > EwidencjaSprzedazyKpir.MaksymalnaKwota || decimal.Round(d.PrzychodPoprzedniegoRoku, 2) != d.PrzychodPoprzedniegoRoku)
        {
            bledy["przychodPoprzedniegoRoku"] = ["Kwota nieujemna z dokładnością do groszy."];
        }

        if (d.Kontynuacja == d.DataOswiadczenia is not null)
        {
            bledy["dataOswiadczenia"] = ["Podaj datę oświadczenia o wyborze metody kasowej albo zaznacz kontynuację wyboru z lat poprzednich (art. 14c ust. 11)."];
        }
        else if (d.DataOswiadczenia is { } data && data.Year != Rok && data.Year != Rok - 1)
        {
            bledy["dataOswiadczenia"] = ["Oświadczenie składa się w roku podatkowym (art. 14c ust. 1 pkt 3)."];
        }

        if (d.RozpoczecieDzialalnosci is { } start && start.Year != Rok)
        {
            bledy["rozpoczecieDzialalnosci"] = ["Datę rozpoczęcia działalności podaje się tylko dla roku, w którym ją rozpoczęto."];
        }

        if (d.Kontynuacja && d.RozpoczecieDzialalnosci is not null)
        {
            bledy["kontynuacja"] = ["Kontynuacja wyboru nie dotyczy roku rozpoczęcia działalności."];
        }

        var uwagi = d.Uwagi?.Trim();
        if (uwagi is { Length: > MaksymalnaDlugoscUwag })
        {
            bledy["uwagi"] = [$"Uwagi mogą mieć najwyżej {MaksymalnaDlugoscUwag} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kpir.metoda_kasowa_niepoprawna", "Dane metody kasowej są niepoprawne.", bledy);
        }

        if (d.PrzychodPoprzedniegoRoku > regula.LimitPrzychodowPoprzedniegoRoku)
        {
            return Error.BusinessRule(
                "kpir.metoda_kasowa_limit", $"Przychody z roku poprzedniego przekraczają limit {regula.LimitPrzychodowPoprzedniegoRoku:0.00} zł (art. 14c ust. 1 pkt 1).")
                .WithArgs(("limit", regula.LimitPrzychodowPoprzedniegoRoku));
        }

        var termin = regula.TerminOswiadczenia(Rok, d.RozpoczecieDzialalnosci);
        if (d.DataOswiadczenia is { } oswiadczenie && oswiadczenie > termin)
        {
            return Error.BusinessRule("kpir.metoda_kasowa_termin", $"Oświadczenie złożono po terminie {termin:yyyy-MM-dd} (art. 14c ust. 1 pkt 3).")
                .WithArgs(("termin", termin.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        PrzychodPoprzedniegoRoku = d.PrzychodPoprzedniegoRoku + 0.00m;
        DataOswiadczenia = d.DataOswiadczenia;
        Kontynuacja = d.Kontynuacja;
        RozpoczecieDzialalnosci = d.RozpoczecieDzialalnosci;
        Uwagi = string.IsNullOrEmpty(uwagi) ? null : uwagi;
        ZmienionoO = teraz;
        return Result.Success();
    }
}

public sealed record UregulowanieFakturyKasowej(DateOnly Data, decimal Kwota);

public sealed record DaneFakturyKasowej(
    DateOnly DataWystawienia, string? Numer, string? Kontrahent, decimal KwotaNaleznosci, IReadOnlyList<UregulowanieFakturyKasowej>? Uregulowania, string? Uwagi = null);

/// <summary>
/// Pozycja ewidencji faktur dokumentujących przychody rozliczane metodą kasową (art. 24a ust. 1da ustawy o PIT): data wystawienia, numer, kwota
/// należności i data uregulowania; uregulowania częściowe (art. 14c ust. 3) jako lista. Data powstania przychodu z uregulowania — nie później niż
/// upływ okresu z reguły od wystawienia (art. 14c ust. 2 pkt 1).
/// </summary>
public sealed class FakturaKasowaKpir : AggregateRoot<FakturaKasowaId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeru = 64;
    public const int MaksymalnaDlugoscKontrahenta = 200;
    public const int MaksymalnaLiczbaUregulowan = 100;

    private List<UregulowanieFakturyKasowej> _uregulowania = [];

    private FakturaKasowaKpir()
        : base(new FakturaKasowaId(Guid.AllBitsSet))
    {
    }

    private FakturaKasowaKpir(FakturaKasowaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly DataWystawienia { get; private set; }

    public int Rok { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    public string? Kontrahent { get; private set; }

    public decimal KwotaNaleznosci { get; private set; }

    public IReadOnlyList<UregulowanieFakturyKasowej> Uregulowania => _uregulowania;

    public decimal Uregulowano { get; private set; }

    /// <summary>Data uregulowania całej należności (ostatnia wpłata domykająca kwotę); <c>null</c> — nieuregulowana w całości.</summary>
    public DateOnly? DataUregulowania { get; private set; }

    public string? Uwagi { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public decimal Pozostalo => KwotaNaleznosci - Uregulowano;

    public static Result<FakturaKasowaKpir> Utworz(FakturaKasowaId id, TenantId tenantId, DaneFakturyKasowej dane, DateTimeOffset teraz)
    {
        var faktura = new FakturaKasowaKpir(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = faktura.Zmien(dane);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        faktura.Raise(new FakturaKasowaZarejestrowana(tenantId.Value, id.Value));
        return faktura;
    }

    /// <summary>Data powstania przychodu z uregulowania (art. 14c ust. 2): dzień zapłaty, nie później niż upływ <paramref name="lata"/> lat od wystawienia.</summary>
    public DateOnly DataPrzychodu(UregulowanieFakturyKasowej uregulowanie, int lata)
    {
        ArgumentNullException.ThrowIfNull(uregulowanie);
        var termin = DataWystawienia.AddYears(lata);
        return uregulowanie.Data < termin ? uregulowanie.Data : termin;
    }

    public Result Zmien(DaneFakturyKasowej d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (d.DataWystawienia.Year is < 2000 or > 2200)
        {
            bledy["dataWystawienia"] = ["Data wystawienia: rok 2000–2200."];
        }

        var numer = d.Numer?.Trim();
        if (string.IsNullOrEmpty(numer) || numer.Length > MaksymalnaDlugoscNumeru || numer.Any(char.IsControl))
        {
            bledy["numer"] = [$"Numer faktury: 1–{MaksymalnaDlugoscNumeru} znaków."];
        }

        var kontrahent = d.Kontrahent?.Trim();
        if (kontrahent is { Length: > MaksymalnaDlugoscKontrahenta } || kontrahent?.Any(char.IsControl) == true)
        {
            bledy["kontrahent"] = [$"Kontrahent: najwyżej {MaksymalnaDlugoscKontrahenta} znaków."];
        }

        if (d.KwotaNaleznosci <= 0 || d.KwotaNaleznosci > EwidencjaSprzedazyKpir.MaksymalnaKwota || decimal.Round(d.KwotaNaleznosci, 2) != d.KwotaNaleznosci)
        {
            bledy["kwotaNaleznosci"] = ["Kwota należności: dodatnia, z dokładnością do groszy."];
        }

        var uwagi = d.Uwagi?.Trim();
        if (uwagi is { Length: > MetodaKasowaKpir.MaksymalnaDlugoscUwag })
        {
            bledy["uwagi"] = [$"Uwagi mogą mieć najwyżej {MetodaKasowaKpir.MaksymalnaDlugoscUwag} znaków."];
        }

        var uregulowania = d.Uregulowania ?? [];
        if (uregulowania.Count > MaksymalnaLiczbaUregulowan)
        {
            bledy["uregulowania"] = [$"Najwyżej {MaksymalnaLiczbaUregulowan} uregulowań."];
            uregulowania = [];
        }

        for (var i = 0; i < uregulowania.Count; i++)
        {
            var u = uregulowania[i];
            if (u.Data.Year is < 2000 or > 2200)
            {
                bledy[$"uregulowania[{i}].data"] = ["Data uregulowania: rok 2000–2200."];
            }

            if (u.Kwota <= 0 || u.Kwota > EwidencjaSprzedazyKpir.MaksymalnaKwota || decimal.Round(u.Kwota, 2) != u.Kwota)
            {
                bledy[$"uregulowania[{i}].kwota"] = ["Kwota uregulowania: dodatnia, z dokładnością do groszy."];
            }
        }

        var suma = uregulowania.Sum(u => u.Kwota);
        if (!bledy.ContainsKey("kwotaNaleznosci") && suma > d.KwotaNaleznosci)
        {
            bledy["uregulowania"] = ["Suma uregulowań nie może przekraczać kwoty należności."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kpir.faktura_kasowa_niepoprawna", "Pozycja ewidencji faktur kasowych jest niezgodna z art. 24a ust. 1da ustawy o PIT.", bledy);
        }

        DataWystawienia = d.DataWystawienia;
        Rok = d.DataWystawienia.Year;
        Numer = numer!;
        Kontrahent = string.IsNullOrEmpty(kontrahent) ? null : kontrahent;
        KwotaNaleznosci = d.KwotaNaleznosci + 0.00m;
        _uregulowania = [.. uregulowania.OrderBy(u => u.Data).Select(u => u with { Kwota = u.Kwota + 0.00m })];
        Uregulowano = suma + 0.00m;
        DataUregulowania = suma == d.KwotaNaleznosci ? _uregulowania[^1].Data : null;
        Uwagi = string.IsNullOrEmpty(uwagi) ? null : uwagi;
        return Result.Success();
    }
}
