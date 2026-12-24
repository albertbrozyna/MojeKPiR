using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Numery KSeF faktur sprzedaży. Numer ze środowiska testowego nie jest numerem faktury — księgi, JPK i dokumenty dla nabywcy używają wyłącznie produkcji, a plik wysyłany do
/// innego środowiska odwołuje się do numerów z tego samego środowiska.
/// </summary>
public sealed class NumeryKsefFaktur(IKsefRepository ksef)
{
    /// <summary>Wysyłka zakończona nadaniem numeru w produkcyjnym KSeF.</summary>
    public async Task<WysylkaKsef?> PrzyjetaAsync(Guid fakturaId, CancellationToken cancellationToken) =>
        await ksef.AktywnaAsync(SrodowiskoKsef.Produkcja, fakturaId, cancellationToken).ConfigureAwait(false) is { Status: StatusWysylkiKsef.Przyjeta } w ? w : null;

    /// <summary>Wysyłki dokumentów, do których faktura się odwołuje: korygowanego i faktur zaliczkowych.</summary>
    public async Task<IReadOnlyList<WysylkaKsef>> OdwolaniaAsync(Faktura f, SrodowiskoKsef srodowisko, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(f);
        List<string> numery = [.. (f.Zamowienie?.Zaliczki ?? []).Select(z => z.Numer)];
        if (f.Korekta is { } k)
        {
            numery.Add(k.KorygowanyNumer);
        }

        return numery.Count == 0 ? [] : await ksef.AktywneAsync(srodowisko, numery, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Numer KSeF w ewidencji sprzedaży VAT (pole <c>NrKSeF</c> w JPK). Korekta zmniejszająca przyjęta w KSeF nie czeka na potwierdzenie odbioru — trafia do okresu wystawienia
/// (art. 29a ust. 13 ustawy o VAT, ADR-080). Zapisu objętego
/// zatwierdzonym rozliczeniem nie zmieniamy, a przy zatwierdzonym okresie korekty decyzję zostawiamy użytkownikowi.
/// </summary>
internal sealed class NumerKsefDoVatHandler(ITenantContext tenant, IVatRepository vat, VatKontekst kontekst) : IEventHandler<FakturaPrzyjetaPrzezKsef>
{
    public async Task Handle(FakturaPrzyjetaPrzezKsef domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.Srodowisko != nameof(SrodowiskoKsef.Produkcja))
        {
            return;
        }

        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        foreach (var z in await vat.ZapisyDokumentuAsync(domainEvent.FakturaId, cancellationToken).ConfigureAwait(false))
        {
            if (z is not { Rejestr: RejestrVat.Sprzedaz, RozliczenieId: null, Rodzaj: RodzajZapisuVat.Dokument })
            {
                continue;
            }

            z.NadajNumerKsef(domainEvent.NumerKsef);
            if (z.PowodOczekiwania == PowodyOczekiwaniaVat.PotwierdzenieKorekty
                && !await kontekst.ZatwierdzonyAsync(z.DataWystawienia, cancellationToken).ConfigureAwait(false))
            {
                z.Ujmij(z.DataWystawienia, z.DataWystawienia, null);
            }
        }
    }
}
