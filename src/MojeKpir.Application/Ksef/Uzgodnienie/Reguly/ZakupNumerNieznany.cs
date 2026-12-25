namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Dokument ma numer KSeF, którego nie ma na kompletnej liście faktur firmy — zwykle pomyłka przy przepisywaniu.</summary>
internal sealed class ZakupNumerNieznany : IRegulaRoznicyKsef
{
    public string Kod => "zakup_numer_nieznany";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var d in kontekst.Dokumenty)
        {
            if (!kontekst.Produkcja || d.NumerKsef is not { } numer || kontekst.ZakupZnany(numer)
                || kontekst.PokrycieZakupow?.Obejmuje(new DateTimeOffset(d.DataWplywu ?? d.DataWystawienia, new TimeOnly(12, 0), TimeSpan.Zero)) != true)
            {
                continue;
            }

            yield return new RoznicaKsef(ObiektRoznicy.DokumentZakupu, d.Id.Value, null, WagaRoznicy.Ostrzezenie, d.DataWystawienia, d.NumerObcy, [WartoscRoznicy.Tekst("numer_ksef", numer, null)])
            {
                NumerKsef = numer, Kontrahent = d.Dostawca?.Nazwa, KontrahentNip = d.DostawcaNip, Kwota = d.BruttoRazem, Waluta = d.Waluta, DokumentId = d.Id.Value,
            };
        }
    }
}
