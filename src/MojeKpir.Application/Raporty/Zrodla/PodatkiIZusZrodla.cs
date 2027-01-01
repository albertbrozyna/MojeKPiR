using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.Vat;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Zatwierdzone składki ZUS; z korekt liczy się ostatnia wersja miesiąca.</summary>
internal sealed class SkladkiZusZrodlo(IZusRepository zus, ITranslator translator) : ReportSource<SkladkiZus>(translator)
{
    public override string Code => "zus.skladki";

    public override string RequiredPermission => "zus.odczyt";

    public override string? PeriodField => "miesiac";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("miesiac", s => s.Miesiac),
        new Pole(new ReportSourceField("wersja", Etykieta("wersja"), ReportColumnType.Whole), s => s.Wersja),
        Zlote("emerytalna", s => s.Kwoty.Spoleczne.Emerytalna),
        Zlote("rentowa", s => s.Kwoty.Spoleczne.Rentowa),
        Zlote("chorobowa", s => s.Kwoty.Spoleczne.Chorobowa),
        Zlote("wypadkowa", s => s.Kwoty.Spoleczne.Wypadkowa),
        Zlote("spoleczne", s => s.Kwoty.Spoleczne.Razem),
        Zlote("fundusze", s => s.Kwoty.Spoleczne.Fundusze),
        Zlote("zdrowotna", s => s.Kwoty.Zdrowotna),
        Zlote("razem", s => s.Razem),
    ]);

    protected override async Task<IReadOnlyList<SkladkiZus>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await zus.SkladkiAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.Miesiac.WOkresie(query)).GroupBy(s => s.Miesiac).Select(g => g.MaxBy(s => s.Wersja)!)];
}

/// <summary>Wpłaty do ZUS z podziałem na rodzaje składek.</summary>
internal sealed class WplatyZusZrodlo(IZusRepository zus, ITranslator translator) : ReportSource<PlatnoscZus>(translator)
{
    public override string Code => "zus.wplaty";

    public override string RequiredPermission => "zus.odczyt";

    public override string? PeriodField => "data";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("data", p => p.Data),
        Data("miesiac", p => p.Miesiac),
        Tekst("rodzaj", p => p.Rodzaj.ToString(), Opcje<RodzajPlatnosciZus>("zus.rodzaj_platnosci")),
        Zlote("kwota", p => p.Kwota),
        Zlote("spoleczne", p => p.Spoleczne),
        Zlote("zdrowotna", p => p.Zdrowotna),
        Zlote("fundusze", p => p.Fundusze),
        Tekst("opis", p => p.Opis),
    ]);

    protected override async Task<IReadOnlyList<PlatnoscZus>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false)).Where(p => p.Data.WDniach(query))];
}

/// <summary>Zatwierdzone zaliczki PIT, ostatnia wersja okresu. Kwoty narastające od początku roku nie mają sumy.</summary>
internal sealed class ZaliczkiPitZrodlo(IPitRepository pit, ITranslator translator) : ReportSource<ZaliczkiPitZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(ZaliczkaPit Zaliczka, DateOnly KoniecOkresu);

    public override string Code => "pit.zaliczki";

    public override string RequiredPermission => "pit.odczyt";

    public override string? PeriodField => "koniecOkresu";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("koniecOkresu", r => r.KoniecOkresu),
        Tekst("okres", r => r.Zaliczka.Okres),
        new Pole(new ReportSourceField("wersja", Etykieta("wersja"), ReportColumnType.Whole), r => r.Zaliczka.Wersja),
        Narastajaco("przychodNarastajaco", r => r.Zaliczka.Kwoty.Przychod),
        Narastajaco("kosztyNarastajaco", r => r.Zaliczka.Kwoty.Koszty),
        Narastajaco("dochodNarastajaco", r => r.Zaliczka.Kwoty.Dochod),
        Narastajaco("podatekNarastajaco", r => r.Zaliczka.Kwoty.Podatek),
        Zlote("doWplaty", r => r.Zaliczka.Zaliczka),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var wynik = new List<Rekord>();
        for (var rok = query.From!.Value.Year; rok <= query.To!.Value.Year; rok++)
        {
            wynik.AddRange((await pit.ZaliczkiAsync(rok, cancellationToken).ConfigureAwait(false)).GroupBy(z => z.Okres).Select(g => g.MaxBy(z => z.Wersja)!)
                .Select(z => new Rekord(z, LiczeniePit.Parsuj(z.Okres)!.Value.Koniec)).Where(r => r.KoniecOkresu.WDniach(query)).OrderBy(r => r.KoniecOkresu));
        }

        return wynik;
    }

    private Pole Narastajaco(string klucz, Func<Rekord, object?> wartosc) => new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Money), wartosc);
}

/// <summary>Zatwierdzony ryczałt za okres, ostatnia wersja. Kwoty narastające od początku roku nie mają sumy.</summary>
internal sealed class RyczaltOkresyZrodlo(IServiceProvider services, ITranslator translator) : ReportSource<RyczaltOkresu>(translator)
{
    public override string Code => "ryczalt.okresy";

    public override string RequiredPermission => "ryczalt.odczyt";

    public override string? PeriodField => "koniecOkresu";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("koniecOkresu", r => r.KoniecOkresu),
        Tekst("okres", r => r.Okres),
        new Pole(new ReportSourceField("wersja", Etykieta("wersja"), ReportColumnType.Whole), r => r.Wersja),
        new Pole(new ReportSourceField("przychodNarastajaco", Etykieta("przychodNarastajaco"), ReportColumnType.Money), r => r.Kwoty.Przychod),
        new Pole(new ReportSourceField("podatekNarastajaco", Etykieta("podatekNarastajaco"), ReportColumnType.Money), r => r.Kwoty.Podatek),
        Zlote("doWplaty", r => r.Kwota),
    ]);

    protected override async Task<IReadOnlyList<RyczaltOkresu>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var ryczalt = services.GetRequiredService<IRyczaltRepository>();
        var wynik = new List<RyczaltOkresu>();
        for (var rok = query.From!.Value.Year; rok <= query.To!.Value.Year; rok++)
        {
            wynik.AddRange((await ryczalt.ZatwierdzoneAsync(rok, cancellationToken).ConfigureAwait(false)).GroupBy(r => r.Okres).Select(g => g.MaxBy(r => r.Wersja)!)
                .Where(r => r.KoniecOkresu.WDniach(query)).OrderBy(r => r.KoniecOkresu));
        }

        return wynik;
    }
}

/// <summary>Wpłaty podatku dochodowego: zaliczki, ryczałt i dopłata roczna.</summary>
internal sealed class WplatyPitZrodlo(IPitRepository pit, ITranslator translator) : ReportSource<WplataPit>(translator)
{
    public override string Code => "pit.wplaty";

    public override string RequiredPermission => "pit.odczyt";

    public override string? PeriodField => "data";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Pole>>([Data("data", w => w.Data), Tekst("okres", w => w.Okres), Zlote("kwota", w => w.Kwota), Tekst("opis", w => w.Opis)]);

    protected override async Task<IReadOnlyList<WplataPit>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await pit.WplatyAsync(cancellationToken).ConfigureAwait(false)).Where(w => w.Data.WDniach(query))];
}

/// <summary>Wpłaty VAT do urzędu skarbowego.</summary>
internal sealed class WplatyVatZrodlo(IWplatyVatRepository wplaty, ITranslator translator) : ReportSource<WplataVat>(translator)
{
    public override string Code => "vat.wplaty";

    public override string RequiredPermission => "vat.odczyt";

    public override string? PeriodField => "data";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Pole>>([Data("data", w => w.Data), Tekst("okres", w => w.Okres), Zlote("kwota", w => w.Kwota), Tekst("opis", w => w.Opis)]);

    protected override async Task<IReadOnlyList<WplataVat>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await wplaty.WszystkieAsync(cancellationToken).ConfigureAwait(false)).Where(w => w.Data.WDniach(query))];
}
