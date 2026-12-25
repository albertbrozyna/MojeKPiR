using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Ta sama faktura jest w programie dwa razy: raz z KSeF, drugi raz wprowadzona osobno. Potwierdzenie „to nie duplikat” na dokumencie wyłącza porównanie po numerze.</summary>
internal sealed class ZakupDuplikat : IRegulaRoznicyKsef
{
    public string Kod => "zakup_duplikat";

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

            foreach (var inny in p.Podobne.Where(x => x.Id != d.Id && Dubel(x, d, k)))
            {
                yield return RoznicaKsef.Z(
                    k, d, WagaRoznicy.Blad, WartoscRoznicy.Tekst("numer", inny.NumerObcy, k.NumerFaktury), WartoscRoznicy.Dzien("data_wystawienia", inny.DataWystawienia, k.DataWystawienia),
                    WartoscRoznicy.Kwota("brutto", inny.BruttoRazem, k.Brutto)) with
                {
                    DrugiId = inny.Id.Value, DrugiDokumentId = inny.Id.Value,
                };
            }
        }
    }

    private static bool Dubel(DokumentZakupu inny, DokumentZakupu dokument, FakturaZakupuKsef k) =>
        inny.NumerKsef is { } numer
            ? numer == k.NumerKsef
            : inny.DostawcaNip is not null && inny.NumerNormalny == DokumentZakupu.NormalizujNumer(k.NumerFaktury) && inny.Rok == k.DataWystawienia.Year && !inny.NieDuplikat && !dokument.NieDuplikat;
}
