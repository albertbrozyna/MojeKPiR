using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Zaksięgowane zapisy KPiR; kwoty i teksty wg pól wzoru księgi obowiązującego dziś.</summary>
internal sealed class KpirZrodlo(IWpisKpirRepository wpisy, IRuleSetResolver reguly, IBusinessCalendar kalendarz, ITranslator translator) : ReportSource<WpisKpir>(translator)
{
    public override string Code => "kpir";

    public override string RequiredPermission => "kpir.odczyt";

    public override string? PeriodField => "dataZdarzenia";

    protected override async Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken)
    {
        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        IEnumerable<PoleKpir> pola = wzor.IsSuccess ? wzor.Value.Pola.OrderBy(p => p.Kolumna).ThenBy(p => p.Kod, StringComparer.Ordinal) : [];
        return
        [
            Data("dataZdarzenia", w => w.DataZdarzenia),
            new Pole(new ReportSourceField("lp", Etykieta("lp"), ReportColumnType.Whole), w => w.Lp),
            .. pola.Where(p => p.Rodzaj is not (RodzajPolaKpir.LiczbaPorzadkowa or RodzajPolaKpir.Data)).Select(p => p.Rodzaj == RodzajPolaKpir.Kwota
                ? new Pole(new ReportSourceField(p.Kod, Translator.T($"kpir.pole.{p.Kod}"), ReportColumnType.Money, Summable: true), w => w.Kwoty.TryGetValue(p.Kod, out var k) ? k : null)
                : new Pole(new ReportSourceField(p.Kod, Translator.T($"kpir.pole.{p.Kod}"), ReportColumnType.Text), w => w.Teksty.GetValueOrDefault(p.Kod))),
        ];
    }

    protected override async Task<IReadOnlyList<WpisKpir>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var wynik = new List<WpisKpir>();
        for (var rok = query.From!.Value.Year; rok <= query.To!.Value.Year && wynik.Count <= query.MaxRows; rok++)
        {
            var miesiacDo = rok == query.To.Value.Year ? query.To.Value.Month : 12;
            wynik.AddRange((await wpisy.ZaksiegowaneAsync(rok, miesiacDo, cancellationToken).ConfigureAwait(false))
                .Where(w => w.DataZdarzenia >= query.From && w.DataZdarzenia <= query.To).OrderBy(w => w.Lp));
        }

        return wynik;
    }
}

/// <summary>Zaksięgowane zapisy ewidencji przychodów ryczałtu; wiersz na stawkę.</summary>
internal sealed class RyczaltZrodlo(IServiceProvider services, ITranslator translator) : ReportSource<RyczaltZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(WpisEwidencji Wpis, string Stawka, decimal Kwota);

    public override string Code => "ryczalt";

    public override string RequiredPermission => "ryczalt.odczyt";

    public override string? PeriodField => "dataPrzychodu";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("dataPrzychodu", r => r.Wpis.DataPrzychodu),
        Data("dataWpisu", r => r.Wpis.DataWpisu),
        new Pole(new ReportSourceField("lp", Etykieta("lp"), ReportColumnType.Whole), r => r.Wpis.Lp),
        Tekst("numer", r => r.Wpis.NumerDowodu),
        Tekst("identyfikator", r => r.Wpis.IdentyfikatorKontrahenta is { } i ? r.Wpis.KodKraju + i : null),
        Tekst("stawkaRyczaltu", r => r.Stawka),
        Zlote("przychod", r => r.Kwota),
        Tekst("uwagi", r => r.Wpis.Uwagi),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var ewidencja = services.GetRequiredService<IEwidencjaPrzychodowRepository>();
        var wynik = new List<Rekord>();
        for (var rok = query.From!.Value.Year; rok <= query.To!.Value.Year && wynik.Count <= query.MaxRows; rok++)
        {
            wynik.AddRange((await ewidencja.ZaksiegowaneAsync(rok, cancellationToken).ConfigureAwait(false))
                .Where(w => w.DataPrzychodu >= query.From && w.DataPrzychodu <= query.To)
                .SelectMany(w => w.Kolumny.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new Rekord(w, k.Key.Replace('_', ',') + "%", k.Value))));
        }

        return wynik;
    }
}

/// <summary>Zapisy ujęte w ewidencji VAT, wiersz na stawkę; okres działa wg miesiąca ujęcia.</summary>
internal sealed class VatZrodlo(IVatRepository vat, ITranslator translator) : ReportSource<VatZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(ZapisVat Zapis, StawkaZapisuVat Stawka);

    public override string Code => "vat";

    public override string RequiredPermission => "vat.odczyt";

    public override string? PeriodField => "miesiacUjecia";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("miesiacUjecia", r => r.Zapis.Miesiac),
        Data("dataVat", r => r.Zapis.DataVat),
        Data("dataWystawienia", r => r.Zapis.DataWystawienia),
        Tekst("rejestr", r => r.Zapis.Rejestr.ToString(), Opcje<RejestrVat>("vat.rejestr")),
        Tekst("rodzajZapisu", r => r.Zapis.Rodzaj.ToString(), Opcje<RodzajZapisuVat>("vat.rodzaj")),
        Tekst("numer", r => r.Zapis.Numer),
        Tekst("numerKsef", r => r.Zapis.NumerKsef),
        Tekst("kontrahent", r => r.Zapis.Kontrahent?.Nazwa),
        Tekst("nip", r => r.Zapis.Kontrahent?.Nip),
        Tekst("stawkaVat", r => r.Stawka.Stawka),
        TakNie("srodkiTrwale", r => r.Stawka.SrodkiTrwale),
        Zlote("nettoPln", r => r.Stawka.Netto),
        Zlote("vatPln", r => r.Stawka.Vat),
        Zlote("vatOdliczony", r => r.Stawka.Odliczenie),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await vat.UjeteAsync(OkresyVat.PoczatekMiesiaca(query.From!.Value), query.To!.Value, cancellationToken).ConfigureAwait(false))
            .SelectMany(z => z.Stawki.Select(s => new Rekord(z, s)))];
}
