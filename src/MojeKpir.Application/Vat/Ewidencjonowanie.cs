using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Vat.Jpk;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public sealed record KryteriaZapisowVat(
    RejestrVat? Rejestr, StatusZapisuVat? Status, DateOnly? OdMiesiaca, DateOnly? DoMiesiaca, string? Fraza, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

public sealed record OczekujacyZapisVat(DateOnly DataVat, string? Powod);

public interface IVatRepository
{
    void Add(ZapisVat zapis);

    void Remove(ZapisVat zapis);

    void Add(RozliczenieVat rozliczenie);

    Task<ZapisVat?> ZapisAsync(ZapisVatId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ZapisVat>> ZapisyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Zapisy dokumentu (zapis i ewentualne storno).</summary>
    Task<IReadOnlyList<ZapisVat>> ZapisyDokumentuAsync(Guid dokumentId, CancellationToken cancellationToken);

    /// <summary>Zapisy ujęte w miesiącach od–do, tylko do odczytu. Zmiany: <see cref="UjeteDoZmianyAsync"/>.</summary>
    Task<IReadOnlyList<ZapisVat>> UjeteAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken);

    /// <summary>Te same zapisy śledzone — zmiany w nich zostaną zapisane. Do odczytu użyj <see cref="UjeteAsync"/>.</summary>
    Task<IReadOnlyList<ZapisVat>> UjeteDoZmianyAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken);

    /// <summary>Daty i powody zapisów oczekujących na zdarzenie (do liczników i ostrzeżeń w rozliczeniach).</summary>
    Task<IReadOnlyList<OczekujacyZapisVat>> OczekujaceAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ZapisVat>> SzukajAsync(KryteriaZapisowVat kryteria, CancellationToken cancellationToken);

    /// <summary>Wszystkie wersje rozliczeń firmy (najwyżej kilkanaście rocznie), rosnąco wg okresu i wersji.</summary>
    Task<IReadOnlyList<RozliczenieVat>> RozliczeniaAsync(CancellationToken cancellationToken);

    /// <summary>Wystawione faktury (bez proform) i zatwierdzone zakupy z podatkiem do odliczenia albo do rozliczenia przez nabywcę, które nie mają jeszcze zapisu VAT.</summary>
    Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> BezZapisuAsync(DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Dokumenty bez zapisu VAT, z których mogą wynikać transakcje z UE w okresie: faktury wg dnia sprzedaży i zakupy rozliczane przez nabywcę wg dnia obowiązku,
    /// do tego korekty wystawione od początku okresu (mogą cofać się do miesiąca dokumentu pierwotnego) i dokumenty przez nie korygowane. Tylko do odczytu.
    /// </summary>
    Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> PozaEwidencjaAsync(
        DateOnly od, DateOnly @do, CancellationToken cancellationToken);

    /// <summary>Wystawione faktury (bez proform) wg dnia sprzedaży — do limitu zwolnienia.</summary>
    Task<IReadOnlyList<Faktura>> SprzedazAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken);
}

/// <summary>Ustawienia VAT firmy i zatwierdzone rozliczenia — wspólny kontekst żądania.</summary>
public sealed class VatKontekst(IFirmaRepository firmy, IVatRepository vat)
{
    private Firma? _firma;
    private IReadOnlyList<RozliczenieVat>? _rozliczenia;

    public async Task<Firma?> FirmaAsync(CancellationToken cancellationToken) => _firma ??= await firmy.GetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RozliczenieVat>> RozliczeniaAsync(CancellationToken cancellationToken) =>
        _rozliczenia ??= await vat.RozliczeniaAsync(cancellationToken).ConfigureAwait(false);

    /// <summary><c>null</c> — firma nie ma ustawionego statusu VAT.</summary>
    public async Task<bool?> CzynnyAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await FirmaAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.StatusVat, dzien) is { } u ? u.Wartosc == "CzynnyPodatnik" : null;

    /// <summary>Czy do wskazanego dnia firma miała okres z ustawionym statusem innym niż czynny podatnik.</summary>
    public async Task<bool> BylaZwolnionaAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await FirmaAsync(cancellationToken).ConfigureAwait(false))?.Ustawienia.Any(u => u.Rodzaj == RodzajUstawienia.StatusVat && u.ObowiazujeOd <= dzien && u.Wartosc != "CzynnyPodatnik") == true;

    public async Task<bool> KasowaAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await FirmaAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.KasowyVat, dzien)?.Wartosc == "tak";

    /// <summary><c>null</c> — firma nie podała, czy jest zarejestrowana do VAT-UE.</summary>
    public async Task<bool?> ZarejestrowanaVatUeAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await FirmaAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.RejestracjaVatUe, dzien) is { } u ? u.Wartosc == "tak" : null;

    /// <summary>Okres rozliczeniowy obejmujący dzień: z zatwierdzonego rozliczenia, a gdy go nie ma — z ustawień firmy; <c>null</c>, gdy brak ustawienia.</summary>
    public async Task<OkresPodatkowy?> OkresAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        if ((await RozliczeniaAsync(cancellationToken).ConfigureAwait(false)).LastOrDefault(r => r.Okres.Zawiera(dzien)) is { } r)
        {
            return r.Okres;
        }

        var koniecMiesiaca = OkresyVat.PoczatekMiesiaca(dzien).AddMonths(1).AddDays(-1);
        return (await FirmaAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.OkresVat, koniecMiesiaca)?.Wartosc switch
        {
            "Miesieczny" => OkresPodatkowy.Dla(dzien, RodzajOkresu.Miesiac),
            "Kwartalny" => OkresPodatkowy.Dla(dzien, RodzajOkresu.Kwartal),
            _ => null,
        };
    }

    public async Task<bool> ZatwierdzonyAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await RozliczeniaAsync(cancellationToken).ConfigureAwait(false)).Any(r => r.Okres.Zawiera(dzien));
}

/// <summary>Tworzenie zapisów ewidencji VAT z dokumentów — idempotentne (jeden zapis na dokument).</summary>
public sealed class EwidencjonowanieVat(
    IVatRepository vat, VatKontekst kontekst, IEnumerable<IZasadaUjeciaVat> zasady, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids, TimeProvider time,
    Ksef.NumeryKsefFaktur numeryKsef, IKatalogNaFakturze katalog, IRozrachunkiRepository rozrachunki)
{
    /// <summary>Znacznik okresu ustalonego z zapłaty — tylko taki zapis wraca do oczekujących po cofnięciu płatności.</summary>
    internal const string ZZaplaty = "Data zapłaty z rozrachunków";

    public async Task<bool> FakturaAsync(Faktura f, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(f);
        var obowiazek = f.DataSprzedazy ?? f.DataWystawienia;
        if (f is not { Status: StatusFaktury.Wystawiona, Numer: { } numer, PodsumowaniePln: { } sumy } || f.Rodzaj == RodzajFaktury.Proforma
            || await kontekst.CzynnyAsync(obowiazek, cancellationToken).ConfigureAwait(false) != true)
        {
            return false;
        }

        var przyjeta = await numeryKsef.PrzyjetaAsync(f.Id.Value, cancellationToken).ConfigureAwait(false);

        var transakcje = FakturySupport.Transakcje(await reguly.ForAsync(obowiazek, cancellationToken).ConfigureAwait(false));
        var zagraniczne = sumy.Select(s => transakcje.FirstOrDefault(t => t.Kod == s.StawkaVat)).ToList();
        return await ZapiszAsync(
            DokumentSprzedazy(
                f, numer, przyjeta?.NumerKsef, sumy, zagraniczne.Contains(null) ? [] : [.. zagraniczne.OfType<TransakcjaZagraniczna>()],
                await PierwotneAsync(f.KorygowanaFakturaId, RejestrVat.Sprzedaz, cancellationToken).ConfigureAwait(false)) with
            {
                KodyTowarow = await KodyGtuAsync(f, cancellationToken).ConfigureAwait(false),
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Kody z katalogu. Korekta dziedziczy kody zapisu pierwotnego — także te, które użytkownik poprawił — a z katalogu bierze tylko kody dodanych pozycji.</summary>
    private async Task<IReadOnlyList<string>> KodyGtuAsync(Faktura f, CancellationToken ct)
    {
        var pozycje = f.Pozycje.Select(p => p.PozycjaKataloguId).OfType<Guid>().ToHashSet();
        IReadOnlyList<string> odziedziczone = [];
        if (f is { KorygowanaFakturaId: { } pierwotna, Korekta: { } korekta }
            && (await vat.ZapisyDokumentuAsync(pierwotna, ct).ConfigureAwait(false)).FirstOrDefault(z => z is { Rodzaj: RodzajZapisuVat.Dokument, Rejestr: RejestrVat.Sprzedaz }) is { } zapis)
        {
            odziedziczone = zapis.Oznaczenia.Kody;
            pozycje.ExceptWith(korekta.PozycjePrzed.Select(p => p.PozycjaKataloguId).OfType<Guid>());
        }

        return pozycje.Count == 0 ? odziedziczone : [.. odziedziczone.Union(await katalog.KodyGtuAsync(pozycje, ct).ConfigureAwait(false), StringComparer.Ordinal)];
    }

    /// <summary>Faktura widziana przez zasady ujęcia; <paramref name="sumy"/> — stawki, które mają wejść do zapisu.</summary>
    internal static DokumentVat DokumentSprzedazy(
        Faktura f, string numer, string? numerKsef, IReadOnlyList<SumaStawki> sumy, IReadOnlyList<TransakcjaZagraniczna> zagraniczne, UjecieVat? pierwotne)
    {
        // Przyczyna jest wymagana przy wystawieniu; jej brak w danych historycznych traktujemy jako zdarzenie późniejsze.
        CharakterPrzyczynyKorekty? charakter = f.Korekta is { } k ? k.Przyczyna?.Charakter ?? CharakterPrzyczynyKorekty.Nastepcza : null;
        return new DokumentVat(
            new DaneZapisuVat(
                RejestrVat.Sprzedaz, f.Id.Value, f.TypDokumentu, numer, numerKsef, f.DataWystawienia, f.Nabywca,
                [.. sumy.Select(s => new StawkaZapisuVat(s.StawkaVat, s.Netto, s.Vat, 0m))], f.DataSprzedazy),
            f.DataSprzedazy ?? f.DataWystawienia, f.DataWystawienia, charakter, PierwotnyObowiazek(f), pierwotne)
        {
            Zagraniczne = zagraniczne,
        };
    }

    internal static DateOnly? PierwotnyObowiazek(Faktura f) => f.Korekta is { } k ? k.KorygowanaDataSprzedazy ?? k.KorygowanaDataWystawienia : null;

    /// <summary>
    /// Zakup bez podatku do odliczenia nie trafia do ewidencji zakupu (art. 109 ust. 3 pkt 2 — podatek obniżający podatek należny). Podatek rozliczany przez
    /// nabywcę daje dodatkowo zapis podatku należnego.
    /// </summary>
    public async Task<bool> ZakupAsync(DokumentZakupu d, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.Status != StatusDokumentuZakupu.Zatwierdzony)
        {
            return false;
        }

        var nalezny = await PodatekNaleznyAsync(d, cancellationToken).ConfigureAwait(false);
        return d.VatOdliczony is null or 0m ? nalezny : await PodatekNaliczonyAsync(d, cancellationToken).ConfigureAwait(false) || nalezny;
    }

    private static CharakterPrzyczynyKorekty? Charakter(DokumentZakupu d) => d.Korekta is { } k ? k.Przyczyna?.Charakter ?? CharakterPrzyczynyKorekty.Nastepcza : null;

    /// <summary>Podatek należny od WNT, importu usług i dostawy rozliczanej przez nabywcę — z podstawą także przy stawce 0% i zwolnieniu.</summary>
    private async Task<bool> PodatekNaleznyAsync(DokumentZakupu d, CancellationToken ct)
    {
        if (d is not { RodzajZagraniczny: { } rodzaj, DzienObowiazkuVat: { } obowiazek, VatNalezny: { } podatek }
            || await kontekst.CzynnyAsync(obowiazek, ct).ConfigureAwait(false) != true)
        {
            return false;
        }

        return await ZapiszAsync(
            DokumentNalezny(d, rodzaj, obowiazek, podatek, await PierwotneAsync(d.KorygowanyId, RejestrVat.Sprzedaz, ct).ConfigureAwait(false)), ct).ConfigureAwait(false);
    }

    /// <summary>Zakup, od którego podatek rozlicza nabywca, widziany przez zasady ujęcia.</summary>
    internal static DokumentVat DokumentNalezny(DokumentZakupu d, string rodzaj, DateOnly obowiazek, decimal podatek, UjecieVat? pierwotne) => new(
        new DaneZapisuVat(
            RejestrVat.Sprzedaz, d.Id.Value, d.TypDokumentu, d.NumerObcy, d.NumerKsef, d.DataWystawienia, d.Dostawca,
            [new StawkaZapisuVat(rodzaj, d.Pozycje.Sum(p => p.PodstawaVat ?? 0m), podatek, 0m)], d.DataSprzedazy),
        obowiazek, d.DataWplywu ?? d.DataWystawienia, Charakter(d), d.Korekta?.KorygowanaData, pierwotne)
    {
        SamoobliczenieNabywcy = true,
    };

    private async Task<bool> PodatekNaliczonyAsync(DokumentZakupu d, CancellationToken cancellationToken)
    {

        decimal Pln(decimal kwota) => d.Kurs is { } k ? k.NaZlote(kwota) : kwota;
        var struktura = (await reguly.ForAsync(d.DataWystawienia, cancellationToken).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7);
        IReadOnlyCollection<string> srodkiTrwale = struktura.IsSuccess ? struktura.Value.KategorieSrodkowTrwalych : [];
        IReadOnlyList<StawkaZapisuVat> stawki =
        [
            .. d.Pozycje.Where(p => p.VatOdliczony is not (null or 0m)).GroupBy(p => (Stawka: p.StawkaVat ?? string.Empty, SrodkiTrwale: srodkiTrwale.Contains(p.KategoriaKod)))
                .Select(g => new StawkaZapisuVat(g.Key.Stawka, g.Sum(p => p.PodstawaVat ?? Pln(p.Netto)), g.Sum(p => p.VatNalezny ?? Pln(p.Vat)), g.Sum(p => p.VatOdliczony ?? 0m), g.Key.SrodkiTrwale)),
        ];
        return await ZapiszAsync(
            new DokumentVat(
                new DaneZapisuVat(RejestrVat.Zakup, d.Id.Value, d.TypDokumentu, d.NumerObcy, d.NumerKsef, d.DataWystawienia, d.Dostawca, stawki, d.DataWplywu),
                d.DzienObowiazkuVat ?? d.DataSprzedazy ?? d.DataWystawienia, d.DataWplywu ?? d.DataWystawienia, Charakter(d), d.Korekta?.KorygowanaData,
                await PierwotneAsync(d.KorygowanyId, RejestrVat.Zakup, cancellationToken).ConfigureAwait(false))
            {
                SamoobliczenieNabywcy = d.RodzajZagraniczny is not null,
                SprzedawcaKasowy = d.SprzedawcaKasowy,
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ujęcie dokumentu korygowanego; <c>null</c>, gdy dokument nie jest korektą albo pierwotny nie ma zapisu.</summary>
    private async Task<UjecieVat?> PierwotneAsync(Guid? korygowany, RejestrVat rejestr, CancellationToken ct) =>
        korygowany is { } id && (await vat.ZapisyDokumentuAsync(id, ct).ConfigureAwait(false)).FirstOrDefault(z => z.Rodzaj == RodzajZapisuVat.Dokument && z.Rejestr == rejestr) is { } zapis
            ? new UjecieVat(zapis.Miesiac ?? zapis.DataVat, zapis.PowodOczekiwania)
            : null;

    /// <summary>Anulowany zakup: zapis nierozliczony znika, rozliczony dostaje storno w tym samym miesiącu (rozliczenie wymaga wtedy korekty).</summary>
    public async Task AnulujAsync(Guid dokumentId, CancellationToken cancellationToken)
    {
        var zapisy = await vat.ZapisyDokumentuAsync(dokumentId, cancellationToken).ConfigureAwait(false);
        foreach (var zapis in zapisy.Where(z => z.Rodzaj == RodzajZapisuVat.Dokument && !zapisy.Any(s => s.Rodzaj == RodzajZapisuVat.Storno && s.Rejestr == z.Rejestr)))
        {
            if (zapis.RozliczenieId is null)
            {
                vat.Remove(zapis);
            }
            else if (zapis.Storno(new ZapisVatId(ids.NewId()), time.GetUtcNow()) is { IsSuccess: true } storno)
            {
                vat.Add(storno.Value);
            }
        }
    }

    private async Task<bool> ZapiszAsync(DokumentVat dokument, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId || (await vat.ZapisyDokumentuAsync(dokument.Dane.DokumentId, ct).ConfigureAwait(false)).Any(z => z.Rejestr == dokument.Dane.Rejestr))
        {
            return false;
        }

        var kasowa = await kontekst.KasowaAsync(dokument.DataObowiazku, ct).ConfigureAwait(false);
        if (zasady.Where(z => z.Obsluguje(dokument, kasowa)).MinBy(z => z.Priorytet) is not { } zasada)
        {
            return false;
        }

        var ujecie = zasada.Ustal(dokument);
        DateOnly? miesiac = ujecie.PowodOczekiwania is not null ? null
            : dokument is { Dane.Rejestr: RejestrVat.Zakup, SamoobliczenieNabywcy: false } && zasada is not KorektaZmniejszajacaZakupVat ? await MiesiacOdliczeniaAsync(ujecie.Data, ct).ConfigureAwait(false) : ujecie.Data;
        var zapis = ZapisVat.Utworz(new ZapisVatId(ids.NewId()), tenantId, dokument.Dane, zasada.Kod, ujecie.Data, miesiac, ujecie.PowodOczekiwania, time.GetUtcNow());

        // Oznaczenie w pliku JPK dotyczy faktury sprzedawcy, więc jest potrzebne także wtedy, gdy okres wynika z innej zasady (np. korekty).
        if (dokument.SprzedawcaKasowy && (await reguly.ForAsync(ujecie.Data, ct).ConfigureAwait(false)).Get(VatJpkRuleKeys.ZakupOdKasowego) is { IsSuccess: true } oznaczenie)
        {
            zapis.Oznacz(new OznaczeniaJpkVat(null, oznaczenie.Value, []));
        }

        if (dokument.KodyTowarow.Count > 0 && (await reguly.ForAsync(miesiac ?? ujecie.Data, ct).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7) is { IsSuccess: true } struktura)
        {
            // Kod z katalogu mógł wypaść ze słownika — do zapisu trafiają tylko te, które przyjmie plik z tego okresu.
            zapis.Oznacz(zapis.Oznaczenia with { Kody = [.. struktura.Value.KodyTowarow.Where(dokument.KodyTowarow.Contains)] });
        }

        vat.Add(zapis);

        // Dokument dopisany po zapłacie: zdarzenie zapłaty już minęło i nie znalazło zapisu.
        if (zapis.PowodOczekiwania == PowodyOczekiwaniaVat.Zaplata && await rozrachunki.DokumentuAsync(dokument.Dane.DokumentId, ct).ConfigureAwait(false) is { } rozrachunek)
        {
            await UjmijZaplaconeAsync([zapis], rozrachunek, ct).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Okres zapisów czekających na zapłatę, gdy rozrachunek jest zapłacony w całości w jednym miesiącu i bez korekt kwoty.</summary>
    internal async Task UjmijZaplaconeAsync(IEnumerable<ZapisVat> zapisy, Rozrachunek rozrachunek, CancellationToken ct)
    {
        if (rozrachunek is not { Saldo: 0m, Zmiany.Count: 0 })
        {
            return;
        }

        var dni = (await rozrachunki.PlatnosciRozrachunkuAsync(rozrachunek.Id, ct).ConfigureAwait(false)).Select(p => p.Data).ToList();
        if (dni.Count == 0 || dni.Select(OkresyVat.PoczatekMiesiaca).Distinct().Count() != 1)
        {
            return;
        }

        var zaplata = dni.Max();
        foreach (var z in zapisy.Where(z => z.PowodOczekiwania == PowodyOczekiwaniaVat.Zaplata))
        {
            if (z.Rejestr == RejestrVat.Zakup)
            {
                // Prawo do odliczenia powstaje z zapłatą, ale nie wcześniej niż z otrzymaniem faktury.
                var prawo = zaplata > z.DataVat ? zaplata : z.DataVat;
                z.Ujmij(prawo, await MiesiacOdliczeniaAsync(prawo, ct).ConfigureAwait(false), ZZaplaty);
                continue;
            }

            var dane = (await reguly.ForAsync(z.DataVat, ct).ConfigureAwait(false)).Get(MetodaKasowaVatRuleKeys.Zasady);
            if (dane.IsSuccess && zaplata < z.DataVat.AddDays(dane.Value.DniBezZaplaty - 1))
            {
                z.Ujmij(zaplata, zaplata, ZZaplaty);
            }
        }
    }

    /// <summary>
    /// Miesiąc odliczenia: okres powstania prawa, a gdy jest już zatwierdzony — pierwszy niezatwierdzony w oknie art. 86 ust. 11 (bez korekty deklaracji);
    /// po wyczerpaniu okna zostaje okres powstania prawa i potrzebna jest korekta (art. 86 ust. 13).
    /// </summary>
    internal async Task<DateOnly> MiesiacOdliczeniaAsync(DateOnly prawo, CancellationToken ct)
    {
        if (await kontekst.OkresAsync(prawo, ct).ConfigureAwait(false) is not { } okres
            || (await reguly.ForAsync(prawo, ct).ConfigureAwait(false)).Get(VatRuleKeys.Zasady) is not { IsSuccess: true } dane)
        {
            return prawo;
        }

        var kandydat = okres;
        for (var i = 0; i <= dane.Value.NastepneOkresy(okres.Rodzaj); i++, kandydat = kandydat.Nastepny())
        {
            if (!await kontekst.ZatwierdzonyAsync(kandydat.Poczatek, ct).ConfigureAwait(false))
            {
                return i == 0 ? prawo : kandydat.Poczatek;
            }
        }

        return prawo;
    }
}

/// <summary>Konsument <see cref="FakturaWystawiona"/>: faktura i korekta trafiają do ewidencji sprzedaży VAT.</summary>
internal sealed class FakturaWystawionaVatHandler(ITenantContext tenant, IFakturaRepository faktury, EwidencjonowanieVat ewidencja) : IEventHandler<FakturaWystawiona>
{
    public async Task Handle(FakturaWystawiona domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await faktury.GetAsync(new FakturaId(domainEvent.FakturaId), cancellationToken).ConfigureAwait(false) is { } f)
        {
            await ewidencja.FakturaAsync(f, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class ZakupZatwierdzonyVatHandler(ITenantContext tenant, IDokumentZakupuRepository zakupy, EwidencjonowanieVat ewidencja)
    : IEventHandler<DokumentZakupuZatwierdzony>
{
    public async Task Handle(DokumentZakupuZatwierdzony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await zakupy.GetAsync(new DokumentZakupuId(domainEvent.DokumentId), cancellationToken).ConfigureAwait(false) is { } d)
        {
            await ewidencja.ZakupAsync(d, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class ZakupAnulowanyVatHandler(ITenantContext tenant, EwidencjonowanieVat ewidencja) : IEventHandler<DokumentZakupuAnulowany>
{
    public async Task Handle(DokumentZakupuAnulowany domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        await ewidencja.AnulujAsync(domainEvent.DokumentId, cancellationToken).ConfigureAwait(false);
    }
}
