using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>
/// WDT, eksport i sprzedaż poza terytorium kraju: dzień obowiązku wg rodzaju transakcji, a przy stawce 0% zależnej od dowodów — oczekiwanie na nie
/// (art. 20 ust. 1, art. 41 ust. 6, art. 42 ust. 1). Metoda kasowa nie ma tu zastosowania (art. 21 ust. 6 pkt 2 lit. b, art. 109 ust. 3a).
/// </summary>
internal sealed class SprzedazZagranicznaVat : IZasadaUjeciaVat
{
    public string Kod => "sprzedaz_zagraniczna";

    public int Priorytet => 25;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) =>
        dokument is { Korekta: null, Dane.Rejestr: RejestrVat.Sprzedaz, Zagraniczne: { Count: > 0 } transakcje }
        && (!metodaKasowa || transakcje.Any(t => t.DzienObowiazku is not null || t.Dowody is not null || t.WymagaNumeruVatUe));

    public UjecieVat Ustal(DokumentVat dokument)
    {
        var t = dokument.Zagraniczne[0];
        return new(t.Obowiazek(dokument.DataObowiazku, dokument.Dane.DataWystawienia), t.Dowody?.Powod);
    }
}

/// <summary>
/// Korekta sprzedaży zagranicznej: zmniejszenie nie wymaga potwierdzenia odbioru (art. 29a ust. 15 pkt 1–2), zwiększenie idzie wg przyczyny, a żadne z nich
/// nie wyprzedza ujęcia faktury pierwotnej (art. 29a ust. 18).
/// </summary>
internal sealed class KorektaZagranicznaVat : IZasadaUjeciaVat
{
    public string Kod => "korekta_zagraniczna";

    public int Priorytet => 5;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument is { Korekta: not null, Dane.Rejestr: RejestrVat.Sprzedaz, Zagraniczne.Count: > 0 };

    public UjecieVat Ustal(DokumentVat dokument)
    {
        var dzien = KorektaZmniejszajacaVat.Kierunek(dokument) >= 0 && dokument is { Korekta: CharakterPrzyczynyKorekty.Pierwotna, DataObowiazkuPierwotna: { } pierwotna }
            ? pierwotna
            : dokument.Dane.DataWystawienia;
        return dokument.UjeciePierwotnego is { } p ? new(p.Data > dzien ? p.Data : dzien, p.PowodOczekiwania) : new(dzien);
    }
}

/// <summary>Okres ujęcia dostawy ze stawką 0% wg dnia otrzymania dowodów oraz kontrola dostaw, za które bez dowodów należy się już stawka krajowa.</summary>
public sealed class UjecieDowodow(VatKontekst kontekst, IRuleSetResolver reguly, DniWolneKatalog dniWolne)
{
    /// <summary>Miesiąc ujęcia zapisu czekającego na dowody; <c>null</c>, gdy zapis czeka na coś innego.</summary>
    public async Task<DateOnly?> MiesiacAsync(ZapisVat zapis, DateOnly otrzymano, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zapis);
        var zestaw = await reguly.ForAsync(zapis.DataVat, cancellationToken).ConfigureAwait(false);
        if (FakturySupport.Transakcje(zestaw).FirstOrDefault(t => t.Dowody is { } d && d.Powod == zapis.PowodOczekiwania)?.Dowody is not { } dowody)
        {
            return null;
        }

        if (dowody.PozneDowody == UjeciePoznychDowodow.OkresObowiazku || zestaw.Get(VatRuleKeys.Zasady) is not { IsSuccess: true } zasady
            || await kontekst.OkresAsync(zapis.DataVat, cancellationToken).ConfigureAwait(false) is not { } okres)
        {
            return zapis.DataVat;
        }

        bool WTerminie(OkresPodatkowy o) => otrzymano <= DzienRoboczy.Przesun(zasady.Value.Termin(o), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);
        if (WTerminie(okres))
        {
            return zapis.DataVat;
        }

        var nastepny = okres.Nastepny();
        return WTerminie(nastepny) && otrzymano > nastepny.Koniec ? nastepny.Koniec : otrzymano;
    }

    /// <summary>Czy w rozliczanym okresie któraś z dostaw bez dowodów powinna być wykazana ze stawką krajową (art. 41 ust. 7a, art. 42 ust. 12).</summary>
    public async Task<bool> StawkaKrajowaAsync(IReadOnlyList<OczekujacyZapisVat> oczekujace, OkresPodatkowy okres, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oczekujace);
        var transakcje = FakturySupport.Transakcje(await reguly.ForAsync(okres.Koniec, cancellationToken).ConfigureAwait(false));
        return oczekujace.Any(o => transakcje.FirstOrDefault(t => t.Dowody is { } d && d.Powod == o.Powod)?.Dowody is { } dowody
            && OkresyVat.Odstep(OkresPodatkowy.Dla(o.DataVat, okres.Rodzaj), okres) >= dowody.OkresyDoStawkiKrajowej(okres.Rodzaj));
    }
}
