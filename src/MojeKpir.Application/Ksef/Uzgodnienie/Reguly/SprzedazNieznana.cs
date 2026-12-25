namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura jest w KSeF, a w programie jej nie ma. Osobna wskazówka dla faktur wystawionych przez nabywcę (samofakturowanie).</summary>
internal sealed class SprzedazNieznana : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_nieznana";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p.Faktura is null)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad) with { Wariant = p.Ksef!.Samofakturowanie ? "samofakturowanie" : null });
    }
}
