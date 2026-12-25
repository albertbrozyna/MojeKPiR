using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Katalog;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Cykliczne;

internal sealed record SzkicTerminu(Faktura Faktura, ZasadyFakturyVat Zasady, IReadOnlyList<string> Ostrzezenia);

/// <summary>
/// Składa fakturę z harmonogramu przez <see cref="FakturaBudowniczy"/>, więc obowiązują te same reguły co przy fakturze wpisanej ręcznie. Podgląd, szkic i automat
/// używają tej samej drogi: podgląd pokazuje dokładnie to, co powstanie.
/// </summary>
internal sealed class FakturaHarmonogramu(
    FakturaBudowniczy budowniczy, IKontrahenciQueries kontrahenci, IPozycjaKatalogRepository katalog, RejestrZmiennych zmienne, IIdGenerator ids, TimeProvider time, ITranslator translator)
{
    /// <summary>Faktura za dany termin, jeszcze niezapisana; <paramref name="dataWystawienia"/> jest dla zaległego terminu późniejsza niż planowana.</summary>
    public async Task<Result<SzkicTerminu>> ZbudujAsync(HarmonogramFaktur h, TerminFaktury t, DateOnly dataWystawienia, int numer, CancellationToken ct)
    {
        if (await kontrahenci.MigawkaAsync(h.KontrahentId, ct).ConfigureAwait(false) is { Zarchiwizowany: true })
        {
            return Error.Validation(
                "cykliczne.kontrahent_zarchiwizowany", "Kontrahent jest zarchiwizowany.", new Dictionary<string, string[]> { ["kontrahentId"] = ["Kontrahent jest zarchiwizowany."] });
        }

        var ostrzezenia = new List<string>();
        var pozycje = new List<PozycjaFakturyDane>();
        var kontekst = new KontekstZmiennych(t, dataWystawienia, numer, translator.ForLanguage(h.Tresc.Jezyk));
        for (var i = 0; i < h.Tresc.Pozycje.Count; i++)
        {
            var p = h.Tresc.Pozycje[i];
            var cena = p.CenaNaDzien(t.DataWystawienia);
            if (p.ZrodloCeny == ZrodloCeny.Katalog)
            {
                var wynik = await CenaZKataloguAsync(p, h.Tresc, i, ct).ConfigureAwait(false);
                if (wynik.IsFailure)
                {
                    return wynik.Error;
                }

                (cena, var innaStawka) = wynik.Value;
                if (innaStawka)
                {
                    ostrzezenia.Add("cykliczne.ostrzezenie.stawka_katalogu");
                }
            }

            pozycje.Add(new PozycjaFakturyDane(zmienne.Podstaw(p.Nazwa, kontekst), p.Jednostka, p.Ilosc, cena, p.StawkaVat, p.Pkwiu, p.StawkaRyczaltu, p.Cn, p.PozycjaKataloguId));
        }

        var dane = new FakturaDane(
            dataWystawienia,
            h.Tresc.DataSprzedazy switch { DataSprzedazyCyklu.KoniecOkresu => t.OkresDo, DataSprzedazyCyklu.PoczatekOkresu => t.OkresOd, _ => t.DataWystawienia },
            h.KontrahentId, null, h.Tresc.MetodaLiczenia.ToString(), null, pozycje, h.Tresc.MechanizmPodzielonejPlatnosci, h.Tresc.PodstawaZwolnieniaKod, h.Tresc.PodstawaZwolnieniaPrzepis,
            h.Tresc.DniPlatnosci is { } dni ? dataWystawienia.AddDays(dni) : null, zmienne.Podstaw(h.Tresc.Uwagi, kontekst), Waluta: h.Tresc.Waluta);
        var zbudowane = await budowniczy.ZbudujAsync(dane, ct).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var (tresc, zasady) = zbudowane.Value;
        var f = Faktura.UtworzSzkic(new FakturaId(ids.NewId()), h.TenantId, FakturaVatTypDokumentu.KodTypu, tresc, zasady, time.GetUtcNow());
        return f.IsFailure ? f.Error : new SzkicTerminu(f.Value, zasady, ostrzezenia);
    }

    /// <summary>
    /// Skrót danych, na które zgadza się włączający automat: harmonogram, dane kontrahenta z faktury i wiadomości oraz bieżące ceny z katalogu.
    /// Nazwa harmonogramu nie trafia na fakturę, więc się nie liczy.
    /// </summary>
    public async Task<string> OdciskAsync(HarmonogramFaktur h, CancellationToken ct)
    {
        var k = await kontrahenci.MigawkaAsync(h.KontrahentId, ct).ConfigureAwait(false);
        var ceny = new List<object?>();
        foreach (var p in h.Tresc.Pozycje.Where(p => p.ZrodloCeny == ZrodloCeny.Katalog))
        {
            var wzorzec = await katalog.GetAsync(new PozycjaKataloguId(p.PozycjaKataloguId!.Value), ct).ConfigureAwait(false);
            ceny.Add(wzorzec is null ? null : new { wzorzec.CenaNetto, wzorzec.Waluta, wzorzec.StawkaVat, wzorzec.Zarchiwizowana });
        }

        var dane = new { h.Rytm, h.LiczbaWystawien, h.Tresc, Kontrahent = k is null ? null : new { k.Id, k.Nazwa, k.Identyfikator, k.Kraj, k.Email, k.Zarchiwizowany }, Ceny = ceny };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ZapisKanoniczny.Z(dane))));
    }

    private async Task<Result<(decimal Cena, bool InnaStawka)>> CenaZKataloguAsync(PozycjaCykliczna p, TrescFakturyCyklicznej tresc, int indeks, CancellationToken ct)
    {
        var pole = $"pozycje[{indeks}].pozycjaKataloguId";
        if (await katalog.GetAsync(new PozycjaKataloguId(p.PozycjaKataloguId!.Value), ct).ConfigureAwait(false) is not { Zarchiwizowana: false } wzorzec)
        {
            return Blad("Pozycja katalogu jest zarchiwizowana albo nie istnieje.");
        }

        if (wzorzec.Waluta != tresc.Waluta)
        {
            return Blad($"Cena w katalogu jest w innej walucie ({wzorzec.Waluta}) niż faktura ({tresc.Waluta}).");
        }

        return CenaKatalogowa.NaFakture(wzorzec.CenaNetto, p.StawkaVat, tresc.MetodaLiczenia) is { } cena
            ? (cena, wzorzec.StawkaVat is { } s && !string.Equals(s, p.StawkaVat, StringComparison.OrdinalIgnoreCase))
            : Blad("Bez stawki VAT nie da się policzyć ceny brutto z katalogu.");

        Error Blad(string opis) => Error.Validation("cykliczne.cena_z_katalogu", opis, new Dictionary<string, string[]> { [pole] = [opis] });
    }
}

/// <summary>
/// Jednoznaczny zapis wszystkich publicznych właściwości obiektu do policzenia skrótu — nowe pole w danych wchodzi do niego samo.
/// Teksty mają podaną długość, więc różnych danych nie da się zapisać tak samo, a 100 i 100.00 to ta sama kwota.
/// </summary>
public static class ZapisKanoniczny
{
    public static string Z(object? wartosc)
    {
        var b = new StringBuilder();
        Dopisz(b, wartosc);
        return b.ToString();
    }

    private static void Dopisz(StringBuilder b, object? wartosc)
    {
        switch (wartosc)
        {
            case null:
                b.Append('-');
                break;
            case string s:
                b.Append(CultureInfo.InvariantCulture, $"{s.Length}:{s}");
                break;
            case decimal d:
                b.Append(d.ToString("0.############################", CultureInfo.InvariantCulture)).Append(';');
                break;
            case DateOnly d:
                b.Append(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(';');
                break;
            case IEnumerable lista:
                b.Append('[');
                foreach (var element in lista)
                {
                    Dopisz(b, element);
                }

                b.Append(']');
                break;
            case var prosta when prosta.GetType().IsPrimitive || prosta is Enum or Guid:
                b.Append(Convert.ToString(prosta, CultureInfo.InvariantCulture)).Append(';');
                break;
            default:
                b.Append('{');
                foreach (var p in wartosc.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    b.Append(p.Name).Append('=');
                    Dopisz(b, p.GetValue(wartosc));
                }

                b.Append('}');
                break;
        }
    }
}

/// <summary>Odczyt harmonogramu dla interfejsu: dane, najbliższe faktury i powody niepowodzeń w języku użytkownika.</summary>
internal sealed class HarmonogramySerwis(
    IHarmonogramFakturRepository repo, FakturaHarmonogramu faktury, Kalendarz.DniWolneKatalog dni, IBusinessCalendar kalendarz, ITranslator translator, TranslationCatalog jezyki, RejestrZmiennych zmienne,
    PdfFakturyService pdf)
{
    public DateOnly Dzis => kalendarz.Today();

    public bool Wolny(DateOnly dzien) => dni.CzyWolny(dzien);

    /// <summary>Domyślny język faktury to język wydruków firmy.</summary>
    public async Task<Result<DaneHarmonogramu>> DaneAsync(HarmonogramDane d, CancellationToken ct) =>
        CykliczneSupport.Dane(d, Dzis, pdf.Jezyk(null, await pdf.WygladAsync(ct).ConfigureAwait(false)), j => jezyki.Languages.Any(l => l.Code == j), zmienne);

    public HarmonogramDto Dto(HarmonogramFaktur h, string? kontrahent) => new(
        h.Id.Value, h.Nazwa, h.KontrahentId, kontrahent, h.Status.ToString(), h.Tryb.ToString(), h.WymagaPotwierdzenia, h.Rytm.Czestotliwosc.ToString(), h.Rytm.Co, h.NastepnyTermin,
        h.NastepnaData, h.Wystawiono, h.LiczbaWystawien, h.Rytm.Koniec, h.Tresc.Waluta, h.Powod is { } p ? new PowodDto(p.Kod, Komunikat(p), p.O) : null,
        h.Potwierdzenie is { } z ? new PotwierdzenieDto(z.UzytkownikId, z.O) : null, h.UtworzonoO, h.ZmienionoO);

    public async Task<HarmonogramDto> SzczegolyAsync(HarmonogramFaktur h, CancellationToken ct) =>
        Dto(h, (await repo.NazwyKontrahentowAsync([h.KontrahentId], ct).ConfigureAwait(false)).GetValueOrDefault(h.KontrahentId)) with
        {
            Dane = HarmonogramDane.Z(h), Pominiete = h.Pominiete, Odcisk = await faktury.OdciskAsync(h, ct).ConfigureAwait(false),
        };

    /// <summary>Najbliższe terminy razem z pominiętymi. Kwoty liczą te same reguły co przy tworzeniu faktury.</summary>
    public async Task<IReadOnlyList<TerminHarmonogramuDto>> TerminyAsync(HarmonogramFaktur h, int ile, CancellationToken ct)
    {
        var wynik = new List<TerminHarmonogramuDto>();
        var numer = h.Wystawiono;
        foreach (var t in h.Nierozliczone(Wolny))
        {
            if (wynik.Count >= ile || (h.LiczbaWystawien is { } n && numer >= n))
            {
                break;
            }

            var pominiety = h.CzyPominiety(t.Termin);
            var zalegly = t.DataWystawienia < Dzis;
            wynik.Add(await TerminAsync(h, t, pominiety, zalegly, pominiety ? numer : ++numer, ct).ConfigureAwait(false));
        }

        return wynik;
    }

    /// <summary>Sprawdza na najbliższym terminie, czy z danych da się dziś zrobić fakturę — błąd widać przy zapisie, a nie dopiero w dniu wystawienia.</summary>
    public async Task<Error?> BladNajblizszegoAsync(HarmonogramFaktur h, CancellationToken ct) =>
        h.Nadchodzace(Wolny).FirstOrDefault() is { } t
        && await faktury.ZbudujAsync(h, t, t.DataWystawienia < Dzis ? Dzis : t.DataWystawienia, h.Wystawiono + 1, ct).ConfigureAwait(false) is { IsFailure: true, Error: var blad }
            ? blad : null;

    /// <summary>Zwięzły opis błędu: komunikaty pól są konkretniejsze niż ogólne „dane faktury są niepoprawne”.</summary>
    public static string Opis(Error e) => e.Details is { Count: > 0 } d ? string.Join(' ', d.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal)) : e.Message;

    private async Task<TerminHarmonogramuDto> TerminAsync(HarmonogramFaktur h, TerminFaktury t, bool pominiety, bool zalegly, int numer, CancellationToken ct)
    {
        var data = zalegly ? Dzis : t.DataWystawienia;
        var wynik = await faktury.ZbudujAsync(h, t, data, numer, ct).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return new TerminHarmonogramuDto(
                t.Termin, data, t.OkresOd, t.OkresDo, pominiety, zalegly, null, null, h.Tresc.Waluta, null, null, null, null, [], [],
                translator.Has(wynik.Error.Code) && wynik.Error.Details is null ? translator.Translate(wynik.Error) : Opis(wynik.Error));
        }

        var (f, zasady, ostrzezenia) = wynik.Value;

        // Brak kursu przyszłej faktury jest normalny: kurs pobiera się w dniu wystawienia.
        var zFaktury = FakturySupport.ZRegul(FakturaDto.Z(f), zasady).Ostrzezenia.Where(o => o != "faktura.ostrzezenie.brak_kursu");
        return new TerminHarmonogramuDto(
            t.Termin, data, t.OkresOd, t.OkresDo, pominiety, zalegly, f.DataSprzedazy, f.TerminPlatnosci, f.Waluta, f.NettoRazem, f.VatRazem, f.BruttoRazem, f.Uwagi,
            [.. f.Pozycje.Select(p => new PozycjaTerminuDto(p.Nazwa, p.Ilosc, p.Jednostka, p.CenaJednostkowa, p.StawkaVat, p.Wartosc))],
            [.. ostrzezenia.Concat(zFaktury).Distinct(StringComparer.Ordinal).Select(o => translator.T(o))], null);
    }

    private string Komunikat(PowodHarmonogramu p) => p.Opis ?? (translator.Has(p.Kod) ? translator.T(p.Kod) : p.Kod);
}
