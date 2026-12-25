namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Pod tym samym numerem KSeF program i KSeF mają różne numery faktury.</summary>
internal sealed class SprzedazNumer : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_numer";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p is { Faktura: { } f, Ksef: { } k } && f.Numer != k.NumerFaktury)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("numer", p.Faktura!.Numer, p.Ksef!.NumerFaktury)));
    }
}
