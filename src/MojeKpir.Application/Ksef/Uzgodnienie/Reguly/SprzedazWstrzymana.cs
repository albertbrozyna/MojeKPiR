namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Wysyłka stanęła i czeka na decyzję człowieka.</summary>
internal sealed class SprzedazWstrzymana : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_wstrzymana";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p.Stan == StanPrzeslania.Wstrzymana)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("blad", null, p.Wysylka?.OpisBledu)));
    }
}
