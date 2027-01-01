using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Firmy;

namespace MojeKpir.Application.Vat.Ue;

/// <summary>
/// Ostrzeżenia zależne od rejestracji firmy do VAT-UE (art. 97 ust. 1–4, art. 42 ust. 1 pkt 3). Gdy firma nie podała, czy jest zarejestrowana,
/// zostaje ogólne przypomnienie. Nic nie blokuje: rejestracja mogła nastąpić przed transakcją, a ustawienie — jeszcze nie.
/// </summary>
public sealed class OstrzezeniaRejestracjiUe(VatKontekst kontekst, IRuleSetResolver reguly)
{
    public const string Sprzedaz = "faktura.ostrzezenie.vat_ue_niezarejestrowana";
    public const string DostawaZwolnionego = "faktura.ostrzezenie.wdt_zwolniony";
    public const string Zakup = "zakup.ostrzezenie.vat_ue_niezarejestrowana";
    public const string Informacja = "vat.ostrzezenie.ue_niezarejestrowana";

    public async Task<FakturaDto> FakturyAsync(FakturaDto f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (!f.Ostrzezenia.Contains(FakturySupport.WymagaVatUe))
        {
            return f;
        }

        var dzien = f.DataSprzedazy ?? f.DataWystawienia;
        IEnumerable<string> ostrzezenia = await kontekst.ZarejestrowanaVatUeAsync(dzien, ct).ConfigureAwait(false) switch
        {
            true => f.Ostrzezenia.Where(o => o != FakturySupport.WymagaVatUe),
            false => f.Ostrzezenia.Select(o => o == FakturySupport.WymagaVatUe ? Sprzedaz : o),
            null => f.Ostrzezenia,
        };
        return f with { Ostrzezenia = [.. ostrzezenia, .. await DostawaZwolnionegoAsync(f, dzien, ct).ConfigureAwait(false) ? new[] { DostawaZwolnionego } : []] };
    }

    public async Task<bool> NiezarejestrowanaAsync(DateOnly dzien, CancellationToken ct) => await kontekst.ZarejestrowanaVatUeAsync(dzien, ct).ConfigureAwait(false) == false;

    /// <summary>
    /// Firma zwolniona na podstawie art. 113 nie dokonuje wewnątrzwspólnotowej dostawy towarów (art. 13 ust. 6), poza nowymi środkami transportu (ust. 7).
    /// Dostawę poznajemy po tym, że należy do informacji VAT-UE, ale nie do części składanych przez zwolnionych.
    /// </summary>
    private async Task<bool> DostawaZwolnionegoAsync(FakturaDto f, DateOnly dzien, CancellationToken ct)
    {
        if ((await kontekst.FirmaAsync(ct).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.StatusVat, dzien)?.Wartosc != "ZwolnionyPodmiotowo")
        {
            return false;
        }

        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        return zestaw.Get(VatUeRuleKeys.Informacja) is { IsSuccess: true, Value: var informacja } && zestaw.Get(VatUeRuleKeys.ZakresZwolnionych) is { IsSuccess: true, Value: var zakres }
            && informacja.Sekcje.Where(s => !zakres.Contains(s.Kod)).Any(s => f.Pozycje.Any(p => s.Stawki.Contains(p.StawkaVat)));
    }
}
