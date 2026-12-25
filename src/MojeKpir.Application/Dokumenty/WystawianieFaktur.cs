using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Wystawienie szkicu: świeży kurs, kontrola kompletności i numer. Jedna droga dla człowieka i dla harmonogramu faktur cyklicznych; o KSeF decyduje osobno człowiek.</summary>
internal sealed class WystawianieFaktur(INumeracjaService numeracja, IRuleSetResolver reguly, TimeProvider time, KursFakturyService kursy, ZaliczkiZamowieniaService zaliczki)
{
    public async Task<Result> WystawAsync(Faktura f, CancellationToken cancellationToken)
    {
        var r = await FakturySupport.RegulyAsync(reguly, FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        if (f.Status == StatusFaktury.Szkic && f.Waluta != Faktura.WalutaKrajowa && f.Rodzaj != RodzajFaktury.Proforma && f.Korekta is null && f.Kurs is not { CzyReczny: true })
        {
            // Kurs ustalany na nowo: szkic mógł powstać, zanim NBP ogłosił właściwą tabelę.
            var kurs = await kursy.UstalAsync(f.Waluta, f.DataWystawienia, f.DataSprzedazy, cancellationToken).ConfigureAwait(false);
            if (kurs.IsFailure)
            {
                return kurs.Error;
            }

            f.UstalKurs(kurs.Value);
        }

        if (f is { Status: StatusFaktury.Szkic, Korekta: null, Zamowienie: { } z, ZamowienieId: { } zamowienie, NrWZamowieniu: { } nr }
            && !z.TeSameZaliczki(await zaliczki.StanAsync(zamowienie, nr, cancellationToken).ConfigureAwait(false)))
        {
            return Error.Conflict("faktura.zaliczki_zmienione", "Faktury zaliczkowe zostały skorygowane — zapisz szkic ponownie, żeby przeliczyć kwoty.");
        }

        // Najpierw kompletność, potem numer: błąd walidacji nie zużywa numeru (a i tak rollback transakcji cofa licznik).
        var gotowosc = f.SprawdzGotowoscDoWystawienia(r.Value.Zasady);
        if (gotowosc.IsFailure)
        {
            return gotowosc.Error;
        }

        var numer = await numeracja.NadajNumerAsync(f.TypDokumentu, f.DataWystawienia, cancellationToken).ConfigureAwait(false);
        if (numer.IsFailure)
        {
            return numer.Error;
        }

        return f.Wystaw(numer.Value, r.Value.Zasady, time.GetUtcNow());
    }
}
