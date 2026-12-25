using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Należności i zobowiązania — stan na dziś, wszystkie daty dokumentów (dlatego bez okresu; daty można filtrować).</summary>
internal sealed class RozrachunkiZrodlo(IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz, ITranslator translator) : ReportSource<Rozrachunek>(translator)
{
    public const string Kod = "rozrachunki";

    public override string Code => Kod;

    public override string RequiredPermission => "rozrachunki.odczyt";

    public override string? PeriodField => null;

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        return Task.FromResult<IReadOnlyList<Pole>>(
        [
            Tekst("rodzaj", r => r.Rodzaj.ToString(), Opcje<RodzajRozrachunku>("rozrachunek.rodzaj")),
            Tekst("status", r => r.Status.ToString(), Opcje<StatusRozrachunku>("rozrachunek.status")),
            Tekst("numer", r => r.Numer),
            Tekst("kontrahent", r => r.KontrahentNazwa),
            Tekst("nip", r => r.KontrahentNip),
            Data("dataDokumentu", r => r.DataDokumentu),
            Data("terminPlatnosci", r => r.Termin),
            new Pole(
                new ReportSourceField("dniPoTerminie", Etykieta("dniPoTerminie"), ReportColumnType.Whole), r => r.Przeterminowany(dzis) ? dzis.DayNumber - r.Termin!.Value.DayNumber : 0),
            Data("dataRozliczenia", r => r.DataRozliczenia),
            Tekst("waluta", r => r.Waluta),
            Kwota("kwota", r => r.Kwota),
            Kwota("rozliczono", r => r.Rozliczono),
            Kwota("saldo", r => r.Saldo),
        ]);
    }

    protected override Task<IReadOnlyList<Rozrachunek>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        rozrachunki.SzukajAsync(new KryteriaRozrachunkow(null, null, null, null, null, null, "termin", false, 0, query.MaxRows), cancellationToken);
}

/// <summary>Faktyczne wpłaty i wypłaty: bez anulowanych i bez potrąceń, które nie są przepływem pieniędzy.</summary>
internal sealed class PlatnosciZrodlo(IRozrachunkiRepository rozrachunki, IEnumerable<FormaPlatnosci> formy, ITranslator translator) : ReportSource<Platnosc>(translator)
{
    public override string Code => "platnosci";

    public override string RequiredPermission => "rozrachunki.odczyt";

    public override string? PeriodField => "data";

    internal static async Task<IReadOnlyList<Platnosc>> PrzeplywyAsync(IRozrachunkiRepository rozrachunki, DateOnly? od, DateOnly? @do, int limit, CancellationToken ct)
    {
        var lista = await rozrachunki.SzukajAsync(new KryteriaPlatnosci(null, null, null, od, @do, null, "data", false, 0, limit), ct).ConfigureAwait(false);
        return lista.Count > limit ? lista : [.. lista.Where(p => !p.Anulowana && p.Zrodlo != ZrodloPlatnosci.Kompensata)];
    }

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("data", p => p.Data),
        Tekst("kierunek", p => p.Kierunek.ToString(), Opcje<KierunekPlatnosci>("platnosc.kierunek")),
        Tekst("forma", p => p.Forma, [.. formy.OrderBy(f => f.Kolejnosc).Select(f => new ReportParameterOption(f.Kod, Translator.T($"platnosc.forma.{f.Kod}")))]),
        Tekst("kontrahent", p => p.KontrahentNazwa),
        Tekst("opis", p => p.Opis),
        Tekst("waluta", p => p.Waluta),
        Kwota("kwota", p => p.Kwota),
        Kwota("wplyw", p => p.Kierunek == KierunekPlatnosci.Wplyw ? p.Kwota : null),
        Kwota("wydatek", p => p.Kierunek == KierunekPlatnosci.Wyplyw ? p.Kwota : null),
        Kwota("rozliczono", p => p.Rozliczono),
    ]);

    protected override Task<IReadOnlyList<Platnosc>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        PrzeplywyAsync(rozrachunki, query.From, query.To, query.MaxRows, cancellationToken);
}
