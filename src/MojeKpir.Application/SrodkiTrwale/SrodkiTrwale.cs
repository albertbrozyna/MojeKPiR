using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Slowniki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Klucze reguł środków trwałych (etap 10a, ADR-072) — wartości wyłącznie w danych <c>Reguly/Dane/st/srodki-trwale.json</c>.</summary>
public static class SrodkiTrwaleRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<MetodaAmortyzacji>> Metody = new("st.metody_amortyzacji");
    public static readonly RuleKey<IReadOnlyList<PozycjaWykazuStawek>> WykazStawek = new("st.wykaz_stawek");
    public static readonly RuleKey<IReadOnlyList<LimitJednorazowejAmortyzacji>> LimityJednorazowe = new("st.limity_jednorazowe");
    public static readonly RuleKey<KsiegowanieAmortyzacji> Ksiegowanie = new("st.ksiegowanie_amortyzacji");
}

internal sealed class SrodkiTrwaleRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(SrodkiTrwaleRuleKeys.Metody.Name, typeof(IReadOnlyList<MetodaAmortyzacji>), "Metody amortyzacji: warunki, warianty, progi i oświadczenia", "słownik"),
        new(SrodkiTrwaleRuleKeys.WykazStawek.Name, typeof(IReadOnlyList<PozycjaWykazuStawek>), "Wykaz rocznych stawek amortyzacyjnych (załącznik nr 1 do ustawy o PIT)", "słownik"),
        new(SrodkiTrwaleRuleKeys.LimityJednorazowe.Name, typeof(IReadOnlyList<LimitJednorazowejAmortyzacji>), "Roczne limity jednorazowej amortyzacji", "PLN"),
        new(SrodkiTrwaleRuleKeys.Ksiegowanie.Name, typeof(KsiegowanieAmortyzacji), "Kolumna księgi dla zbiorczego zapisu odpisów amortyzacyjnych", "wzór"),
    ];
}

internal sealed class SrodkiTrwalePermissionProvider : IPermissionProvider
{
    public string Modul => "SrodkiTrwale";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("srodki-trwale", "odczyt", "Podgląd ewidencji środków trwałych i WNiP oraz planów amortyzacji"),
        new("srodki-trwale", "edycja", "Przyjmowanie, zmiana, zwiększanie wartości, likwidacja i sprzedaż środków trwałych"),
        new("srodki-trwale", "amortyzacja", "Naliczanie odpisów amortyzacyjnych z zapisem w księdze"),
    ];
}

// ---------- Kontrakty ----------

public interface ISrodekTrwalyRepository
{
    void Add(SrodekTrwaly srodek);

    void Remove(SrodekTrwaly srodek);

    Task<SrodekTrwaly?> GetAsync(SrodekTrwalyId id, CancellationToken cancellationToken);

    /// <summary>Ewidencja (bez śledzenia), wg numeru inwentarzowego; najwyżej 5000 pozycji.</summary>
    Task<IReadOnlyList<SrodekTrwaly>> ListAsync(StatusSrodkaTrwalego? status, CancellationToken cancellationToken);

    /// <summary>Środki (śledzone) do naliczenia odpisów w miesiącu: niezbyte albo zbyte nie wcześniej niż w tym miesiącu.</summary>
    Task<IReadOnlyList<SrodekTrwaly>> DoAmortyzacjiAsync(DateOnly poczatekMiesiaca, CancellationToken cancellationToken);

    Task<SrodekTrwaly?> PoNumerzeAsync(string numer, CancellationToken cancellationToken);

    Task<bool> NumerZajetyAsync(string numer, SrodekTrwalyId? pomin, CancellationToken cancellationToken);

    /// <summary>Suma wartości początkowych środków amortyzowanych jednorazowo metodą w roku odpisu (limit roczny).</summary>
    Task<decimal> SumaJednorazowychAsync(string metoda, int rok, SrodekTrwalyId? pomin, CancellationToken cancellationToken);
}

public sealed record PozycjaKst(string Symbol, string Nazwa);

/// <summary>Ograniczenie kosztu z odpisów środka: kwota wartości, do której odpis jest kosztem, albo powód pominięcia naliczenia, albo ostrzeżenie.</summary>
public sealed record OgraniczenieOdpisu(decimal? Limit = null, Error? Blad = null, Error? Ostrzezenie = null)
{
    internal decimal Koszt(decimal odpis, SrodekTrwaly srodek) => LimitKosztu.Koszt(odpis, srodek.Umorzenie, srodek.Wartosc, Limit);
}

/// <summary>Rejestr ograniczeń odpisów (ADR-091): moduł znający przepis szczególny (np. pojazdy) rejestruje implementację, ewidencja środków o nim nie wie.</summary>
public interface IOgraniczenieAmortyzacji
{
    /// <summary>Ograniczenia środków, których dotyczą, wg stanu z ostatniego dnia miesiąca odpisu; brak klucza — odpis jest kosztem w całości.</summary>
    Task<IReadOnlyDictionary<Guid, OgraniczenieOdpisu>> DlaAsync(IReadOnlyCollection<SrodekTrwaly> srodki, DateOnly dzien, CancellationToken cancellationToken);
}

/// <summary>Klasyfikacja Środków Trwałych (dane referencyjne z rozporządzenia RM, wersja w <see cref="Wersja"/>).</summary>
public interface IKlasyfikacjaKst
{
    string Wersja { get; }

    IReadOnlyList<PozycjaKst> Pozycje { get; }

    bool Istnieje(string symbol);
}

/// <summary>KŚT jako słownik wbudowany <c>kst</c> (pole wyboru formularza karty i typ pola własnego „słownik”).</summary>
internal sealed class KstSlownikZrodlo(IKlasyfikacjaKst kst) : ISlownikZrodlo
{
    public const string Kod = "kst";

    public IEnumerable<SlownikWbudowany> Slowniki =>
        [new SlownikWbudowany(Kod, $"Klasyfikacja Środków Trwałych ({kst.Wersja})", [.. kst.Pozycje.Select(p => new PozycjaSlownikaWbudowanego(p.Symbol, $"{p.Symbol} {p.Nazwa}"))])];
}

// ---------- DTO ----------

public sealed record DaneSrodkaTrwalegoDto(
    RodzajSrodkaTrwalego Rodzaj,
    string? NumerInwentarzowy,
    string? Nazwa,
    string? SymbolKst,
    DateOnly DataNabycia,
    DateOnly DataPrzyjecia,
    DateOnly DataWprowadzenia,
    decimal WartoscPoczatkowa,
    string? DowodNabycia,
    string? Metoda,
    string? Wariant = null,
    decimal? StawkaWykazuProc = null,
    decimal? Wspolczynnik = null,
    decimal? StawkaProc = null,
    OkresOdpisow OkresOdpisow = OkresOdpisow.Miesieczny,
    DateOnly? MiesiacOdpisuJednorazowego = null,
    IReadOnlyList<string>? Oswiadczenia = null,
    string? Uwagi = null,
    IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null,
    SposobNabyciaSrodka? SposobNabycia = null,
    DateOnly? OtwarcieDo = null,
    decimal? OtwarcieUmorzenie = null,
    decimal? OtwarcieWTymRoku = null,
    decimal? OtwarcieKoszt = null)
{
    internal DaneSrodkaTrwalego DoDomeny() => new(
        Rodzaj, NumerInwentarzowy, Nazwa, SymbolKst, DataNabycia, DataPrzyjecia, DataWprowadzenia, WartoscPoczatkowa, DowodNabycia, Metoda, Wariant,
        StawkaWykazuProc, Wspolczynnik, StawkaProc, OkresOdpisow, MiesiacOdpisuJednorazowego, Oswiadczenia, Uwagi, SposobNabycia,
        OtwarcieDo, OtwarcieUmorzenie, OtwarcieWTymRoku, OtwarcieKoszt);
}

public sealed record PozycjaPlanuDto(int Rok, int Miesiac, decimal Kwota, decimal Umorzenie, decimal WartoscNetto, int RokKsiegowania, int MiesiacKsiegowania, bool Zaksiegowano);

public sealed record OdpisDto(int Rok, int Miesiac, decimal Kwota, Guid? WpisKpirId, decimal KosztPodatkowy);

public sealed record ZmianaWartosciDto(int Lp, DateOnly Data, decimal Kwota, string Opis);

public sealed record SrodekTrwalyDto(
    Guid Id, string Rodzaj, string NumerInwentarzowy, string Nazwa, string? SymbolKst, string? NazwaKst, DateOnly DataNabycia, DateOnly DataPrzyjecia, DateOnly DataWprowadzenia,
    decimal WartoscPoczatkowa, string? DowodNabycia, string Metoda, string MetodaEtykieta, string Algorytm, string? Wariant, decimal StawkaWykazuProc, decimal Wspolczynnik,
    decimal StawkaProc, string OkresOdpisow, DateOnly PierwszyOdpis, IReadOnlyList<string> Oswiadczenia, string? Uwagi, string Status, DateOnly? DataZbycia, string? OpisZbycia,
    decimal Wartosc, decimal Umorzenie, decimal WartoscNetto, IReadOnlyList<ZmianaWartosciDto> Zmiany, IReadOnlyList<OdpisDto> Odpisy, IReadOnlyList<PozycjaPlanuDto> Plan,
    DateTimeOffset UtworzonoO)
    : IAuditSubject
{
    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    public string? SposobNabycia { get; init; }

    public string? PrzyczynaWykreslenia { get; init; }

    public string? NumerKsefZbycia { get; init; }

    /// <summary>Niezamortyzowana wartość ujęta w kosztach po zbyciu.</summary>
    public decimal? KosztZbycia { get; init; }

    public Guid? WpisKpirZbyciaId { get; init; }

    /// <summary>Ostatni miesiąc odpisów sprzed przejścia na program; <c>null</c> — amortyzacja w programie od początku.</summary>
    public DateOnly? OtwarcieDo { get; init; }

    public decimal? OtwarcieUmorzenie { get; init; }

    public decimal? OtwarcieWTymRoku { get; init; }

    public decimal? OtwarcieKoszt { get; init; }

    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static SrodekTrwalyDto Z(SrodekTrwaly s, ITranslator translator, IKlasyfikacjaKst kst)
    {
        var zaksiegowane = s.Odpisy.Select(o => o.Okres).ToHashSet();
        return new(
            s.Id.Value, s.Rodzaj.ToString(), s.NumerInwentarzowy, s.Nazwa, s.SymbolKst, s.SymbolKst is { } k ? kst.Pozycje.FirstOrDefault(p => p.Symbol == k)?.Nazwa : null,
            s.DataNabycia, s.DataPrzyjecia, s.DataWprowadzenia, s.WartoscPoczatkowa, s.DowodNabycia, s.Metoda, translator.T($"st.metoda.{s.Metoda}"), s.Algorytm.ToString(), s.Wariant,
            s.StawkaWykazuProc, s.Wspolczynnik, s.StawkaProc, s.OkresOdpisow.ToString(), s.PierwszyOdpis, s.Oswiadczenia, s.Uwagi, s.Status.ToString(), s.DataZbycia, s.OpisZbycia,
            s.Wartosc, s.Umorzenie, s.WartoscNetto,
            [.. s.Zmiany.Select(z => new ZmianaWartosciDto(z.Lp, z.Data, z.Kwota, z.Opis))],
            [.. s.Odpisy.Select(o => new OdpisDto(o.Rok, o.Miesiac, o.Kwota, o.WpisKpirId, o.KosztPodatkowy))],
            [.. s.Plan().Select(p =>
            {
                var ks = s.Ksiegowanie(new MiesiacAmortyzacji(p.Rok, p.Miesiac));
                return new PozycjaPlanuDto(p.Rok, p.Miesiac, p.Kwota, p.Umorzenie, p.WartoscNetto, ks.Rok, ks.Miesiac, zaksiegowane.Contains(ks));
            })],
            s.UtworzonoO)
        {
            SposobNabycia = s.SposobNabycia?.ToString(),
            PrzyczynaWykreslenia = s.PrzyczynaWykreslenia?.ToString(),
            NumerKsefZbycia = s.NumerKsefZbycia,
            KosztZbycia = s.KosztZbycia,
            WpisKpirZbyciaId = s.WpisKpirZbyciaId,
            OtwarcieDo = s.OtwarcieDo,
            OtwarcieUmorzenie = s.Otwarcie?.Umorzenie,
            OtwarcieWTymRoku = s.Otwarcie?.WTymRoku,
            OtwarcieKoszt = s.Otwarcie?.Koszt,
        };
    }
}

public sealed record SrodekTrwalyPodsumowanieDto(
    Guid Id, string NumerInwentarzowy, string Nazwa, string Rodzaj, string? SymbolKst, string Metoda, string MetodaEtykieta, decimal StawkaProc, DateOnly DataWprowadzenia,
    decimal Wartosc, decimal Umorzenie, decimal WartoscNetto, string Status)
{
    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    internal static SrodekTrwalyPodsumowanieDto Z(SrodekTrwaly s, ITranslator translator) => new(
        s.Id.Value, s.NumerInwentarzowy, s.Nazwa, s.Rodzaj.ToString(), s.SymbolKst, s.Metoda, translator.T($"st.metoda.{s.Metoda}"), s.StawkaProc, s.DataWprowadzenia,
        s.Wartosc, s.Umorzenie, s.WartoscNetto, s.Status.ToString());
}

/// <summary><paramref name="KosztPodatkowy"/> — część odpisu ujęta w księdze (mniejsza od kwoty odpisu, gdy ogranicza ją przepis).</summary>
public sealed record OdpisNaliczonyDto(Guid Id, string NumerInwentarzowy, string Nazwa, decimal Kwota, decimal KosztPodatkowy);

public sealed record OdpisPominietyDto(Guid Id, string NumerInwentarzowy, string Nazwa, string Kod, string Komunikat);

public sealed record NaliczenieAmortyzacjiDto(int Rok, int Miesiac, decimal Suma, Guid? WpisKpirId, IReadOnlyList<OdpisNaliczonyDto> Odpisy, IReadOnlyList<OdpisPominietyDto> Pominiete)
{
    /// <summary>Środki do sprawdzenia (np. samochód bez danych pojazdu) — odpis naliczono w całości.</summary>
    public IReadOnlyList<OdpisPominietyDto> Ostrzezenia { get; init; } = [];
}

public sealed record PlanRokuPozycjaDto(Guid Id, string NumerInwentarzowy, string Nazwa, IReadOnlyList<decimal> Miesiace, decimal Suma);

public sealed record PlanAmortyzacjiRokuDto(int Rok, IReadOnlyList<PlanRokuPozycjaDto> Pozycje, IReadOnlyList<decimal> Razem, decimal Suma);

public sealed record StawkaWykazuDto(string Pozycja, decimal Stawka, string Symbol, string Opis);

public sealed record KstDto(string Symbol, string Nazwa, IReadOnlyList<StawkaWykazuDto> Stawki);

public sealed record WariantMetodyDto(string Kod, string Etykieta, string Jednostka, int? MinMiesiecy, decimal? StalaStawkaProc);

public sealed record MetodaAmortyzacjiDto(
    string Kod, string Etykieta, string Jednostka, string Algorytm, IReadOnlyList<string> Rodzaje, bool StawkaZWykazu, decimal MaksWspolczynnik,
    IReadOnlyList<WariantMetodyDto> Warianty, IReadOnlyList<OswiadczenieDto> WymaganeOswiadczenia, decimal? MinWartosc, decimal? MaksWartosc);

/// <summary>Oświadczenie podatnika wymagane przez metodę (kod z reguły, etykieta przetłumaczona przez serwer).</summary>
public sealed record OswiadczenieDto(string Kod, string Etykieta);

// ---------- Wsparcie ----------

public static class SrodkiTrwaleSupport
{
    public const string TypZasobu = "srodek-trwaly";
    public const int MaksymalnaFrazaKst = 100;

    public static readonly Error NieIstnieje = Error.NotFound("st.nie_istnieje", "Środek trwały nie istnieje.");

    public static readonly Error OtwarcieWPrzyszlosci = Error.Validation("st.otwarcie_w_przyszlosci", "Stan otwarcia może obejmować tylko zakończone miesiące.",
        new Dictionary<string, string[]> { ["otwarcieDo"] = ["Podaj miesiąc, który już się skończył."] });

    public static readonly Error NumerZajety = Error.Conflict("st.numer_zajety", "Numer inwentarzowy jest już użyty w ewidencji.");

    public static DateOnly Dzis(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    internal static bool WPrzyszlosci(DaneSrodkaTrwalegoDto dane, TimeProvider time) =>
        dane.OtwarcieDo is { } d && Dzis(time) is var dzis && new DateOnly(d.Year, d.Month, 1) >= new DateOnly(dzis.Year, dzis.Month, 1);

    public static async Task<Result<(IReadOnlyList<MetodaAmortyzacji> Metody, IReadOnlyList<PozycjaWykazuStawek> Wykaz)>> SlownikiAsync(
        IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(data, ct).ConfigureAwait(false);
        var metody = zestaw.Get(SrodkiTrwaleRuleKeys.Metody);
        var wykaz = zestaw.Get(SrodkiTrwaleRuleKeys.WykazStawek);
        if (metody.IsFailure || wykaz.IsFailure)
        {
            return metody.IsFailure ? metody.Error : wykaz.Error;
        }

        var poprawne = SlownikKpir.Waliduj(metody.Value);
        return poprawne.IsFailure ? poprawne.Error : (metody.Value, wykaz.Value);
    }

    /// <summary>Kontekst walidacji karty na dzień wprowadzenia do ewidencji: metody, Wykaz, KŚT i (dla metod z limitem) wykorzystanie limitu roku odpisu.</summary>
    public static async Task<Result<KontekstAmortyzacji>> KontekstAsync(
        IRuleSetResolver reguly, IKlasyfikacjaKst kst, ISrodekTrwalyRepository srodki, DaneSrodkaTrwalegoDto dane, SrodekTrwalyId? pomin, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dane);
        // Metody wybranej przed przejściem na program nie zmienia się (art. 22h ust. 2), więc kartę ze stanem otwarcia sprawdzamy regułami z pierwszego miesiąca w programie.
        var dzien = dane.OtwarcieDo is { } o && new DateOnly(o.Year, o.Month, 1).AddMonths(1) is var start && start > dane.DataWprowadzenia ? start : dane.DataWprowadzenia;
        var slowniki = await SlownikiAsync(reguly, dzien, ct).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var kontekst = new KontekstAmortyzacji(slowniki.Value.Metody, slowniki.Value.Wykaz, kst.Istnieje);
        var metoda = slowniki.Value.Metody.FirstOrDefault(m => m.Kod == dane.Metoda?.Trim());
        if (metoda is not { LimitRoczny: true })
        {
            return kontekst;
        }

        if (dane.OtwarcieDo is not null)
        {
            // Odpis wykonano przed przejściem na program; limit tamtego roku rozliczono poza nim.
            return kontekst with { LimitRoczny = decimal.MaxValue };
        }

        var rok = (dane.MiesiacOdpisuJednorazowego ?? dane.DataWprowadzenia).Year;
        var limity = (await reguly.ForAsync(new DateOnly(rok, 1, 1), ct).ConfigureAwait(false)).Get(SrodkiTrwaleRuleKeys.LimityJednorazowe);
        var limit = limity.IsSuccess ? limity.Value.FirstOrDefault(l => l.Metoda == metoda.Kod)?.KwotaPln : null;
        var wykorzystano = await srodki.SumaJednorazowychAsync(metoda.Kod, rok, pomin, ct).ConfigureAwait(false);
        return kontekst with { LimitRoczny = limit, WykorzystanyLimit = wykorzystano };
    }
}

public sealed class DaneSrodkaTrwalegoDtoValidator : AbstractValidator<DaneSrodkaTrwalegoDto>
{
    public DaneSrodkaTrwalegoDtoValidator()
    {
        RuleFor(x => x.Rodzaj).IsInEnum().WithErrorCode("st.rodzaj").WithMessage("Rodzaj: SrodekTrwaly albo Wnip.");
        RuleFor(x => x.OkresOdpisow).IsInEnum().WithErrorCode("st.okres_odpisow").WithMessage("Okres odpisów: Miesieczny, Kwartalny albo Roczny.");
        RuleFor(x => x.SposobNabycia).IsInEnum().When(x => x.SposobNabycia is not null).WithErrorCode("st.sposob_nabycia").WithMessage("Sposób nabycia spoza listy.");
        RuleFor(x => x.DataNabycia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data nabycia: rok 2000–2200.");
        RuleFor(x => x.DataPrzyjecia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data przyjęcia: rok 2000–2200.");
        RuleFor(x => x.DataWprowadzenia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data wprowadzenia: rok 2000–2200.");
        RuleFor(x => x.OtwarcieDo).Must(d => d is null || KpirWalidacja.Data(d.Value)).WithErrorCode("kpir.data").WithMessage("Ostatni miesiąc odpisów: rok 2000–2200.");
        RuleFor(x => x.Oswiadczenia).Must(o => o is null || o.Count <= 10).WithMessage("Najwyżej 10 oświadczeń.");
    }
}

// ---------- Zapytania ----------

[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record EwidencjaSrodkowTrwalych(StatusSrodkaTrwalego? Status) : IQuery<IReadOnlyList<SrodekTrwalyPodsumowanieDto>>, ITenantScoped;

internal sealed class EwidencjaSrodkowTrwalychHandler(ISrodekTrwalyRepository srodki, ITranslator translator, ICustomFieldsService poleWlasne)
    : IRequestHandler<EwidencjaSrodkowTrwalych, Result<IReadOnlyList<SrodekTrwalyPodsumowanieDto>>>
{
    public async Task<Result<IReadOnlyList<SrodekTrwalyPodsumowanieDto>>> Handle(EwidencjaSrodkowTrwalych request, CancellationToken cancellationToken)
    {
        var lista = await srodki.ListAsync(request.Status, cancellationToken).ConfigureAwait(false);
        var wynik = new List<SrodekTrwalyPodsumowanieDto>(lista.Count);
        foreach (var s in lista)
        {
            wynik.Add(SrodekTrwalyPodsumowanieDto.Z(s, translator) with
            {
                PolaWlasne = await poleWlasne.ReadAsync(SrodekTrwalyPolaWlasne.EntityType, s, s.Id.Value, false, cancellationToken).ConfigureAwait(false),
            });
        }

        return wynik;
    }
}

[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record PobierzSrodekTrwaly(Guid Id) : IQuery<SrodekTrwalyDto>, ITenantScoped;

internal sealed class PobierzSrodekTrwalyHandler(ISrodekTrwalyRepository srodki, ITranslator translator, IKlasyfikacjaKst kst, ICustomFieldsService poleWlasne)
    : IRequestHandler<PobierzSrodekTrwaly, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(PobierzSrodekTrwaly request, CancellationToken cancellationToken) =>
        await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s
            ? SrodkiTrwaleSupport.NieIstnieje
            : SrodekTrwalyDto.Z(s, translator, kst) with
            {
                PolaWlasne = await poleWlasne.ReadAsync(SrodekTrwalyPolaWlasne.EntityType, s, s.Id.Value, true, cancellationToken).ConfigureAwait(false),
            };
}

/// <summary>Plan amortyzacji roku (art. 22n ust. 2 — odpisy wg miesięcy) dla wszystkich środków.</summary>
[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record PlanAmortyzacjiRoku(int Rok) : IQuery<PlanAmortyzacjiRokuDto>, ITenantScoped;

public sealed class PlanAmortyzacjiRokuValidator : AbstractValidator<PlanAmortyzacjiRoku>
{
    public PlanAmortyzacjiRokuValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
}

internal sealed class PlanAmortyzacjiRokuHandler(ISrodekTrwalyRepository srodki) : IRequestHandler<PlanAmortyzacjiRoku, Result<PlanAmortyzacjiRokuDto>>
{
    public async Task<Result<PlanAmortyzacjiRokuDto>> Handle(PlanAmortyzacjiRoku request, CancellationToken cancellationToken) =>
        await PlanAsync(srodki, request.Rok, cancellationToken).ConfigureAwait(false);

    public static async Task<PlanAmortyzacjiRokuDto> PlanAsync(ISrodekTrwalyRepository srodki, int rok, CancellationToken cancellationToken)
    {
        var pozycje = new List<PlanRokuPozycjaDto>();
        foreach (var s in await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false))
        {
            var miesiace = new decimal[12];
            foreach (var p in s.Plan().Where(p => p.Rok == rok))
            {
                miesiace[p.Miesiac - 1] += p.Kwota;
            }

            if (miesiace.Any(k => k != 0m))
            {
                pozycje.Add(new PlanRokuPozycjaDto(s.Id.Value, s.NumerInwentarzowy, s.Nazwa, miesiace, miesiace.Sum()));
            }
        }

        var razem = Enumerable.Range(0, 12).Select(i => pozycje.Sum(p => p.Miesiace[i])).ToList();
        return new PlanAmortyzacjiRokuDto(rok, pozycje, razem, razem.Sum());
    }
}

/// <summary>Wyszukiwanie w KŚT (symbol lub nazwa) ze stawkami z Wykazu obowiązującymi w danym dniu.</summary>
[RequiresPermission("srodki-trwale.odczyt")]
[AllowApiKey]
public sealed record SzukajKst(string? Q, DateOnly? NaDzien) : IQuery<IReadOnlyList<KstDto>>, ITenantScoped;

public sealed class SzukajKstValidator : AbstractValidator<SzukajKst>
{
    public SzukajKstValidator()
    {
        RuleFor(x => x.Q).MaximumLength(SrodkiTrwaleSupport.MaksymalnaFrazaKst);
        RuleFor(x => x.NaDzien).Must(d => d is null || KpirWalidacja.Data(d.Value)).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
    }
}

internal sealed class SzukajKstHandler(IKlasyfikacjaKst kst, IRuleSetResolver reguly, TimeProvider time) : IRequestHandler<SzukajKst, Result<IReadOnlyList<KstDto>>>
{
    public async Task<Result<IReadOnlyList<KstDto>>> Handle(SzukajKst request, CancellationToken cancellationToken)
    {
        var slowniki = await SrodkiTrwaleSupport.SlownikiAsync(reguly, request.NaDzien ?? SrodkiTrwaleSupport.Dzis(time), cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var q = request.Q?.Trim() ?? string.Empty;
        return Result<IReadOnlyList<KstDto>>.Success(
        [
            .. kst.Pozycje
                .Where(p => q.Length == 0 || p.Symbol.StartsWith(q, StringComparison.Ordinal) || p.Nazwa.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(50)
                .Select(p => new KstDto(p.Symbol, p.Nazwa, [.. PozycjaWykazuStawek.Dla(slowniki.Value.Wykaz, p.Symbol).Select(w => new StawkaWykazuDto(w.Pozycja, w.Stawka, w.Symbol, w.Opis))])),
        ]);
    }
}

/// <summary>Metody amortyzacji obowiązujące w danym dniu (domyślnie dziś) — słownik formularza karty.</summary>
[RequiresPermission("srodki-trwale.odczyt")]
public sealed record MetodyAmortyzacji(DateOnly? NaDzien) : IQuery<IReadOnlyList<MetodaAmortyzacjiDto>>, ITenantScoped;

internal sealed class MetodyAmortyzacjiHandler(IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
    : IRequestHandler<MetodyAmortyzacji, Result<IReadOnlyList<MetodaAmortyzacjiDto>>>
{
    public async Task<Result<IReadOnlyList<MetodaAmortyzacjiDto>>> Handle(MetodyAmortyzacji request, CancellationToken cancellationToken)
    {
        var slowniki = await SrodkiTrwaleSupport.SlownikiAsync(reguly, request.NaDzien ?? SrodkiTrwaleSupport.Dzis(time), cancellationToken).ConfigureAwait(false);
        return slowniki.IsFailure
            ? slowniki.Error
            : Result<IReadOnlyList<MetodaAmortyzacjiDto>>.Success(
            [
                .. slowniki.Value.Metody.Select(m => new MetodaAmortyzacjiDto(
                    m.Kod, translator.T($"st.metoda.{m.Kod}"), m.Jednostka, m.Algorytm.ToString(), [.. m.Rodzaje.Select(r => r.ToString())], m.StawkaZWykazu, m.MaksWspolczynnik,
                    [.. (m.Warianty ?? []).Select(w => new WariantMetodyDto(w.Kod, translator.T($"st.wariant.{w.Kod}"), w.Jednostka, w.MinMiesiecy, w.StalaStawkaProc))],
                    [.. (m.WymaganeOswiadczenia ?? []).Select(o => new OswiadczenieDto(o, translator.T($"st.oswiadczenie.{o}")))], m.MinWartosc, m.MaksWartosc)),
            ]);
    }
}

// ---------- Komendy ----------

[RequiresPermission("srodki-trwale.edycja")]
[AllowApiKey]
public sealed record PrzyjmijSrodekTrwaly(DaneSrodkaTrwalegoDto Dane) : ICommand<SrodekTrwalyDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class PrzyjmijSrodekTrwalyValidator : AbstractValidator<PrzyjmijSrodekTrwaly>
{
    public PrzyjmijSrodekTrwalyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneSrodkaTrwalegoDtoValidator());
}

internal sealed class PrzyjmijSrodekTrwalyHandler(
    ISrodekTrwalyRepository srodki, IRuleSetResolver reguly, IKlasyfikacjaKst kst, ITranslator translator, ITenantContext tenant, IIdGenerator ids, TimeProvider time,
    ICustomFieldsService poleWlasne, IUlgaFirmyRepository ulgi)
    : IRequestHandler<PrzyjmijSrodekTrwaly, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(PrzyjmijSrodekTrwaly request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var kontekst = await SrodkiTrwaleSupport.KontekstAsync(reguly, kst, srodki, request.Dane, null, cancellationToken).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        if (SrodkiTrwaleSupport.WPrzyszlosci(request.Dane, time))
        {
            return SrodkiTrwaleSupport.OtwarcieWPrzyszlosci;
        }

        var srodek = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(ids.NewId()), tenantId, request.Dane.DoDomeny(), kontekst.Value, time.GetUtcNow());
        if (srodek.IsFailure)
        {
            return srodek.Error;
        }

        if (await srodki.NumerZajetyAsync(srodek.Value.NumerInwentarzowy, null, cancellationToken).ConfigureAwait(false))
        {
            return SrodkiTrwaleSupport.NumerZajety;
        }

        srodki.Add(srodek.Value);
        srodek.Value.UwzglednijZawieszenia(await ulgi.ListAsync(cancellationToken).ConfigureAwait(false));
        var pola = await poleWlasne.ApplyAsync(SrodekTrwalyPolaWlasne.EntityType, srodek.Value, srodek.Value.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : SrodekTrwalyDto.Z(srodek.Value, translator, kst) with
            {
                PolaWlasne = await poleWlasne.ReadAsync(SrodekTrwalyPolaWlasne.EntityType, srodek.Value, srodek.Value.Id.Value, true, cancellationToken).ConfigureAwait(false),
            };
    }
}

[RequiresPermission("srodki-trwale.edycja")]
[AllowApiKey]
public sealed record ZmienSrodekTrwaly(Guid Id, DaneSrodkaTrwalegoDto Dane) : ICommand<SrodekTrwalyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienSrodekTrwalyValidator : AbstractValidator<ZmienSrodekTrwaly>
{
    public ZmienSrodekTrwalyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneSrodkaTrwalegoDtoValidator());
}

internal sealed class ZmienSrodekTrwalyHandler(
    ISrodekTrwalyRepository srodki, IRuleSetResolver reguly, IKlasyfikacjaKst kst, ITranslator translator, ICustomFieldsService poleWlasne, TimeProvider time)
    : IRequestHandler<ZmienSrodekTrwaly, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(ZmienSrodekTrwaly request, CancellationToken cancellationToken)
    {
        if (await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        var kontekst = await SrodkiTrwaleSupport.KontekstAsync(reguly, kst, srodki, request.Dane, s.Id, cancellationToken).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return kontekst.Error;
        }

        if (SrodkiTrwaleSupport.WPrzyszlosci(request.Dane, time))
        {
            return SrodkiTrwaleSupport.OtwarcieWPrzyszlosci;
        }

        var wynik = s.Zmien(request.Dane.DoDomeny(), kontekst.Value);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (await srodki.NumerZajetyAsync(s.NumerInwentarzowy, s.Id, cancellationToken).ConfigureAwait(false))
        {
            return SrodkiTrwaleSupport.NumerZajety;
        }

        var pola = await poleWlasne.ApplyAsync(SrodekTrwalyPolaWlasne.EntityType, s, s.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure
            ? pola.Error
            : SrodekTrwalyDto.Z(s, translator, kst) with
            {
                PolaWlasne = await poleWlasne.ReadAsync(SrodekTrwalyPolaWlasne.EntityType, s, s.Id.Value, true, cancellationToken).ConfigureAwait(false),
            };
    }
}

[RequiresPermission("srodki-trwale.edycja")]
public sealed record UsunSrodekTrwaly(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSrodekTrwalyHandler(ISrodekTrwalyRepository srodki) : IRequestHandler<UsunSrodekTrwaly, Result>
{
    public async Task<Result> Handle(UsunSrodekTrwaly request, CancellationToken cancellationToken)
    {
        if (await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        var mozna = s.MoznaUsunac();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        srodki.Remove(s);
        return Result.Success();
    }
}

/// <summary>Zwiększenie wartości początkowej (ulepszenie — art. 22g ust. 17); odpisy od nowej wartości od miesiąca następnego.</summary>
[RequiresPermission("srodki-trwale.edycja")]
public sealed record ZwiekszWartoscSrodkaTrwalego(Guid Id, DateOnly Data, decimal Kwota, string? Opis) : ICommand<SrodekTrwalyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZwiekszWartoscSrodkaTrwalegoValidator : AbstractValidator<ZwiekszWartoscSrodkaTrwalego>
{
    public ZwiekszWartoscSrodkaTrwalegoValidator() =>
        RuleFor(x => x.Data).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.");
}

internal sealed class ZwiekszWartoscSrodkaTrwalegoHandler(ISrodekTrwalyRepository srodki, ITranslator translator, IKlasyfikacjaKst kst)
    : IRequestHandler<ZwiekszWartoscSrodkaTrwalego, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(ZwiekszWartoscSrodkaTrwalego request, CancellationToken cancellationToken)
    {
        if (await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        var wynik = s.ZwiekszWartosc(request.Data, request.Kwota, request.Opis);
        return wynik.IsFailure ? wynik.Error : SrodekTrwalyDto.Z(s, translator, kst);
    }
}

/// <summary>Likwidacja albo sprzedaż środka: odpisy do końca miesiąca zbycia (art. 22h ust. 1 pkt 1), dalej żadnych.</summary>
[RequiresPermission("srodki-trwale.edycja")]
public sealed record ZbyjSrodekTrwaly(Guid Id, DateOnly Data, bool Sprzedaz, string? Opis, PrzyczynaWykresleniaSrodka? Przyczyna = null, string? NumerKsef = null) : ICommand<SrodekTrwalyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZbyjSrodekTrwalyValidator : AbstractValidator<ZbyjSrodekTrwaly>
{
    public ZbyjSrodekTrwalyValidator()
    {
        RuleFor(x => x.Data).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.");
        RuleFor(x => x.Przyczyna).IsInEnum().When(x => x.Przyczyna is not null).WithErrorCode("st.przyczyna").WithMessage("Przyczyna spoza listy.");
        RuleFor(x => x.NumerKsef).MaximumLength(SrodekTrwaly.MaksymalnaDlugoscNumeruKsef);
    }
}

internal sealed class ZbyjSrodekTrwalyHandler(ISrodekTrwalyRepository srodki, ITranslator translator, IKlasyfikacjaKst kst)
    : IRequestHandler<ZbyjSrodekTrwaly, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(ZbyjSrodekTrwaly request, CancellationToken cancellationToken)
    {
        if (await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        var wynik = s.Zbyj(request.Data, request.Sprzedaz, request.Opis, request.Przyczyna, request.NumerKsef);
        return wynik.IsFailure ? wynik.Error : SrodekTrwalyDto.Z(s, translator, kst);
    }
}

/// <summary>
/// Naliczenie odpisów za miesiąc (idempotentne per środek i miesiąc): zbiorczy zapis księgi w buforze z sumą odpisów w kolumnie z reguły
/// <c>st.ksiegowanie_amortyzacji</c> (wzór: <see cref="Kpir.WpiszSpisDoKsiegi"/>). Odpis, którego zapis usunięto z bufora, trafia do nowego zapisu.
/// Okres księgi musi być otwarty; środki z zaległym odpisem są pomijane z informacją.
/// </summary>
[RequiresPermission("srodki-trwale.amortyzacja")]
[AllowApiKey]
public sealed record NaliczOdpisyAmortyzacyjne(int Rok, int Miesiac) : ICommand<NaliczenieAmortyzacjiDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class NaliczOdpisyAmortyzacyjneValidator : AbstractValidator<NaliczOdpisyAmortyzacyjne>
{
    public NaliczOdpisyAmortyzacyjneValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres").WithMessage("Miesiąc 1–12.");
    }
}

internal sealed class NaliczOdpisyAmortyzacyjneHandler(
    ISrodekTrwalyRepository srodki, ZapisKosztowSrodkow zapis, ITranslator translator, ITenantContext tenant, TimeProvider time, IEnumerable<IOgraniczenieAmortyzacji> ograniczenia)
    : IRequestHandler<NaliczOdpisyAmortyzacyjne, Result<NaliczenieAmortyzacjiDto>>
{
    public async Task<Result<NaliczenieAmortyzacjiDto>> Handle(NaliczOdpisyAmortyzacyjne request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var m = new MiesiacAmortyzacji(request.Rok, request.Miesiac);
        if (m > MiesiacAmortyzacji.Z(SrodkiTrwaleSupport.Dzis(time)))
        {
            return Error.BusinessRule("st.miesiac_w_przyszlosci", "Odpisy nalicza się za miesiąc bieżący lub wcześniejszy.");
        }

        var miejsce = await zapis.PrzygotujAsync(m.Ostatni, cancellationToken).ConfigureAwait(false);
        if (miejsce.IsFailure)
        {
            return miejsce.Error;
        }

        var nowe = new List<(SrodekTrwaly Srodek, decimal Kwota, decimal Koszt)>();
        var ponowne = new List<(SrodekTrwaly Srodek, decimal Kwota, decimal Koszt)>();
        var pominiete = new List<OdpisPominietyDto>();
        var ostrzezenia = new List<OdpisPominietyDto>();
        var doNaliczenia = await srodki.DoAmortyzacjiAsync(new DateOnly(m.Rok, m.Miesiac, 1), cancellationToken).ConfigureAwait(false);
        var limity = new Dictionary<Guid, OgraniczenieOdpisu>();
        foreach (var o in ograniczenia)
        {
            foreach (var (id, ograniczenie) in await o.DlaAsync(doNaliczenia, new DateOnly(m.Rok, m.Miesiac, 1).AddMonths(1).AddDays(-1), cancellationToken).ConfigureAwait(false))
            {
                limity[id] = ograniczenie;
            }
        }

        OdpisPominietyDto Uwaga(SrodekTrwaly s, Error e) => new(s.Id.Value, s.NumerInwentarzowy, s.Nazwa, e.Code, translator.Translate(e));

        foreach (var s in doNaliczenia)
        {
            if (s.Odpisy.FirstOrDefault(o => o.Okres == m) is { } istniejacy)
            {
                if (!await zapis.IstniejeAsync(istniejacy.WpisKpirId, cancellationToken).ConfigureAwait(false))
                {
                    ponowne.Add((s, istniejacy.Kwota, istniejacy.KosztPodatkowy));
                }

                continue;
            }

            var kwota = s.DoZaksiegowania(m);
            if (kwota.IsFailure)
            {
                pominiete.Add(Uwaga(s, kwota.Error));
            }
            else if (kwota.Value is { } k)
            {
                var ograniczenie = limity.GetValueOrDefault(s.Id.Value);
                if (ograniczenie?.Blad is { } blad)
                {
                    pominiete.Add(Uwaga(s, blad));
                    continue;
                }

                if (ograniczenie?.Ostrzezenie is { } ostrzezenie)
                {
                    ostrzezenia.Add(Uwaga(s, ostrzezenie));
                }

                nowe.Add((s, k, ograniczenie?.Koszt(k, s) ?? k));
            }
        }

        var wszystkie = nowe.Concat(ponowne).OrderBy(x => x.Srodek.NumerInwentarzowy, StringComparer.Ordinal).ToList();
        var suma = wszystkie.Sum(x => x.Koszt);
        if (wszystkie.Count == 0)
        {
            return new NaliczenieAmortyzacjiDto(m.Rok, m.Miesiac, 0m, null, [], pominiete);
        }

        var tekst = translator.T("st.opis_wpisu", new Dictionary<string, object?> { ["miesiac"] = $"{m.Miesiac:00}/{m.Rok}", ["liczba"] = wszystkie.Count });
        var wpis = zapis.Utworz(miejsce.Value, tenantId, tekst, suma);
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        foreach (var (s, k, koszt) in nowe)
        {
            var dodano = s.DodajOdpis(m, k, wpis.Value.Id.Value, koszt);
            if (dodano.IsFailure)
            {
                return dodano.Error;
            }
        }

        foreach (var (s, _, _) in ponowne)
        {
            s.PowiazOdpis(m, wpis.Value.Id.Value);
        }

        zapis.Dodaj(wpis.Value);
        return new NaliczenieAmortyzacjiDto(
            m.Rok, m.Miesiac, suma, wpis.Value.Id.Value, [.. wszystkie.Select(x => new OdpisNaliczonyDto(x.Srodek.Id.Value, x.Srodek.NumerInwentarzowy, x.Srodek.Nazwa, x.Kwota, x.Koszt))], pominiete)
        {
            Ostrzezenia = ostrzezenia,
        };
    }
}
