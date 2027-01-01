using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Karty ewidencji środków trwałych i WNiP — stan na dziś, także po zbyciu.</summary>
internal sealed class SrodkiTrwaleZrodlo(ISrodekTrwalyRepository srodki, ITranslator translator) : ReportSource<SrodekTrwaly>(translator)
{
    public override string Code => "srodki_trwale";

    public override string RequiredPermission => "srodki-trwale.odczyt";

    public override string? PeriodField => null;

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Tekst("numerInwentarzowy", s => s.NumerInwentarzowy),
        Tekst("nazwa", s => s.Nazwa),
        Tekst("rodzaj", s => s.Rodzaj.ToString(),
            [new(nameof(RodzajSrodkaTrwalego.SrodekTrwaly), Translator.T("st.rodzaj.srodek_trwaly")), new(nameof(RodzajSrodkaTrwalego.Wnip), Translator.T("st.rodzaj.wnip"))]),
        Tekst("symbolKst", s => s.SymbolKst),
        Tekst("status", s => s.Status.ToString(), [.. Enum.GetNames<StatusSrodkaTrwalego>().Select(n => new ReportParameterOption(n, Translator.T($"st.status.{n.ToLowerInvariant()}")))]),
        Data("dataNabycia", s => s.DataNabycia),
        Data("dataPrzyjecia", s => s.DataPrzyjecia),
        Data("dataZbycia", s => s.DataZbycia),
        Liczba("stawkaProc", s => s.StawkaProc, sumowalne: false),
        Zlote("wartoscPoczatkowa", s => s.WartoscPoczatkowa),
        Zlote("wartoscPoZmianach", s => s.Wartosc),
        Zlote("umorzenie", s => s.Umorzenie),
        Zlote("wartoscNieumorzona", s => s.WartoscNetto),
    ]);

    protected override Task<IReadOnlyList<SrodekTrwaly>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) => srodki.ListAsync(null, cancellationToken);
}

/// <summary>Zaksięgowane odpisy amortyzacyjne; okres działa wg miesiąca, który odpis kończy. Umorzenie ze stanu otwarcia nie jest odpisem.</summary>
internal sealed class OdpisyZrodlo(ISrodekTrwalyRepository srodki, ITranslator translator) : ReportSource<OdpisyZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(SrodekTrwaly Srodek, OdpisAmortyzacyjny Odpis)
    {
        public DateOnly Miesiac => new(Odpis.Rok, Odpis.Miesiac, 1);
    }

    public override string Code => "srodki_trwale.odpisy";

    public override string RequiredPermission => "srodki-trwale.odczyt";

    public override string? PeriodField => "miesiac";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("miesiac", r => r.Miesiac),
        Tekst("numerInwentarzowy", r => r.Srodek.NumerInwentarzowy),
        Tekst("nazwa", r => r.Srodek.Nazwa),
        Tekst("symbolKst", r => r.Srodek.SymbolKst),
        Zlote("odpis", r => r.Odpis.Kwota),
        Zlote("kosztPodatkowy", r => r.Odpis.KosztPodatkowy),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false)).SelectMany(s => s.Odpisy.Select(o => new Rekord(s, o)))
            .Where(r => r.Miesiac.WOkresie(query)).OrderBy(r => r.Miesiac)];
}
