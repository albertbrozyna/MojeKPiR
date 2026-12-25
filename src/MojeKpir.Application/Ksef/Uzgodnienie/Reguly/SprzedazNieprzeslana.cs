namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura wystawiona w programie, której nie przekazano do KSeF. Wagę wyznacza reguła <c>ksef.obowiazek</c> z dnia wystawienia; wyłączeń z art. 106ga ust. 2 ustawy o VAT program nie ocenia.</summary>
internal sealed class SprzedazNieprzeslana : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_nieprzeslana";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Sprzedaz)
        {
            if (p is not { Stan: StanPrzeslania.Nieprzeslana, Faktura: { } f } || kontekst.Obowiazek(f.DataWystawienia) is not { } obowiazek)
            {
                continue;
            }

            var (waga, wariant) = string.IsNullOrWhiteSpace(f.Nabywca?.Nip) ? (WagaRoznicy.Informacja, "bez_nip")
                : obowiazek.ProgSprzedazyRoku is not null || obowiazek.ProgSprzedazyMiesiaca is not null ? (WagaRoznicy.Ostrzezenie, "prog") : (WagaRoznicy.Blad, null);
            yield return RoznicaKsef.Z(p, waga) with { Wariant = wariant };
        }
    }
}
