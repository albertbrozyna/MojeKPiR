using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

public interface IUjeciaKasoweRepository
{
    void Add(UjecieKasowe ujecie);

    Task<UjecieKasowe?> GetAsync(UjecieKasoweId id, CancellationToken cancellationToken);

    /// <summary>Obowiązujące ujęcia rozrachunku: niecofnięte i niebędące zapisem cofającym.</summary>
    Task<IReadOnlyList<UjecieKasowe>> AktywneAsync(RozrachunekId rozrachunekId, CancellationToken cancellationToken);

    /// <summary>Niezapłacone w całości faktury sprzedaży wystawione do danego dnia, których pozostała część nie jest jeszcze przychodem.</summary>
    Task<IReadOnlyList<Rozrachunek>> NiezaplaconeAsync(DateOnly wystawioneDo, CancellationToken cancellationToken);

    /// <summary>Wystawione faktury i zatwierdzone zakupy roku bez proform i korekt.</summary>
    Task<IReadOnlyList<Guid>> DokumentyRokuAsync(int rok, CancellationToken cancellationToken);
}

/// <summary>
/// Przychód albo koszt całego dokumentu i kwota brutto, na którą przypada. <paramref name="DoZaplaty"/> — brutto po korektach (zero, gdy korekta zniosła całą fakturę),
/// <paramref name="Waluta"/> — waluta przychodu; koszt jest już przeliczony kursem dokumentu.
/// </summary>
internal sealed record PodstawaKasowa(DateOnly DataWystawienia, decimal Brutto, CzescDokumentu Calosc, decimal DoZaplaty, string Waluta = Faktura.WalutaKrajowa);

public sealed partial class AutoksiegowanieDokumentow
{
    /// <summary>
    /// Czy dokument rozlicza się w dniu zapłaty. Metoda kasowa obejmuje tylko transakcje z przedsiębiorcami (art. 14c ust. 4 pkt 1, art. 22 ust. 4a ustawy o PIT), dlatego dokument
    /// bez NIP drugiej strony i dowód wewnętrzny księguje się zwykle. O zasadzie decyduje rok wystawienia (art. 14c ust. 8–9), a korekta idzie za dokumentem pierwotnym.
    /// </summary>
    private async Task<bool> MetodaKasowaAsync(DokumentDoKsiegowania dokument, CancellationToken ct)
    {
        if (dokument.CzescDokumentuId is not null)
        {
            return false;
        }

        if (dokument.Korekta?.KorygowanyId is { } pierwotny
            && await rejestr.ZnajdzAsync(pierwotny, RegulaPierwotnego(dokument.Kierunek), ct).ConfigureAwait(false) is { } rekord)
        {
            return CzekaNaZaplate(rekord);
        }

        return dokument.DowodWewnetrzny is null && !string.IsNullOrWhiteSpace(dokument.Kontrahent?.Nip)
            && await metodyKasowe.GetAsync(dokument.DataWystawienia.Year, ct).ConfigureAwait(false) is not null;
    }

    internal static string RegulaPierwotnego(KierunekDokumentu kierunek) =>
        kierunek == KierunekDokumentu.Sprzedaz ? FakturaSprzedazyPostingRule.KodReguly : DokumentZakupuPostingRule.KodReguly;

    internal static bool CzekaNaZaplate(AutoksiegowanieDokumentu rekord) => rekord is { Status: StatusAutoksiegowania.Pominiety, KodPowodu: AutoksiegowanieSupport.KodMetodaKasowa };

    /// <summary>Wybór dotyczy faktury albo zakupu; korekta idzie za dokumentem pierwotnym.</summary>
    internal static bool WyborMetodyKasowej(AutoksiegowanieDokumentu rekord) =>
        rekord.Regula is FakturaSprzedazyPostingRule.KodReguly or DokumentZakupuPostingRule.KodReguly && (rekord.BezMetodyKasowej || CzekaNaZaplate(rekord));

    /// <summary>
    /// Dopasowuje księgowanie dokumentu do metody kasowej, gdy jej wybór zapisano albo usunięto po zaksięgowaniu. Zwraca <c>false</c>, gdy zapis jest już w księdze i trzeba go
    /// najpierw wystornować.
    /// </summary>
    public async Task<bool> DopasujAsync(DokumentDoKsiegowania dokument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        var gotowe = true;
        foreach (var regula in reguly.Dla(dokument))
        {
            if (await rejestr.ZnajdzAsync(dokument.Id, regula.Kod, cancellationToken).ConfigureAwait(false) is not { } rekord)
            {
                continue;
            }

            var kasowo = !rekord.BezMetodyKasowej && await MetodaKasowaAsync(dokument, cancellationToken).ConfigureAwait(false);
            if (kasowo == CzekaNaZaplate(rekord) || (kasowo && rekord.Status == StatusAutoksiegowania.Pominiety))
            {
                continue;
            }

            if (!kasowo)
            {
                rekord.Wznow(time.GetUtcNow());
                await KsiegujRegulaAsync(regula, dokument, cancellationToken).ConfigureAwait(false);
            }
            else if (await WycofajAsync(dokument.Id, regula.Kod, cancellationToken).ConfigureAwait(false))
            {
                gotowe = false;
            }
            else
            {
                rekord.Pomin(AutoksiegowanieSupport.KodMetodaKasowa, time.GetUtcNow());
            }
        }

        return gotowe;
    }
}

/// <summary>
/// Metoda kasowa (ADR-122): uzgadnia przychody i koszty dokumentu z aktualnym przypisaniem płatności. Dolicza brakującą część, a po cofnięciu zapłaty wycofuje zapis z bufora
/// albo odwraca ten, który jest w księdze. Wielokrotne wywołanie nic nie zmienia.
/// </summary>
public sealed class KsiegowanieKasowe(
    IRozrachunkiRepository rozrachunki, IUjeciaKasoweRepository ujecia, IAutoksiegowanieRepository rejestr, IMetodaKasowaRepository metody, IFakturaRepository faktury,
    IDokumentZakupuRepository zakupy, IRuleSetResolver reguly, AutoksiegowanieDokumentow ksiegowanie, IEnumerable<IZrodloDokumentowKsiegowania> zrodla, IIdGenerator ids,
    IBusinessCalendar kalendarz, IExchangeRateProvider kursy, TimeProvider time)
{
    public async Task<Result> UzgodnijAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        await rozrachunki.DokumentuAsync(dokumentId, cancellationToken).ConfigureAwait(false) is { } r
            ? await UzgodnijAsync(r, cancellationToken).ConfigureAwait(false)
            : Result.Success();

    /// <summary>Dzień przychodu z zapłaty należności; <c>null</c>, gdy dokumentu nie rozlicza się w dniu zapłaty.</summary>
    public async Task<DateOnly?> DzienPrzychoduAsync(Rozrachunek rozrachunek, DateOnly zaplata, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rozrachunek);
        if (rozrachunek is not { Rodzaj: RodzajRozrachunku.Naleznosc, DokumentId: { } id } || await PodstawaAsync(rozrachunek.Rodzaj, id, cancellationToken).ConfigureAwait(false) is not { } podstawa)
        {
            return null;
        }

        return await UplywTerminuAsync(podstawa.DataWystawienia, cancellationToken).ConfigureAwait(false) is { } termin && termin < zaplata ? termin : zaplata;
    }

    /// <summary>Błąd oznacza brak kursu waluty; wtedy nic się nie zmienia.</summary>
    public async Task<Result> UzgodnijAsync(Rozrachunek rozrachunek, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rozrachunek);
        if (rozrachunek.DokumentId is not { } dokumentId)
        {
            return Result.Success();
        }

        var podstawa = await PodstawaAsync(rozrachunek.Rodzaj, dokumentId, cancellationToken).ConfigureAwait(false);
        var aktywne = await ujecia.AktywneAsync(rozrachunek.Id, cancellationToken).ConfigureAwait(false);
        if (podstawa is null && aktywne.Count == 0)
        {
            return Result.Success();
        }

        var zaplaty = podstawa is null ? [] : await ZaplatyAsync(rozrachunek, podstawa, cancellationToken).ConfigureAwait(false);
        var kursyDni = new Dictionary<DateOnly, (decimal Kurs, string Tabela)>();
        foreach (var dzien in podstawa is null or { Waluta: Faktura.WalutaKrajowa } ? [] : zaplaty.Select(z => z.Data).Distinct())
        {
            var kurs = await kursy.OstatniPrzedDniemAsync(podstawa!.Waluta, dzien, null, cancellationToken).ConfigureAwait(false);
            if (kurs.IsFailure)
            {
                return kurs.Error;
            }

            kursyDni[dzien] = (kurs.Value.Kurs, kurs.Value.NumerTabeli);
        }

        var wazne = new List<UjecieKasowe>();
        foreach (var grupa in aktywne.GroupBy(u => u.PlatnoscId))
        {
            var (ujeto, teraz) = (grupa.Sum(u => u.Przypisano), zaplaty.Where(z => z.Id == grupa.Key).Sum(z => z.Kwota));
            if (Math.Abs(teraz) >= Math.Abs(ujeto))
            {
                wazne.AddRange(grupa);
                continue;
            }

            foreach (var stare in grupa)
            {
                await CofnijAsync(stare, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var z in zaplaty)
        {
            var brakuje = z.Kwota - wazne.Where(u => u.PlatnoscId == z.Id).Sum(u => u.Przypisano);
            if (brakuje == 0m)
            {
                continue;
            }

            var zaplacono = wazne.Sum(u => u.Przypisano);
            var nalezne = podstawa!.Calosc.Dla(zaplacono + brakuje, podstawa.Brutto);
            (decimal Kurs, string Tabela)? kurs = kursyDni.TryGetValue(z.Data, out var k) ? k : null;

            // Każda część waluty ma kurs swojego dnia, więc w walucie liczy się przyrost, a nie różnicę do kwoty już ujętej w złotych.
            var czesc = kurs is { } x
                ? new CzescDokumentu(decimal.Round((nalezne.Przychod - podstawa.Calosc.Dla(zaplacono, podstawa.Brutto).Przychod) * x.Kurs, 2, MidpointRounding.AwayFromZero), [])
                : nalezne.Minus(wazne.Aggregate(CzescDokumentu.Zero, (suma, u) => suma.Plus(u.Czesc)));
            var nowe = UjecieKasowe.Utworz(
                new UjecieKasoweId(ids.NewId()), rozrachunek, z.Id, z.Data, brakuje, czesc, time.GetUtcNow(), kurs);
            wazne.Add(nowe);
            await DodajAsync(nowe, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// Zapłaty z dniem przychodu albo kosztu. Koszt: dzień zapłaty, nie wcześniej niż jego poniesienie (art. 22 ust. 4a). Przychód: dzień zapłaty, a niezapłacona część staje się
    /// przychodem z upływem okresu z reguły, liczonego od wystawienia faktury (art. 14c ust. 2 pkt 1) — późniejsze wpłaty niczego już nie dodają.
    /// </summary>
    private async Task<List<(PlatnoscId? Id, DateOnly Data, decimal Kwota)>> ZaplatyAsync(Rozrachunek r, PodstawaKasowa podstawa, CancellationToken ct)
    {
        List<(PlatnoscId? Id, DateOnly Data, decimal Kwota)> zaplaty =
        [
            .. (await rozrachunki.PlatnosciRozrachunkuAsync(r.Id, ct).ConfigureAwait(false)).Where(p => !p.Anulowana).OrderBy(p => p.Data).ThenBy(p => p.UtworzonoO)
                .Select(p => ((PlatnoscId?)p.Id, p.Data, p.Alokacje.Where(a => a.RozrachunekId == r.Id).Sum(a => a.Kwota) * (r.Splaca(p.Kierunek) ? 1m : -1m))),
        ];
        if (r.Rodzaj == RodzajRozrachunku.Zobowiazanie)
        {
            return [.. zaplaty.Select(z => z with { Data = z.Data > podstawa.DataWystawienia ? z.Data : podstawa.DataWystawienia })];
        }

        if (await UplywTerminuAsync(podstawa.DataWystawienia, ct).ConfigureAwait(false) is not { } termin)
        {
            return zaplaty;
        }

        // Zwrot po terminie liczy się tylko ponad to, co wpłynęło po terminie, bo tamte wpłaty nie dodały przychodu.
        var bezPrzychodu = 0m;
        List<(PlatnoscId? Id, DateOnly Data, decimal Kwota)> liczone = [];
        foreach (var z in zaplaty)
        {
            if (z.Data <= termin)
            {
                liczone.Add(z);
                continue;
            }

            bezPrzychodu += z.Kwota;
            if (bezPrzychodu < 0m)
            {
                liczone.Add(z with { Kwota = bezPrzychodu });
                bezPrzychodu = 0m;
            }
        }

        zaplaty = liczone;
        var reszta = podstawa.DoZaplaty - zaplaty.Sum(z => z.Kwota);
        if (reszta > 0m)
        {
            zaplaty.Add((null, termin, reszta));
        }

        return [.. zaplaty.OrderBy(z => z.Data)];
    }

    /// <summary>Dzień, w którym minął okres na zapłatę, albo <c>null</c>, gdy jeszcze trwa.</summary>
    private async Task<DateOnly?> UplywTerminuAsync(DateOnly wystawienie, CancellationToken ct) =>
        await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, wystawienie, ct).ConfigureAwait(false) is { } regula
            && wystawienie.AddYears(regula.LataDoPowstaniaPrzychodu) is var termin && termin < kalendarz.Today() ? termin : null;

    private async Task CofnijAsync(UjecieKasowe stare, CancellationToken ct)
    {
        var regula = stare.Rodzaj == RodzajRozrachunku.Naleznosc ? PrzychodKasowyPostingRule.KodPrzychodu : KosztKasowyPostingRule.KodKosztu;
        if (!stare.Czesc.Pusta && await ksiegowanie.WycofajAsync(stare.Id.Value, regula, ct).ConfigureAwait(false))
        {
            await DodajAsync(stare.Odwroc(new UjecieKasoweId(ids.NewId()), time.GetUtcNow()), ct).ConfigureAwait(false);
        }
        else
        {
            stare.OznaczCofniete();
        }
    }

    private async Task DodajAsync(UjecieKasowe ujecie, CancellationToken ct)
    {
        ujecia.Add(ujecie);
        if (!ujecie.Czesc.Pusta && await zrodla.OfType<UjeciaKasoweDoKsiegowania>().Single().DokumentAsync(ujecie, ct).ConfigureAwait(false) is { } dokument)
        {
            await ksiegowanie.KsiegujAsync(dokument, ct).ConfigureAwait(false);
        }
    }

    /// <summary><c>null</c>, gdy dokumentu nie rozlicza się w dniu zapłaty.</summary>
    private async Task<PodstawaKasowa?> PodstawaAsync(RodzajRozrachunku rodzaj, Guid dokumentId, CancellationToken ct)
    {
        if (rodzaj == RodzajRozrachunku.Zobowiazanie)
        {
            if (await zakupy.GetAsync(new DokumentZakupuId(dokumentId), ct).ConfigureAwait(false) is not { Status: StatusDokumentuZakupu.Zatwierdzony } d
                || !await CzekaAsync(dokumentId, KierunekDokumentu.Zakup, ct).ConfigureAwait(false))
            {
                return null;
            }

            var wszystkie = (await zakupy.KorektyAsync(dokumentId, ct).ConfigureAwait(false)).Where(k => k.Status == StatusDokumentuZakupu.Zatwierdzony).Prepend(d).ToList();
            return Podstawa(d.DataWystawienia, [.. wszystkie.Select(x => (x.BruttoRazem, new CzescDokumentu(0m, [.. x.Koszty.Select(k => new KosztUjecia(k.Key, k.Value))])))]);
        }

        if (await faktury.GetAsync(new FakturaId(dokumentId), ct).ConfigureAwait(false) is not { Status: StatusFaktury.Wystawiona } f)
        {
            return null;
        }

        // Zaliczka nie trafia do zwykłego księgowania, ale przy metodzie kasowej wpłata na poczet dostawy jest uregulowaniem należności (art. 14c ust. 3 pkt 2).
        var kasowa = f.Rodzaj == RodzajFaktury.Zaliczkowa
            ? !string.IsNullOrWhiteSpace(f.Nabywca?.Nip) && await metody.GetAsync(f.DataWystawienia.Year, ct).ConfigureAwait(false) is not null
            : await CzekaAsync(dokumentId, KierunekDokumentu.Sprzedaz, ct).ConfigureAwait(false);
        if (!kasowa)
        {
            return null;
        }

        var zKorektami = (await faktury.KorektyAsync(dokumentId, ct).ConfigureAwait(false)).Where(k => k.Status == StatusFaktury.Wystawiona).Prepend(f);
        return Podstawa(f.DataWystawienia, [.. zKorektami.Select(x => (x.BruttoRazem, new CzescDokumentu(x.NettoRazem, [])))]) with { Waluta = f.Waluta };
    }

    /// <summary>Gdy korekty zerują należność, proporcję przychodu do zapłaty wyznacza dokument pierwotny.</summary>
    private static PodstawaKasowa Podstawa(DateOnly data, IReadOnlyList<(decimal Brutto, CzescDokumentu Czesc)> dokumenty)
    {
        var brutto = dokumenty.Sum(d => d.Brutto);
        return brutto == 0m ? new(data, dokumenty[0].Brutto, dokumenty[0].Czesc, 0m)
            : new(data, brutto, dokumenty.Aggregate(CzescDokumentu.Zero, (suma, d) => suma.Plus(d.Czesc)), brutto);
    }

    private async Task<bool> CzekaAsync(Guid dokumentId, KierunekDokumentu kierunek, CancellationToken ct) =>
        await rejestr.ZnajdzAsync(dokumentId, AutoksiegowanieDokumentow.RegulaPierwotnego(kierunek), ct).ConfigureAwait(false) is { } rekord && AutoksiegowanieDokumentow.CzekaNaZaplate(rekord);
}

internal static class KsiegowanieKasoweWyniki
{
    /// <summary>Brak kursu jest zwykle chwilowy: wyjątek sprawia, że zdarzenie zostanie dostarczone ponownie.</summary>
    public static void WymagajKursu(this Result wynik)
    {
        if (wynik.IsFailure)
        {
            throw new InvalidOperationException($"Nie można ustalić kursu dla metody kasowej: {wynik.Error.Code}.");
        }
    }
}

internal sealed class UjecieKasowePlatnosciHandler(ITenantContext tenant, IRozrachunkiRepository rozrachunki, KsiegowanieKasowe kasowe) : IEventHandler<PrzypisaniePlatnosciZmienione>
{
    public async Task Handle(PrzypisaniePlatnosciZmienione domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await rozrachunki.RozrachunekAsync(new RozrachunekId(domainEvent.RozrachunekId), cancellationToken).ConfigureAwait(false) is { } r)
        {
            (await kasowe.UzgodnijAsync(r, cancellationToken).ConfigureAwait(false)).WymagajKursu();
        }
    }
}

/// <summary>Anulowany zakup przestaje być kosztem także wtedy, gdy zapłata została przypisana.</summary>
internal sealed class UjecieKasoweAnulowaniaHandler(ITenantContext tenant, KsiegowanieKasowe kasowe) : IEventHandler<DokumentZakupuAnulowany>
{
    public async Task Handle(DokumentZakupuAnulowany domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        (await kasowe.UzgodnijAsync(domainEvent.DokumentId, cancellationToken).ConfigureAwait(false)).WymagajKursu();
    }
}
