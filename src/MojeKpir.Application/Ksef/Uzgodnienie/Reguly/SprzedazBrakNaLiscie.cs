namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Program ma numer KSeF, ale kompletna lista z KSeF tej faktury nie zawiera.</summary>
internal sealed class SprzedazBrakNaLiscie : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_brak_na_liscie";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p is { Stan: StanPrzeslania.Przeslana, Ksef: null, Wysylka.DataNadania: { } nadano } && kontekst.PokrycieSprzedazy?.Obejmuje(nadano) == true)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("numer_ksef", p.NumerKsef, null)));
    }
}
