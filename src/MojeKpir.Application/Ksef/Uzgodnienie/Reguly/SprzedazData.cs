namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Inna data wystawienia w programie i w KSeF.</summary>
internal sealed class SprzedazData : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_data";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p is { Faktura: { } f, Ksef: { } k } && f.DataWystawienia != k.DataWystawienia)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Dzien("data_wystawienia", p.Faktura!.DataWystawienia, p.Ksef!.DataWystawienia)));
    }
}
