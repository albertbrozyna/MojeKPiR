namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Inna data wystawienia albo otrzymania. Fakturę z KSeF otrzymuje się w dniu nadania numeru, a od tego dnia zależy okres odliczenia VAT.</summary>
internal sealed class ZakupData : IRegulaRoznicyKsef
{
    public string Kod => "zakup_data";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Zakupy)
        {
            if (p is not { Dokument: { } d, Ksef: var k })
            {
                continue;
            }

            List<WartoscRoznicy> wartosci = [];
            if (d.DataWystawienia != k.DataWystawienia)
            {
                wartosci.Add(WartoscRoznicy.Dzien("data_wystawienia", d.DataWystawienia, k.DataWystawienia));
            }

            if (d.DataWplywu is { } wplyw && wplyw != kontekst.Otrzymano(k))
            {
                wartosci.Add(WartoscRoznicy.Dzien("data_otrzymania", wplyw, kontekst.Otrzymano(k)));
            }

            if (wartosci.Count > 0)
            {
                yield return RoznicaKsef.Z(k, d, WagaRoznicy.Ostrzezenie, [.. wartosci]);
            }
        }
    }
}
