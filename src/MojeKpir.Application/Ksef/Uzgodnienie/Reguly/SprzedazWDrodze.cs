namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Wysyłka trwa. Po dobie to już ostrzeżenie: zwykle kończy się w kilka minut.</summary>
internal sealed class SprzedazWDrodze : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_w_drodze";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    private static readonly TimeSpan Zwykle = TimeSpan.FromDays(1);

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p is { Stan: StanPrzeslania.WDrodze, Wysylka: not null })
            .Select(p => RoznicaKsef.Z(p, kontekst.Teraz - p.Wysylka!.ZleconoO > Zwykle ? WagaRoznicy.Ostrzezenie : WagaRoznicy.Informacja));
    }
}
