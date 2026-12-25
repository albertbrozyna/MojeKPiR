namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura jest w KSeF, choć program jej nie wysłał albo nie dostał potwierdzenia — ponowna wysyłka byłaby duplikatem.</summary>
internal sealed class SprzedazPozaProgramem : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_poza_programem";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p.Stan == StanPrzeslania.PozaProgramem)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Ostrzezenie, WartoscRoznicy.Tekst("numer_ksef", null, p.Ksef!.NumerKsef)));
    }
}
