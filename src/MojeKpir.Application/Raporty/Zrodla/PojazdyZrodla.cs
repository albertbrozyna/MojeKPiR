using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Pojazdy;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Wpisy ewidencji przebiegu wszystkich pojazdów.</summary>
internal sealed class PrzebiegZrodlo(IPojazdRepository pojazdy, ITranslator translator) : ReportSource<PrzebiegZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(Pojazd Pojazd, Przejazd Przejazd);

    public override string Code => "pojazdy.przebieg";

    public override string RequiredPermission => "pojazdy.odczyt";

    public override string? PeriodField => "data";

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("data", r => r.Przejazd.Data),
        Tekst("numerRejestracyjny", r => r.Pojazd.NumerRejestracyjny),
        Tekst("pojazd", r => $"{r.Pojazd.Marka} {r.Pojazd.Model}".Trim()),
        Tekst("cel", r => r.Przejazd.Cel),
        Tekst("trasa", r => r.Przejazd.Trasa),
        Tekst("kierowca", r => r.Przejazd.Kierowca),
        TakNie("udostepnienie", r => r.Przejazd.Udostepnienie),
        new Pole(new ReportSourceField("km", Etykieta("km"), ReportColumnType.Whole, Summable: true), r => r.Przejazd.Km),
    ]);

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var wynik = new List<Rekord>();
        foreach (var p in await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false))
        {
            wynik.AddRange((await pojazdy.PrzejazdyAsync(p.Id, query.From, query.To, cancellationToken).ConfigureAwait(false)).Select(x => new Rekord(p, x)));
            if (wynik.Count > query.MaxRows)
            {
                break;
            }
        }

        return wynik;
    }
}
