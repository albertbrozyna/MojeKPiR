using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Ue;

/// <summary>
/// Transakcje z UE z czasu zwolnienia z VAT (ADR-120). Zwolniony nie prowadzi ewidencji VAT, ale po rejestracji do VAT-UE wykazuje usługi dla podatników z UE i nabycia
/// wewnątrzwspólnotowe (art. 97 ust. 2 i 3, art. 100 ust. 1). Zapisy powstają tylko na potrzeby wyliczenia, tymi samymi zasadami ujęcia co ewidencja — nie są zapisywane.
/// </summary>
public sealed class TransakcjeUeZwolnionych(IVatRepository vat, VatKontekst kontekst, IEnumerable<IZasadaUjeciaVat> zasady, IRuleSetResolver reguly)
{
    /// <summary>Zapisy za miesiące od–do; dokument z zapisem w ewidencji jest pominięty.</summary>
    internal async Task<IReadOnlyList<ZapisVat>> ZapisyAsync(DateOnly od, DateOnly @do, CancellationToken ct)
    {
        var koniec = @do.AddMonths(1).AddDays(-1);
        if (!await kontekst.BylaZwolnionaAsync(koniec, ct).ConfigureAwait(false))
        {
            return [];
        }

        var (faktury, zakupy) = await vat.PozaEwidencjaAsync(od, koniec, ct).ConfigureAwait(false);
        var wynik = new List<ZapisVat>();
        foreach (var f in faktury)
        {
            if (await SprzedazAsync(f, ct).ConfigureAwait(false) is { } zapis)
            {
                wynik.Add(zapis);
            }
        }

        foreach (var d in zakupy)
        {
            if (await NabycieAsync(d, zakupy, ct).ConfigureAwait(false) is { } zapis)
            {
                wynik.Add(zapis);
            }
        }

        return wynik;
    }

    private async Task<ZapisVat?> SprzedazAsync(Faktura f, CancellationToken ct)
    {
        var dzien = f.DataSprzedazy ?? f.DataWystawienia;
        if (f is not { Numer: { } numer, PodsumowaniePln: { } sumy } || await StawkiAsync(dzien, ct).ConfigureAwait(false) is not { Count: > 0 } stawki)
        {
            return null;
        }

        // Na fakturze mogą być też pozycje krajowe — do informacji wchodzą tylko transakcje z UE.
        var unijne = sumy.Where(s => stawki.Contains(s.StawkaVat)).ToList();
        var transakcje = FakturySupport.Transakcje(await reguly.ForAsync(dzien, ct).ConfigureAwait(false)).Where(t => unijne.Any(s => s.StawkaVat == t.Kod)).ToList();
        return transakcje.Count == 0
            ? null
            : Zapis(EwidencjonowanieVat.DokumentSprzedazy(f, numer, null, unijne, transakcje, EwidencjonowanieVat.PierwotnyObowiazek(f) is { } p ? new UjecieVat(p) : null), f.TenantId);
    }

    private async Task<ZapisVat?> NabycieAsync(DokumentZakupu d, IReadOnlyList<DokumentZakupu> wszystkie, CancellationToken ct)
    {
        if (d is not { RodzajZagraniczny: { } rodzaj, DzienObowiazkuVat: { } obowiazek, VatNalezny: { } podatek } || !(await StawkiAsync(obowiazek, ct).ConfigureAwait(false)).Contains(rodzaj))
        {
            return null;
        }

        var pierwotny = d.KorygowanyId is { } id ? wszystkie.FirstOrDefault(x => x.Id.Value == id)?.DzienObowiazkuVat : null;
        return Zapis(EwidencjonowanieVat.DokumentNalezny(d, rodzaj, obowiazek, podatek, pierwotny is { } p ? new UjecieVat(p) : null), d.TenantId);
    }

    /// <summary>Kody transakcji, które zwolniony wykazuje w tym dniu; pusto, gdy firma nie była wtedy zwolniona.</summary>
    private async Task<IReadOnlyList<string>> StawkiAsync(DateOnly dzien, CancellationToken ct)
    {
        if (await kontekst.CzynnyAsync(dzien, ct).ConfigureAwait(false) != false)
        {
            return [];
        }

        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        return zestaw.Get(VatUeRuleKeys.Informacja) is { IsSuccess: true, Value: var informacja } && zestaw.Get(VatUeRuleKeys.ZakresZwolnionych) is { IsSuccess: true, Value: var zakres }
            ? [.. informacja.Sekcje.Where(s => zakres.Contains(s.Kod)).SelectMany(s => s.Stawki)]
            : [];
    }

    private ZapisVat? Zapis(DokumentVat dokument, TenantId tenant)
    {
        if (zasady.Where(z => z.Obsluguje(dokument, metodaKasowa: false)).MinBy(z => z.Priorytet) is not { } zasada)
        {
            return null;
        }

        var ujecie = zasada.Ustal(dokument);
        return ZapisVat.Utworz(new ZapisVatId(dokument.Dane.DokumentId), tenant, dokument.Dane, zasada.Kod, ujecie.Data, ujecie.Data, ujecie.PowodOczekiwania, DateTimeOffset.UnixEpoch);
    }
}
