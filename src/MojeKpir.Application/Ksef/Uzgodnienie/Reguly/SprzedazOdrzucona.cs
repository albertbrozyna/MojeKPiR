namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>KSeF odrzucił fakturę i nie przesłano jej ponownie.</summary>
internal sealed class SprzedazOdrzucona : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_odrzucona";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p.Stan == StanPrzeslania.Odrzucona)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("blad", null, p.Wysylka?.OpisBledu)));
    }
}
