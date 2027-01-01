using System.Globalization;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Security;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

/// <summary>
/// Jeden przelew do zapisania. <see cref="Rodzaj"/> z rejestru rodzajów (domyślnie zobowiązanie z rozrachunków); pola pominięte program uzupełnia z rozrachunku i dokumentu.
/// </summary>
public sealed record PozycjaPaczkiDane(
    string? Rodzaj = null, Guid? RozrachunekId = null, Guid? RachunekKontrahentaId = null, decimal? Kwota = null, string? Tytul = null, bool? Mpp = null, decimal? KwotaVat = null,
    string? NumerDokumentu = null, string? Symbol = null, string? Okres = null);

/// <summary>Zapłata po stronie modułu, którego dotyczy przelew.</summary>
public sealed record ZapisPrzelewu(Guid Id, bool Utworzony);

/// <summary>Kiedy powstał plik, kiedy bank go wykonał i które zapisy zajęły już wcześniejsze pozycje tej samej paczki.</summary>
public sealed record KontekstRozliczenia(DateOnly Wygenerowano, DateOnly DataZaplaty, IReadOnlySet<Guid> Wykorzystane);

/// <summary>
/// Rodzaj przelewu w paczce (ADR-098): skąd bierze odbiorcę, co wpisuje w tytuł i gdzie zapisuje zapłatę. Kolejny rodzaj, także z pluginu, to nowa klasa.
/// </summary>
public interface IRodzajPrzelewuPaczki
{
    /// <summary>Stały kod; nazwa pochodzi z tłumaczenia <c>przelewy.rodzaj.&lt;kod&gt;</c>.</summary>
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Uprawnienie potrzebne do zapisania zapłaty; <c>null</c> — ten rodzaj jej nie zapisuje.</summary>
    Task<string?> UprawnienieZapisuAsync(PozycjaPaczki pozycja, DateOnly dataZaplaty, CancellationToken cancellationToken);

    Task<Result<PozycjaPaczki>> UtworzAsync(PozycjaPaczkiId id, TenantId tenant, PozycjaPaczkiDane dane, DateOnly dataRealizacji, CancellationToken cancellationToken);

    Task<Result<TrescPrzelewu>> TrescAsync(PozycjaPaczki pozycja, DateOnly dataRealizacji, CancellationToken cancellationToken);

    /// <summary>
    /// Zapisuje zapłatę albo wskazuje tę, która już jest (np. z wyciągu wczytanego wcześniej). <c>null</c> — nie ma czego zapisać: zobowiązanie rozliczono inaczej
    /// lub nie ma dla niego ewidencji wpłat.
    /// </summary>
    Task<Result<ZapisPrzelewu?>> RozliczAsync(PozycjaPaczki pozycja, KontekstRozliczenia kontekst, CancellationToken cancellationToken);
}

public sealed class RejestrRodzajowPrzelewow
{
    private readonly Dictionary<string, IRodzajPrzelewuPaczki> _rodzaje;

    public RejestrRodzajowPrzelewow(IEnumerable<IRodzajPrzelewuPaczki> rodzaje)
    {
        _rodzaje = rodzaje.ToDictionary(r => r.Kod, StringComparer.Ordinal);
        Wszystkie = [.. _rodzaje.Values.OrderBy(r => r.Kolejnosc)];
    }

    public IReadOnlyList<IRodzajPrzelewuPaczki> Wszystkie { get; }

    public IRodzajPrzelewuPaczki? Znajdz(string? kod) => _rodzaje.GetValueOrDefault(string.IsNullOrEmpty(kod) ? RodzajPrzelewu.Rozrachunek : kod);
}

/// <summary>Zapłata zobowiązania z rozrachunków, w całości albo w części, na rachunek z kartoteki kontrahenta.</summary>
internal sealed class PrzelewRozrachunku(
    IRozrachunkiRepository rozrachunki, IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki, IDokumentZakupuRepository zakupy, IPaczkiPrzelewowRepository paczki,
    IFieldEncryptor encryptor, IIdGenerator ids, TimeProvider time) : IRodzajPrzelewuPaczki
{
    private const string FormaPrzelew = "przelew";

    public string Kod => RodzajPrzelewu.Rozrachunek;

    public int Kolejnosc => 10;

    public Task<string?> UprawnienieZapisuAsync(PozycjaPaczki pozycja, DateOnly dataZaplaty, CancellationToken cancellationToken) => Task.FromResult<string?>("platnosci.edycja");

    public async Task<Result<PozycjaPaczki>> UtworzAsync(PozycjaPaczkiId id, TenantId tenant, PozycjaPaczkiDane dane, DateOnly dataRealizacji, CancellationToken cancellationToken)
    {
        if (dane.RozrachunekId is not { } rid || await rozrachunki.RozrachunekAsync(new RozrachunekId(rid), cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return PrzelewySupport.Pole("rozrachunekId", "Rozrachunek nie istnieje.");
        }

        if (r.Rodzaj != RodzajRozrachunku.Zobowiazanie || r.Waluta != Faktura.WalutaKrajowa || r.Saldo <= 0m)
        {
            return PrzelewySupport.Pole("rozrachunekId", "W paczce można zapłacić tylko otwarte zobowiązanie w złotych.");
        }

        if (r.KontrahentId is not { } kid || await kontrahenci.GetAsync(new KontrahentId(kid), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return PrzelewySupport.Pole("rozrachunekId", "Zobowiązanie nie ma kontrahenta z kartoteki, więc nie wiadomo, na jaki rachunek zapłacić.");
        }

        var dostepne = (await rachunki.ListAsync(k.Id, cancellationToken).ConfigureAwait(false)).Where(x => x.Waluta == Faktura.WalutaKrajowa).ToList();
        var rachunek = dane.RachunekKontrahentaId is { } wybrany ? dostepne.Find(x => x.Id.Value == wybrany) : dostepne.Count == 1 ? dostepne[0] : null;
        if (rachunek is null)
        {
            return PrzelewySupport.Pole(
                "rachunekKontrahentaId", dostepne.Count == 0 ? "Kontrahent nie ma rachunku w złotych — dodaj go w kartotece." : "Kontrahent ma kilka rachunków — wybierz jeden z nich.");
        }

        var kwota = dane.Kwota ?? r.Saldo;
        var dokument = r.DokumentId is { } did ? await zakupy.GetAsync(new DokumentZakupuId(did), cancellationToken).ConfigureAwait(false) : null;
        var mpp = dane.Mpp ?? (dokument is { MechanizmPodzielonejPlatnosci: true, VatRazem: > 0m });
        var numer = Numer(dane.NumerDokumentu, dokument, r);
        var vat = mpp ? dane.KwotaVat ?? VatCzesci(dokument, kwota) : null;
        var iban = await encryptor.DecryptAsync(rachunek.NumerZaszyfrowany, KontrahenciSupport.Context(tenant, rachunek.Id.Value), cancellationToken).ConfigureAwait(false);
        var adres = k.Adres;
        return PozycjaPaczki.Utworz(id, tenant, new DanePozycjiPaczki(
            Kod,
            new OdbiorcaPrzelewu(
                k.Nazwa, adres is null ? null : FakturySupport.Adres1(adres.Ulica, adres.NrBudynku, adres.NrLokalu, adres.Miejscowosc),
                adres is null ? null : FakturySupport.Adres2(adres.KodPocztowy, adres.Miejscowosc), k.Nip ?? Nip10(dokument?.DostawcaNip ?? r.KontrahentNip), kid, rachunek.Id.Value,
                await encryptor.EncryptAsync(iban, PrzelewySupport.Rachunek(tenant, id.Value), cancellationToken).ConfigureAwait(false), rachunek.NumerMaskowany),
            kwota, string.IsNullOrWhiteSpace(dane.Tytul) && !mpp ? Tytul(r.Numer, dokument?.NumerKsef) : dane.Tytul, rid, numer, mpp, vat));
    }

    public Task<Result<TrescPrzelewu>> TrescAsync(PozycjaPaczki pozycja, DateOnly dataRealizacji, CancellationToken cancellationToken) =>
        Task.FromResult(Result<TrescPrzelewu>.Success(
            pozycja.Mpp
                ? new TrescMpp(pozycja.KwotaVat ?? 0m, pozycja.OdbiorcaNip ?? string.Empty, pozycja.NumerDokumentu ?? string.Empty, pozycja.Tytul)
                : new TrescZwykla(pozycja.Tytul ?? pozycja.NumerDokumentu ?? string.Empty)));

    public async Task<Result<ZapisPrzelewu?>> RozliczAsync(PozycjaPaczki pozycja, KontekstRozliczenia kontekst, CancellationToken cancellationToken)
    {
        var id = new RozrachunekId(pozycja.RozrachunekId!.Value);
        if (await rozrachunki.RozrachunekAsync(id, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return Result<ZapisPrzelewu?>.Success(null);
        }

        // Wyciąg mógł przyjść pierwszy: ta sama kwota zapłacona po utworzeniu pliku to ten sam przelew.
        var kandydaci = (await rozrachunki.PlatnosciRozrachunkuAsync(id, cancellationToken).ConfigureAwait(false))
            .Where(p => !p.Anulowana && p.KompensataId is null && p.Kierunek == KierunekPlatnosci.Wyplyw && p.Kwota == pozycja.Kwota && p.Data >= kontekst.Wygenerowano).OrderBy(p => p.Data).ToList();
        var zajete = await paczki.ZajeteZapisyAsync([.. kandydaci.Select(p => p.Id.Value)], cancellationToken).ConfigureAwait(false);
        if (kandydaci.Find(p => !zajete.Contains(p.Id.Value) && !kontekst.Wykorzystane.Contains(p.Id.Value)) is { } istniejaca)
        {
            return new ZapisPrzelewu(istniejaca.Id.Value, Utworzony: false);
        }

        if (r.Anulowany || r.Saldo < pozycja.Kwota)
        {
            return Result<ZapisPrzelewu?>.Success(null);
        }

        var platnosc = Platnosc.Zarejestruj(
            new PlatnoscId(ids.NewId()), pozycja.TenantId,
            new DanePlatnosci(
                KierunekPlatnosci.Wyplyw, kontekst.DataZaplaty, pozycja.Kwota, r.Waluta, FormaPrzelew, r.KontrahentId, r.KontrahentNazwa, pozycja.Tytul ?? pozycja.NumerDokumentu, ZrodloPlatnosci.Paczka),
            time.GetUtcNow());
        if (platnosc.IsFailure)
        {
            return platnosc.Error;
        }

        if (platnosc.Value.Przypisz(r, pozycja.Kwota) is { IsFailure: true } blad)
        {
            return blad.Error;
        }

        rozrachunki.Add(platnosc.Value);
        return new ZapisPrzelewu(platnosc.Value.Id.Value, Utworzony: true);
    }

    /// <summary>Numer KSeF zastępuje numer faktury ustrukturyzowanej w komunikacie MPP (art. 108a ust. 3 pkt 3 ustawy o VAT).</summary>
    private static string Numer(string? podany, DokumentZakupu? d, Rozrachunek r) =>
        !string.IsNullOrWhiteSpace(podany) ? podany : Przytnij(d?.NumerKsef ?? r.Numer, PozycjaPaczki.MaksymalnaDlugoscNumeru);

    private static string Tytul(string numer, string? ksef) =>
        ksef is null ? Przytnij(numer, PozycjaPaczki.MaksymalnaDlugoscTytulu) : Przytnij(numer, PozycjaPaczki.MaksymalnaDlugoscTytulu - ksef.Length - 1) + " " + ksef;

    private static string Przytnij(string s, int maks) => s.Length <= maks ? s : s[..maks];

    private static string? Nip10(string? nip) => Nip.Create(nip) is { IsSuccess: true } n ? n.Value.Value : null;

    /// <summary>VAT z części faktury proporcjonalnie do płaconej kwoty.</summary>
    private static decimal? VatCzesci(DokumentZakupu? d, decimal kwota) =>
        d is not { BruttoRazem: > 0m } ? null : Math.Min(d.VatRazem, decimal.Round(d.VatRazem * kwota / d.BruttoRazem, 2, MidpointRounding.AwayFromZero));
}

/// <summary>Wspólne dla przelewów publicznych.</summary>
public static class PrzelewyPubliczne
{
    /// <summary>Okres z zapisu programu (<c>2026-11</c>, <c>2026-Q4</c>) na bankowy (<c>26M11</c>, <c>26K04</c>); <c>null</c> — zły zapis albo rodzaj spoza <paramref name="dozwolone"/>.</summary>
    public static string? OkresBankowy(string? okres, IReadOnlyList<string> dozwolone)
    {
        ArgumentNullException.ThrowIfNull(dozwolone);
        if (okres is not { Length: 7 } || okres[4] != '-' || !int.TryParse(okres[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var rok) || rok is < 2000 or > 2099)
        {
            return null;
        }

        var (typ, numer) = okres[5] == 'Q' ? ("K", okres[6] is >= '1' and <= '4' ? "0" + okres[6] : null)
            : ("M", int.TryParse(okres[5..], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12 ? okres[5..] : null);
        return numer is null || !dozwolone.Contains(typ, StringComparer.Ordinal) ? null : okres[2..4] + typ + numer;
    }

    /// <summary>Mikrorachunek podatkowy firmy wyliczony z NIP (podatki.gov.pl): cyfry kontrolne, stały numer, 2 — NIP, NIP, zera.</summary>
    public static Iban Mikrorachunek(string poczatek, string nip)
    {
        var bban = $"{poczatek}2{nip}".PadRight(24, '0');
        var reszta = 0;
        foreach (var c in bban + "252100")
        {
            reszta = ((reszta * 10) + (c - '0')) % 97;
        }

        return Iban.Create($"{98 - reszta:00}{bban}").Value;
    }
}

/// <summary>Podatek na mikrorachunek firmy — tylko symbole z reguły. Wpłata trafia do ewidencji wskazanej w regule (<see cref="IEwidencjaWplatPodatku"/>).</summary>
internal sealed class PrzelewPodatku(
    IFirmaRepository firmy, IRuleSetResolver reguly, IEnumerable<IEwidencjaWplatPodatku> ewidencje, IPaczkiPrzelewowRepository paczki, IFieldEncryptor encryptor) : IRodzajPrzelewuPaczki
{
    public string Kod => RodzajPrzelewu.Podatek;

    public int Kolejnosc => 20;

    public async Task<string?> UprawnienieZapisuAsync(PozycjaPaczki pozycja, DateOnly dataZaplaty, CancellationToken cancellationToken) =>
        (await EwidencjaAsync(pozycja, dataZaplaty, cancellationToken).ConfigureAwait(false))?.Uprawnienie;

    public async Task<Result<PozycjaPaczki>> UtworzAsync(PozycjaPaczkiId id, TenantId tenant, PozycjaPaczkiDane dane, DateOnly dataRealizacji, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(dataRealizacji, cancellationToken).ConfigureAwait(false)).Get(PrzelewyRuleKeys.Publiczne);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        if (zasady.Value.Zobowiazania.FirstOrDefault(z => z.Kod == dane.Symbol) is not { } z)
        {
            return PrzelewySupport.Pole("symbol", "Wybierz podatek z listy.");
        }

        if (PrzelewyPubliczne.OkresBankowy(dane.Okres, z.Okresy) is null)
        {
            return PrzelewySupport.Pole("okres", "Podaj okres: RRRR-MM dla miesiąca albo RRRR-Qn dla kwartału.");
        }

        if ((await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Nip is not { } nip)
        {
            return PrzelewySupport.Pole("symbol", "Uzupełnij NIP firmy — z niego wynika numer mikrorachunku podatkowego.");
        }

        var rachunek = PrzelewyPubliczne.Mikrorachunek(zasady.Value.PoczatekMikrorachunku, nip);
        return PozycjaPaczki.Utworz(id, tenant, new DanePozycjiPaczki(
            Kod,
            new OdbiorcaPrzelewu(
                zasady.Value.OdbiorcaPodatkow, null, null, null, null, null,
                await encryptor.EncryptAsync(rachunek.Value, PrzelewySupport.Rachunek(tenant, id.Value), cancellationToken).ConfigureAwait(false), rachunek.Maskowany()),
            dane.Kwota ?? 0m, dane.Tytul, Symbol: z.Kod, Okres: dane.Okres));
    }

    public async Task<Result<TrescPrzelewu>> TrescAsync(PozycjaPaczki pozycja, DateOnly dataRealizacji, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(dataRealizacji, cancellationToken).ConfigureAwait(false)).Get(PrzelewyRuleKeys.Publiczne);
        return zasady.IsSuccess && zasady.Value.Zobowiazania.FirstOrDefault(z => z.Kod == pozycja.Symbol) is { } z
            && PrzelewyPubliczne.OkresBankowy(pozycja.Okres, z.Okresy) is { } okres && (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Nip is { } nip
            ? new TrescPodatkowa(nip, z.Symbol, okres, pozycja.Tytul)
            : Error.BusinessRule("przelewy.format_podatek", "Dane przelewu podatkowego są niepełne.");
    }

    public async Task<Result<ZapisPrzelewu?>> RozliczAsync(PozycjaPaczki pozycja, KontekstRozliczenia kontekst, CancellationToken cancellationToken)
    {
        if (await EwidencjaAsync(pozycja, kontekst.DataZaplaty, cancellationToken).ConfigureAwait(false) is not { } ewidencja)
        {
            return Result<ZapisPrzelewu?>.Success(null);
        }

        var wplaty = (await ewidencja.WplatyAsync(cancellationToken).ConfigureAwait(false)).Where(w => w.Okres == pozycja.Okres && w.Kwota == pozycja.Kwota && w.Data >= kontekst.Wygenerowano).ToList();
        var zajete = await paczki.ZajeteZapisyAsync([.. wplaty.Select(w => w.Id)], cancellationToken).ConfigureAwait(false);
        if (wplaty.Find(w => !zajete.Contains(w.Id) && !kontekst.Wykorzystane.Contains(w.Id)) is { } istniejaca)
        {
            return new ZapisPrzelewu(istniejaca.Id, Utworzony: false);
        }

        var wynik = await ewidencja.ZapiszAsync(kontekst.DataZaplaty, pozycja.Okres!, pozycja.Kwota, pozycja.Tytul, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : new ZapisPrzelewu(wynik.Value, Utworzony: true);
    }

    private async Task<IEwidencjaWplatPodatku?> EwidencjaAsync(PozycjaPaczki pozycja, DateOnly dzien, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        if (zestaw.Get(PrzelewyRuleKeys.Publiczne) is not { IsSuccess: true } zasady || zasady.Value.Zobowiazania.FirstOrDefault(x => x.Kod == pozycja.Symbol) is not { } zobowiazanie)
        {
            return null;
        }

        var kod = zestaw.Get(PrzelewyRuleKeys.EwidencjeWplat) is { IsSuccess: true } dodane && dodane.Value.TryGetValue(zobowiazanie.Kod, out var ewidencja) ? ewidencja : zobowiazanie.Ewidencja;
        return ewidencje.FirstOrDefault(e => e.Kod == kod);
    }
}

/// <summary>Składki ZUS: zwykły przelew na numer rachunku składkowego (NRS) z ustawień.</summary>
internal sealed class PrzelewZus(
    IRuleSetResolver reguly, IZusRepository zus, IPaczkiPrzelewowRepository paczki, IRequestHandler<ZarejestrujPlatnoscZus, Result<PlatnoscZusDto>> zapis, IFieldEncryptor encryptor)
    : IRodzajPrzelewuPaczki
{
    public string Kod => RodzajPrzelewu.Zus;

    public int Kolejnosc => 30;

    public Task<string?> UprawnienieZapisuAsync(PozycjaPaczki pozycja, DateOnly dataZaplaty, CancellationToken cancellationToken) => Task.FromResult<string?>("zus.edycja");

    public async Task<Result<PozycjaPaczki>> UtworzAsync(PozycjaPaczkiId id, TenantId tenant, PozycjaPaczkiDane dane, DateOnly dataRealizacji, CancellationToken cancellationToken)
    {
        if (PrzelewyPubliczne.OkresBankowy(dane.Okres, ["M"]) is null)
        {
            return PrzelewySupport.Pole("okres", "Podaj miesiąc składek w postaci RRRR-MM.");
        }

        var zasady = (await reguly.ForAsync(dataRealizacji, cancellationToken).ConfigureAwait(false)).Get(PrzelewyRuleKeys.Publiczne);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        if (await paczki.UstawieniaAsync(cancellationToken).ConfigureAwait(false) is not { RachunekZusZaszyfrowany: { } szyfrogram } u)
        {
            return PrzelewySupport.Pole("rodzaj", "Podaj numer rachunku składkowego ZUS w ustawieniach przelewów.");
        }

        var numer = await encryptor.DecryptAsync(szyfrogram, PrzelewySupport.Zus(tenant, u.Id.Value), cancellationToken).ConfigureAwait(false);
        return PozycjaPaczki.Utworz(id, tenant, new DanePozycjiPaczki(
            Kod,
            new OdbiorcaPrzelewu(
                zasady.Value.OdbiorcaZus, null, null, null, null, null,
                await encryptor.EncryptAsync(numer, PrzelewySupport.Rachunek(tenant, id.Value), cancellationToken).ConfigureAwait(false), u.RachunekZusMaskowany ?? string.Empty),
            dane.Kwota ?? 0m, string.IsNullOrWhiteSpace(dane.Tytul) ? $"Składki ZUS {dane.Okres}" : dane.Tytul, Okres: dane.Okres));
    }

    public Task<Result<TrescPrzelewu>> TrescAsync(PozycjaPaczki pozycja, DateOnly dataRealizacji, CancellationToken cancellationToken) =>
        Task.FromResult(Result<TrescPrzelewu>.Success(new TrescZwykla(pozycja.Tytul ?? string.Empty)));

    public async Task<Result<ZapisPrzelewu?>> RozliczAsync(PozycjaPaczki pozycja, KontekstRozliczenia kontekst, CancellationToken cancellationToken)
    {
        var miesiac = DateOnly.ParseExact(pozycja.Okres + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var wplaty = (await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false)).Where(p => p.Miesiac == miesiac && p.Kwota == pozycja.Kwota && p.Data >= kontekst.Wygenerowano).ToList();
        var zajete = await paczki.ZajeteZapisyAsync([.. wplaty.Select(p => p.Id.Value)], cancellationToken).ConfigureAwait(false);
        if (wplaty.Find(p => !zajete.Contains(p.Id.Value) && !kontekst.Wykorzystane.Contains(p.Id.Value)) is { } istniejaca)
        {
            return new ZapisPrzelewu(istniejaca.Id.Value, Utworzony: false);
        }

        var wynik = await zapis.Handle(new ZarejestrujPlatnoscZus(new PlatnoscZusDane(kontekst.DataZaplaty, pozycja.Okres!, pozycja.Kwota, Opis: pozycja.Tytul)), cancellationToken).ConfigureAwait(false);

        // Bez wyliczonych składek program nie zna podziału wpłaty (O-11b2-3): pozycja zostaje bez zapisu, a wpłatę wpisuje się na ekranie ZUS.
        return wynik is { IsFailure: true, Error.Type: ErrorType.Validation } ? Result<ZapisPrzelewu?>.Success(null) : wynik.IsFailure ? wynik.Error : new ZapisPrzelewu(wynik.Value.Id, Utworzony: true);
    }
}
