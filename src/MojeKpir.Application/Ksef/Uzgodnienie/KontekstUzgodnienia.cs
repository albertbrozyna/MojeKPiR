using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>
/// Dane zebrane do porównania. Obejmują obiekty z okresu i ich odpowiedniki spoza niego, dlatego wynik dla jednej faktury nie zależy od wybranego okresu.
/// </summary>
public sealed record DaneUzgodnienia(
    IReadOnlyList<Faktura> Faktury, IReadOnlyList<WysylkaKsef> Wysylki, IReadOnlyList<FakturaOffline> Offline, IReadOnlyList<ZapisVat> ZapisyVat, IReadOnlyList<FakturaSprzedazyKsef> SprzedazKsef,
    IReadOnlyList<FakturaZakupuKsef> ZakupyKsef, IReadOnlyList<DokumentZakupu> Dokumenty, IReadOnlyList<AutoksiegowanieDokumentu> Ksiegowania)
{
    public static readonly DaneUzgodnienia Puste = new([], [], [], [], [], [], [], []);
}

/// <summary>Za jaki czas program ma pełną listę z KSeF. Brak wpisu w tym przedziale oznacza, że faktury w KSeF nie ma.</summary>
public sealed record PokrycieKsef(DateOnly OdDnia, DateTimeOffset KompletneDo)
{
    /// <summary>Trwały zapis następuje po nadaniu numeru, więc świeże faktury mogą jeszcze nie być na liście.</summary>
    private static readonly TimeSpan Zapas = TimeSpan.FromDays(1);

    public bool Obejmuje(DateTimeOffset nadano) => nadano >= new DateTimeOffset(OdDnia, TimeOnly.MinValue, TimeSpan.Zero) && nadano <= KompletneDo - Zapas;
}

/// <summary>Co stało się z fakturą programu po drodze do KSeF — zawsze jeden stan, więc jedna faktura daje najwyżej jedną różnicę o wysyłce.</summary>
public enum StanPrzeslania
{
    Przeslana = 1,
    PozaProgramem = 2,
    Nieprzeslana = 3,
    WDrodze = 4,
    Wstrzymana = 5,
    Odrzucona = 6,
    PoTerminie = 7,

    /// <summary>Awaria całkowita: faktury nie dosyła się do KSeF.</summary>
    Zwolniona = 8,
}

/// <summary>Faktura sprzedaży z programu i jej odpowiednik na liście KSeF; jednej ze stron może brakować.</summary>
public sealed record ParaSprzedazy(Faktura? Faktura, FakturaSprzedazyKsef? Ksef, WysylkaKsef? Wysylka, FakturaOffline? Offline, ZapisVat? Vat, StanPrzeslania? Stan)
{
    public string? NumerKsef => Wysylka?.NumerKsef ?? Ksef?.NumerKsef;
}

/// <summary>Dokument, który prawdopodobnie jest fakturą z KSeF. <paramref name="Pewny"/> — zgadza się numer KSeF albo NIP, numer i rok.</summary>
public sealed record KandydatZakupu(DokumentZakupu Dokument, bool Pewny);

/// <summary>Faktura zakupu z KSeF, dokument utworzony z niej lub z nią powiązany oraz — dla faktury bez dokumentu — najlepszy kandydat do powiązania.</summary>
public sealed record ParaZakupu(FakturaZakupuKsef Ksef, DokumentZakupu? Dokument, KandydatZakupu? Kandydat, IReadOnlyList<DokumentZakupu> Podobne, bool WOkresie);

/// <summary>
/// Dopasowane dane jednego okresu, z których korzystają reguły różnic (<see cref="IRegulaRoznicyKsef"/>). Kolekcje <see cref="Sprzedaz"/>, <see cref="Zakupy"/>
/// i <see cref="Dokumenty"/> zawierają wyłącznie obiekty z okresu.
/// </summary>
public sealed class KontekstUzgodnienia
{
    /// <summary>Ile dni może dzielić daty faktury z KSeF i dokumentu o tej samej kwocie, żeby program zaproponował powiązanie.</summary>
    private const int DniPodobienstwa = 31;

    private readonly Func<DateTimeOffset, DateOnly> _dzien;
    private readonly IReadOnlyDictionary<DateOnly, ObowiazekKsef> _obowiazki;
    private readonly ILookup<Guid, AutoksiegowanieDokumentu> _ksiegowania;
    private readonly ILookup<string, FakturaZakupuKsef> _zakupyPoNumerze;

    public KontekstUzgodnienia(
        SrodowiskoKsef srodowisko, DateOnly od, DateOnly doDnia, DaneUzgodnienia dane, IReadOnlyDictionary<DateOnly, ObowiazekKsef> obowiazki, PokrycieKsef? pokrycieSprzedazy,
        PokrycieKsef? pokrycieZakupow, DateTimeOffset teraz, Func<DateTimeOffset, DateOnly> dzien)
    {
        ArgumentNullException.ThrowIfNull(dane);
        (Srodowisko, Od, Do, PokrycieSprzedazy, PokrycieZakupow, Teraz, _dzien, _obowiazki) = (srodowisko, od, doDnia, pokrycieSprzedazy, pokrycieZakupow, teraz, dzien, obowiazki);
        _ksiegowania = dane.Ksiegowania.ToLookup(k => k.DokumentId);
        _zakupyPoNumerze = dane.ZakupyKsef.ToLookup(z => z.NumerKsef, StringComparer.Ordinal);
        Sprzedaz = DopasujSprzedaz(dane);
        WszystkieZakupy = DopasujZakupy(dane);
        Zakupy = [.. WszystkieZakupy.Where(z => z.WOkresie)];
        Dokumenty = [.. dane.Dokumenty.Where(d => WOkresie(d.DataWystawienia) || (d.DataWplywu is { } w && WOkresie(w)))];
    }

    public SrodowiskoKsef Srodowisko { get; }

    public DateOnly Od { get; }

    public DateOnly Do { get; }

    public DateTimeOffset Teraz { get; }

    public DateOnly Dzis => Dzien(Teraz);

    /// <summary>Numer ze środowisk bez skutków prawnych nie trafia do ksiąg ani JPK, więc jego brak nie jest różnicą.</summary>
    public bool Produkcja => Srodowisko == SrodowiskoKsef.Produkcja;

    /// <summary><c>null</c> — programu nie poproszono jeszcze o listę sprzedaży.</summary>
    public PokrycieKsef? PokrycieSprzedazy { get; }

    public PokrycieKsef? PokrycieZakupow { get; }

    public IReadOnlyList<ParaSprzedazy> Sprzedaz { get; }

    public IReadOnlyList<ParaZakupu> Zakupy { get; }

    /// <summary>Także faktury z KSeF spoza okresu, potrzebne do rozpoznania dokumentów z okresu.</summary>
    public IReadOnlyList<ParaZakupu> WszystkieZakupy { get; }

    /// <summary>Nieanulowane dokumenty zakupu wystawione albo otrzymane w okresie.</summary>
    public IReadOnlyList<DokumentZakupu> Dokumenty { get; }

    /// <summary>Dzień w czasie polskim.</summary>
    public DateOnly Dzien(DateTimeOffset chwila) => _dzien(chwila);

    public bool WOkresie(DateOnly dzien) => dzien >= Od && dzien <= Do;

    /// <summary>Zasady obowiązku KSeF na dzień wystawienia; <c>null</c> — przed wejściem obowiązku w życie.</summary>
    public ObowiazekKsef? Obowiazek(DateOnly dzien) => _obowiazki.GetValueOrDefault(dzien);

    public IEnumerable<AutoksiegowanieDokumentu> Ksiegowania(Guid dokumentId) => _ksiegowania[dokumentId];

    public bool ZakupZnany(string numerKsef) => _zakupyPoNumerze.Contains(numerKsef);

    /// <summary>Dzień otrzymania, z jakim import zapisuje dokument: nadanie numeru KSeF, ale nie wcześniej niż wystawienie.</summary>
    public DateOnly Otrzymano(FakturaZakupuKsef f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var nadano = Dzien(f.DataNadania);
        return nadano < f.DataWystawienia ? f.DataWystawienia : nadano;
    }

    private List<ParaSprzedazy> DopasujSprzedaz(DaneUzgodnienia dane)
    {
        var wysylki = dane.Wysylki.ToLookup(w => w.FakturaId);
        var offline = dane.Offline.ToLookup(o => o.FakturaId);
        var vat = dane.ZapisyVat.Where(z => z.Rodzaj == RodzajZapisuVat.Dokument).ToLookup(z => z.DokumentId);
        var poNumerzeKsef = dane.SprzedazKsef.ToDictionary(s => s.NumerKsef, StringComparer.Ordinal);
        var przyjete = dane.Wysylki.Where(w => w.NumerKsef is not null).Select(w => w.NumerKsef!).ToHashSet(StringComparer.Ordinal);

        // Numer faktury łączy tylko te pozycje listy KSeF, których numer KSeF nie należy do innej wysyłki programu. Fakturę od nabywcy (samofakturowanie) numeruje nabywca.
        var poNumerze = dane.SprzedazKsef.Where(s => !s.Samofakturowanie && !przyjete.Contains(s.NumerKsef)).OrderBy(s => s.DataNadania).ToLookup(s => s.NumerFaktury, StringComparer.Ordinal);
        List<ParaSprzedazy> pary = [];
        HashSet<string> dopasowane = new(StringComparer.Ordinal);
        foreach (var f in dane.Faktury)
        {
            var wysylka = wysylki[f.Id.Value].OrderByDescending(w => w.Status == StatusWysylkiKsef.Przyjeta).ThenByDescending(w => w.ZleconoO).ThenByDescending(w => w.Id.Value).FirstOrDefault();
            var ksef = wysylka?.NumerKsef is { } n ? poNumerzeKsef.GetValueOrDefault(n) : f.Numer is { } numer ? poNumerze[numer].FirstOrDefault(s => !dopasowane.Contains(s.NumerKsef)) : null;
            if (ksef is not null)
            {
                dopasowane.Add(ksef.NumerKsef);
            }

            if (WOkresie(f.DataWystawienia) || (ksef is not null && WOkresie(ksef.DataWystawienia)))
            {
                var tryb = offline[f.Id.Value].FirstOrDefault();
                pary.Add(new ParaSprzedazy(f, ksef, wysylka, tryb, vat[f.Id.Value].FirstOrDefault(), StanFaktury(wysylka, ksef, tryb)));
            }
        }

        pary.AddRange(dane.SprzedazKsef.Where(s => WOkresie(s.DataWystawienia) && !dopasowane.Contains(s.NumerKsef)).Select(s => new ParaSprzedazy(null, s, null, null, null, null)));
        return pary;
    }

    private StanPrzeslania StanFaktury(WysylkaKsef? w, FakturaSprzedazyKsef? ksef, FakturaOffline? offline)
    {
        if (w?.Status == StatusWysylkiKsef.Przyjeta)
        {
            return StanPrzeslania.Przeslana;
        }

        var wDrodze = w?.Status is StatusWysylkiKsef.Oczekuje or StatusWysylkiKsef.Przesylana or StatusWysylkiKsef.Przetwarzana;
        return ksef is not null && !wDrodze ? StanPrzeslania.PozaProgramem
            : offline?.Status == StatusFakturyOffline.Zwolniona ? StanPrzeslania.Zwolniona
            : offline is not null && (offline.Status == StatusFakturyOffline.Przeterminowana || offline.Termin < Dzis) ? StanPrzeslania.PoTerminie
            : wDrodze ? StanPrzeslania.WDrodze
            : w?.Status switch
            {
                StatusWysylkiKsef.Odrzucona => StanPrzeslania.Odrzucona,
                StatusWysylkiKsef.Wstrzymana => StanPrzeslania.Wstrzymana,
                _ => StanPrzeslania.Nieprzeslana,
            };
    }

    private List<ParaZakupu> DopasujZakupy(DaneUzgodnienia dane)
    {
        var poId = dane.Dokumenty.ToDictionary(d => d.Id.Value);
        var powiazane = dane.ZakupyKsef.Where(z => z.DokumentId is not null).Select(z => z.DokumentId!.Value).ToHashSet();
        var poNip = dane.Dokumenty.ToLookup(d => d.DostawcaNip ?? string.Empty, StringComparer.Ordinal);
        return
        [
            .. dane.ZakupyKsef.OrderBy(z => z.DataNadania).ThenBy(z => z.Id.Value).Select(z =>
            {
                var dokument = z.DokumentId is { } id ? poId.GetValueOrDefault(id) : null;
                var nip = DokumentZakupu.NormalizujNip(z.SprzedawcaNip) ?? string.Empty;
                List<DokumentZakupu> bliskie = [.. poNip[nip], .. poNip[string.Empty]];
                var kandydat = z.Status == StatusFakturyZakupuKsef.Wykryta ? Kandydat(z, bliskie.Where(d => !powiazane.Contains(d.Id.Value))) : null;
                return new ParaZakupu(z, dokument, kandydat, bliskie, WOkresie(z.DataWystawienia) || WOkresie(Dzien(z.DataNadania)));
            }),
        ];
    }

    private static KandydatZakupu? Kandydat(FakturaZakupuKsef z, IEnumerable<DokumentZakupu> dokumenty)
    {
        var numer = DokumentZakupu.NormalizujNumer(z.NumerFaktury);
        KandydatZakupu? prawdopodobny = null;
        foreach (var d in dokumenty.OrderBy(d => Math.Abs(d.DataWystawienia.DayNumber - z.DataWystawienia.DayNumber)).ThenBy(d => d.Id.Value))
        {
            if (d.NumerKsef is not null)
            {
                if (d.NumerKsef == z.NumerKsef)
                {
                    return new KandydatZakupu(d, true);
                }

                continue;
            }

            var (tenNumer, taKwota) = (d.NumerNormalny == numer, d.BruttoRazem == z.Brutto && d.Waluta == z.Waluta);
            if (d.DostawcaNip is not null && tenNumer && d.Rok == z.DataWystawienia.Year)
            {
                return new KandydatZakupu(d, true);
            }

            var bliskaData = Math.Abs(d.DataWystawienia.DayNumber - z.DataWystawienia.DayNumber) <= DniPodobienstwa;
            if (tenNumer && taKwota)
            {
                prawdopodobny = new KandydatZakupu(d, false);
            }
            else if (d.DostawcaNip is not null && (tenNumer || taKwota) && bliskaData)
            {
                prawdopodobny ??= new KandydatZakupu(d, false);
            }
        }

        return prawdopodobny;
    }
}
