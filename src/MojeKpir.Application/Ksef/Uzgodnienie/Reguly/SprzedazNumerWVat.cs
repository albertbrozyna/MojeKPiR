namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Ewidencja VAT nie ma numeru KSeF przyjętej faktury albo ma inny. Po zatwierdzeniu rozliczenia poprawka wymaga korekty JPK — program jej sam nie robi.</summary>
internal sealed class SprzedazNumerWVat : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_numer_w_vat";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Produkcja
            ? kontekst.Sprzedaz.Where(p => p is { NumerKsef: { } numer, Vat: { } z } && z.NumerKsef != numer)
                .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("numer_ksef_vat", p.Vat!.NumerKsef, p.NumerKsef)) with { Wariant = p.Vat.RozliczenieId is null ? null : "rozliczony" })
            : [];
    }
}
