using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Wyciagi;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Transakcje z zaimportowanych wyciągów, wg daty księgowania. Numerów rachunków kontrahentów źródło nie podaje.</summary>
internal sealed class TransakcjeBankoweZrodlo(ITransakcjaBankowaRepository transakcje, ITranslator translator) : ReportSource<TransakcjaBankowa>(translator)
{
    public override string Code => "wyciagi";

    public override string RequiredPermission => "wyciagi.odczyt";

    public override string? PeriodField => "dataKsiegowania";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("dataKsiegowania", t => t.DataKsiegowania),
        Tekst("kontrahent", t => t.KontrahentNazwa),
        Tekst("tytul", t => t.Tytul),
        Tekst("stan", t => t.Stan.ToString(), Opcje<StanTransakcji>("wyciagi.stan")),
        Tekst("waluta", t => t.Waluta),
        Kwota("kwota", t => t.Kwota),
        Kwota("wplyw", t => t.Kwota > 0m ? t.Kwota : null),
        Kwota("wydatek", t => t.Kwota < 0m ? -t.Kwota : null),
    ]);

    protected override Task<IReadOnlyList<TransakcjaBankowa>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        transakcje.SearchAsync(new KryteriaTransakcji(null, null, query.From, query.To, null, null, null, null, null, 0, query.MaxRows), cancellationToken);
}
