using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

/// <summary>Kod, który reguła może zwrócić, i jego waga. <paramref name="Regulowany"/> — firma może zmienić ostrzeżenie w błąd i odwrotnie.</summary>
public sealed record KodSprawdzenia(string Kod, PoziomSprawdzenia Poziom, bool Regulowany = false);

/// <summary>Ustalenie reguły; wagę nadaje silnik z listy kodów i ustawień firmy.</summary>
public sealed record UstaleniePrzelewu(string Kod, IReadOnlyDictionary<string, string>? Argumenty = null, bool StepUp = false);

/// <summary>Dane jednego przelewu wczytane raz dla wszystkich reguł.</summary>
public sealed record DanePrzelewu(PozycjaPaczki Pozycja, Rozrachunek? Rozrachunek, Kontrahent? Kontrahent, RachunekKontrahenta? Rachunek, DokumentZakupu? Dokument, Error? BladFormatu);

public sealed record KontekstSprawdzenia(
    PaczkaPrzelewow Paczka, DateOnly Dzis, DaneUstawienPrzelewow Ustawienia, IRuleSet Reguly, bool FirmaCzynnyVat, IReadOnlyList<RachunekFirmy> RachunkiFirmy, RachunekFirmy? Nadawca,
    IReadOnlyList<PrzelewInnejPaczki> InnePaczki);

/// <summary>
/// Reguła sprawdzenia przelewu przed płatnością (ADR-098). Kolejna, także z pluginu, to nowa klasa z listą swoich kodów; teksty: <c>przelewy.wynik.&lt;kod&gt;</c>.
/// </summary>
public interface IWeryfikacjaPrzedPlatnoscia
{
    int Kolejnosc { get; }

    IReadOnlyList<KodSprawdzenia> Kody { get; }

    Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken);
}

public sealed class RejestrSprawdzen
{
    private readonly Dictionary<string, KodSprawdzenia> _kody;

    public RejestrSprawdzen(IEnumerable<IWeryfikacjaPrzedPlatnoscia> reguly)
    {
        Reguly = [.. reguly.OrderBy(r => r.Kolejnosc)];
        _kody = Reguly.SelectMany(r => r.Kody).ToDictionary(k => k.Kod, StringComparer.Ordinal);
    }

    public IReadOnlyList<IWeryfikacjaPrzedPlatnoscia> Reguly { get; }

    /// <summary>Kody, których wagę firma może zmienić.</summary>
    public IReadOnlyList<KodSprawdzenia> Regulowane => [.. Reguly.SelectMany(r => r.Kody).Where(k => k.Regulowany)];

    /// <summary>Nieznany kod blokuje: lepiej zatrzymać przelew niż przepuścić ustalenie, którego nikt nie opisał.</summary>
    public PoziomSprawdzenia Poziom(string kod, DaneUstawienPrzelewow ustawienia)
    {
        ArgumentNullException.ThrowIfNull(ustawienia);
        return !_kody.TryGetValue(kod, out var k) ? PoziomSprawdzenia.Blokada
            : k.Regulowany && ustawienia.Poziomy.TryGetValue(kod, out var s) && Enum.TryParse<PoziomSprawdzenia>(s, out var p) ? p : k.Poziom;
    }
}

/// <summary>Sprawdza całą paczkę i składa jej plik — z tych samych danych, więc sprawdzone jest dokładnie to, co trafia do pliku.</summary>
public sealed class SilnikPrzelewow(
    IPaczkiPrzelewowRepository paczki, RejestrSprawdzen sprawdzenia, RejestrFormatowPaczek formaty, RejestrRodzajowPrzelewow rodzaje, IRozrachunkiRepository rozrachunki,
    IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki, IDokumentZakupuRepository zakupy, IRachunekFirmyRepository rachunkiFirmy, IFirmaRepository firmy,
    IRuleSetResolver reguly, IFieldEncryptor encryptor, IBusinessCalendar kalendarz)
{
    public static readonly Error BrakRachunkuFirmy = Error.BusinessRule("przelewy.brak_rachunku_firmy", "Rachunek firmy wybrany w paczce nie istnieje albo nie jest polskim rachunkiem w złotych.");
    public static readonly Error NieznanyFormat = Error.BusinessRule("przelewy.nieznany_format", "Format pliku tej paczki nie jest już dostępny — wybierz inny.");

    public async Task<DaneUstawienPrzelewow> UstawieniaAsync(CancellationToken ct) => (await paczki.UstawieniaAsync(ct).ConfigureAwait(false))?.Dane ?? new DaneUstawienPrzelewow();

    /// <summary>Uruchamia wszystkie reguły i zapisuje wyniki w paczce.</summary>
    public async Task<Result> SprawdzAsync(PaczkaPrzelewow paczka, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paczka);
        if (paczka.Stan is not (StanPaczki.Robocza or StanPaczki.Zweryfikowana))
        {
            return BledyPaczki.Niezmienna;
        }

        var ustawienia = await UstawieniaAsync(ct).ConfigureAwait(false);
        var firma = await firmy.GetAsync(ct).ConfigureAwait(false);
        var wlasne = await rachunkiFirmy.ListAsync(ct).ConfigureAwait(false);
        var dzis = kalendarz.Today();
        var kontekst = new KontekstSprawdzenia(
            paczka, dzis, ustawienia, await reguly.ForAsync(paczka.DataRealizacji, ct).ConfigureAwait(false),
            firma?.NaDzien(RodzajUstawienia.StatusVat, paczka.DataRealizacji)?.Wartosc == "CzynnyPodatnik", wlasne, wlasne.FirstOrDefault(r => r.Id.Value == paczka.RachunekFirmyId),
            await paczki.InneOtwarteAsync(paczka.Id, ct).ConfigureAwait(false));

        // Brak rachunku lub formatu dotyczy całej paczki, więc nie ma sensu pokazywać go przy każdej pozycji osobno.
        var nadawca = await NadawcaAsync(kontekst.Nadawca, firma, ct).ConfigureAwait(false);
        if (nadawca.IsFailure)
        {
            return nadawca.Error;
        }

        if (formaty.Znajdz(paczka.Format) is not { } format)
        {
            return NieznanyFormat;
        }

        var wyniki = new Dictionary<PozycjaPaczkiId, IReadOnlyList<WynikSprawdzeniaPrzelewu>>();
        foreach (var pozycja in paczka.Pozycje)
        {
            var przelew = await PrzelewAsync(paczka, pozycja, nadawca.Value, ct).ConfigureAwait(false);
            var dane = await WczytajAsync(pozycja, przelew.IsFailure ? przelew.Error : format.Sprawdz(przelew.Value), ct).ConfigureAwait(false);
            var ustalenia = new List<WynikSprawdzeniaPrzelewu>();
            foreach (var regula in sprawdzenia.Reguly)
            {
                ustalenia.AddRange((await regula.SprawdzAsync(kontekst, dane, ct).ConfigureAwait(false))
                    .Select(u => new WynikSprawdzeniaPrzelewu(u.Kod, sprawdzenia.Poziom(u.Kod, ustawienia), u.Argumenty, u.StepUp)));
            }

            wyniki[pozycja.Id] = [.. ustalenia.OrderByDescending(w => w.Poziom)];
        }

        return paczka.Zweryfikuj(wyniki, ustawienia.WeryfikacjaObowiazkowa, dzis);
    }

    public async Task<Result<(byte[] Tresc, string Rozszerzenie)>> ZlozPlikAsync(PaczkaPrzelewow paczka, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paczka);
        if (formaty.Znajdz(paczka.Format) is not { } format)
        {
            return NieznanyFormat;
        }

        var rachunek = (await rachunkiFirmy.ListAsync(ct).ConfigureAwait(false)).FirstOrDefault(r => r.Id.Value == paczka.RachunekFirmyId);
        var nadawca = await NadawcaAsync(rachunek, await firmy.GetAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (nadawca.IsFailure)
        {
            return nadawca.Error;
        }

        var przelewy = new List<PrzelewDoPliku>(paczka.LiczbaPozycji);
        foreach (var pozycja in paczka.Pozycje.OrderBy(p => p.Lp))
        {
            var p = await PrzelewAsync(paczka, pozycja, nadawca.Value, ct).ConfigureAwait(false);
            if (p.IsFailure)
            {
                return p.Error;
            }

            przelewy.Add(p.Value);
        }

        var plik = format.Zapisz(przelewy);
        return plik.IsFailure ? plik.Error : (plik.Value, format.Rozszerzenie);
    }

    private async Task<Result<StronaPrzelewu>> NadawcaAsync(RachunekFirmy? r, Firma? firma, CancellationToken ct)
    {
        if (r is null || firma is null || r.Waluta != Faktura.WalutaKrajowa
            || Iban.Create(await encryptor.DecryptAsync(r.IbanZaszyfrowany, RachunkiSupport.Context(r.TenantId, r.Id.Value), ct).ConfigureAwait(false)) is not { IsSuccess: true, Value.Nrb: { } nrb })
        {
            return BrakRachunkuFirmy;
        }

        var a = firma.AdresDzialalnosci ?? firma.AdresSiedziby;
        return new StronaPrzelewu(
            firma.NazwaPelna, a is null ? null : FakturySupport.Adres1(a.Ulica, a.NrBudynku, a.NrLokalu, a.Miejscowosc), a is null ? null : FakturySupport.Adres2(a.KodPocztowy, a.Miejscowosc), nrb);
    }

    private async Task<Result<PrzelewDoPliku>> PrzelewAsync(PaczkaPrzelewow paczka, PozycjaPaczki p, StronaPrzelewu nadawca, CancellationToken ct)
    {
        if (rodzaje.Znajdz(p.Rodzaj) is not { } rodzaj)
        {
            return Error.BusinessRule("przelewy.format_rodzaj", "Ten rodzaj przelewu nie jest już dostępny.");
        }

        var tresc = await rodzaj.TrescAsync(p, paczka.DataRealizacji, ct).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var numer = await encryptor.DecryptAsync(p.RachunekZaszyfrowany, PrzelewySupport.Rachunek(p.TenantId, p.Id.Value), ct).ConfigureAwait(false);
        var nrb = Iban.Create(numer) is { IsSuccess: true } iban ? iban.Value.Nrb : null;
        return new PrzelewDoPliku(p.Lp, nadawca, new StronaPrzelewu(p.OdbiorcaNazwa, p.OdbiorcaAdres1, p.OdbiorcaAdres2, nrb ?? string.Empty), p.Kwota, paczka.DataRealizacji, tresc.Value);
    }

    private async Task<DanePrzelewu> WczytajAsync(PozycjaPaczki p, Error? bladFormatu, CancellationToken ct)
    {
        var r = p.RozrachunekId is { } rid ? await rozrachunki.RozrachunekAsync(new RozrachunekId(rid), ct).ConfigureAwait(false) : null;
        var k = p.KontrahentId is { } kid ? await kontrahenci.GetAsync(new KontrahentId(kid), ct).ConfigureAwait(false) : null;
        var rachunek = k is not null && p.RachunekKontrahentaId is { } raId ? (await rachunki.ListAsync(k.Id, ct).ConfigureAwait(false)).FirstOrDefault(x => x.Id.Value == raId) : null;
        var d = r?.DokumentId is { } did ? await zakupy.GetAsync(new DokumentZakupuId(did), ct).ConfigureAwait(false) : null;
        return new DanePrzelewu(p, r, k, rachunek, d, bladFormatu);
    }
}
