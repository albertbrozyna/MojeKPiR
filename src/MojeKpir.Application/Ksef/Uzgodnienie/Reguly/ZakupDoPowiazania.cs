namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura z KSeF ma w programie prawdopodobny odpowiednik. Program tylko go wskazuje — wiąże człowiek.</summary>
internal sealed class ZakupDoPowiazania : IRegulaRoznicyKsef
{
    public string Kod => "zakup_do_powiazania";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Zakupy)
        {
            if (p.Kandydat is not { Dokument: var d } kandydat)
            {
                continue;
            }

            yield return RoznicaKsef.Z(
                p.Ksef, d, WagaRoznicy.Blad, WartoscRoznicy.Tekst("numer", d.NumerObcy, p.Ksef.NumerFaktury), WartoscRoznicy.Tekst("sprzedawca_nip", d.DostawcaNip, p.Ksef.SprzedawcaNip),
                WartoscRoznicy.Dzien("data_wystawienia", d.DataWystawienia, p.Ksef.DataWystawienia), WartoscRoznicy.Kwota("brutto", d.BruttoRazem, p.Ksef.Brutto)) with
            {
                Wariant = kandydat.Pewny ? null : "prawdopodobny", DrugiId = d.Id.Value,
            };
        }
    }
}
