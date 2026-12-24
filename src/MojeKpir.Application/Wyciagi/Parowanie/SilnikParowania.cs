using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>Propozycja z policzoną pewnością. <see cref="Klucz"/> zmienia się, gdy zmieni się jej treść — nie można przyjąć czegoś innego, niż się widziało.</summary>
public sealed record OcenionaPropozycja(string Klucz, decimal Pewnosc, bool Pewna, PropozycjaCelu Propozycja);

/// <summary>Rejestr reguł i celów razem z wagami: wszystko, co można ustawić w parowaniu, wynika z zarejestrowanych klas.</summary>
public sealed class RejestrParowania(IEnumerable<IMatchingRule> reguly, IEnumerable<ICelDopasowania> cele)
{
    public IReadOnlyList<ICelDopasowania> Cele { get; } = [.. cele.OrderBy(c => c.Kolejnosc).ThenBy(c => c.Kod, StringComparer.Ordinal)];

    public ICelDopasowania? Cel(string kod) => Cele.FirstOrDefault(c => c.Kod == kod);

    public IReadOnlyDictionary<string, decimal> Wagi { get; } = reguly.Select(r => new WagaDomyslna(r.Kod, r.DomyslnaWaga)).Concat(cele.SelectMany(c => c.Wagi))
        .GroupBy(w => w.Kod).ToDictionary(g => g.Key, g => g.First().Waga);

    /// <summary>Ustawienia firmy uzupełnione wartościami domyślnymi wszystkich zarejestrowanych reguł i celów.</summary>
    public DaneUstawienParowania Pelne(DaneUstawienParowania? u)
    {
        u ??= new DaneUstawienParowania();
        return u with
        {
            Wagi = Wagi.ToDictionary(w => w.Key, w => u.Wagi.GetValueOrDefault(w.Key, w.Value)),
            Rozpoznawanie = Cele.Where(c => c.DomyslneRozpoznawanie is not null).ToDictionary(c => c.Kod, c => u.Rozpoznawanie.GetValueOrDefault(c.Kod, c.DomyslneRozpoznawanie!)),
        };
    }
}

/// <summary>
/// Liczy propozycje i zapisuje dopasowania (ADR-092). Niezależne sygnały łączą się jak prawdopodobieństwa: 1 − ∏(1 − waga · siła), więc kolejny powód zawsze podnosi pewność,
/// ale nigdy nie przekroczy ona jedności.
/// </summary>
public sealed class SilnikParowania(
    RejestrParowania rejestr, IParowanieRepository parowanie, IFieldEncryptor encryptor, IBlindIndexer indexer, ICurrentUser user, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
{
    private const int MaksymalniePropozycji = 10;

    private DaneUstawienParowania? _ustawienia;

    public async Task<DaneUstawienParowania> UstawieniaAsync(CancellationToken ct) =>
        _ustawienia ??= rejestr.Pelne((await parowanie.UstawieniaAsync(ct).ConfigureAwait(false))?.Dane);

    /// <summary>Propozycje od najpewniejszej, tylko z celów, na które pozwalają uprawnienia (<c>null</c> — bez ograniczeń, dla programu).</summary>
    public async Task<IReadOnlyList<OcenionaPropozycja>> ProponujAsync(TransakcjaBankowa t, EffectivePermissions? uprawnienia, bool tylkoAutomatyczne, CancellationToken ct)
    {
        var ustawienia = await UstawieniaAsync(ct).ConfigureAwait(false);
        var kontekst = await KontekstAsync(t, ustawienia, ct).ConfigureAwait(false);
        var wynik = new List<OcenionaPropozycja>();
        foreach (var cel in rejestr.Cele.Where(c => (!tylkoAutomatyczne || c.Automatyczny) && Wolno(c, uprawnienia, tylkoAutomatyczne)))
        {
            foreach (var p in await cel.ProponujAsync(kontekst, ct).ConfigureAwait(false))
            {
                var pewnosc = Pewnosc(ustawienia, p.Uzasadnienia);
                if (pewnosc >= ustawienia.Minimum && pewnosc > 0m)
                {
                    wynik.Add(new OcenionaPropozycja(Klucz(p.Dane), pewnosc, pewnosc >= ustawienia.Prog, p));
                }
            }
        }

        return [.. wynik.OrderByDescending(p => p.Pewnosc).ThenByDescending(p => p.Propozycja.Rozrachunki.Count).ThenBy(p => p.Propozycja.Rozrachunki.Select(r => r.Termin).Min()).ThenBy(p => p.Klucz, StringComparer.Ordinal).Take(MaksymalniePropozycji)];
    }

    /// <summary>
    /// Jedyna pewna propozycja, którą wolno przyjąć bez człowieka: dokładnie jedna sięga progu i cała kwota przelewu ma swoje miejsce. Dwie równie pewne to już pytanie do człowieka.
    /// </summary>
    public async Task<OcenionaPropozycja?> JednoznacznaAsync(TransakcjaBankowa t, EffectivePermissions? uprawnienia, CancellationToken ct)
    {
        // Płatność z przyszłym dniem i tak by nie powstała; taka transakcja czeka na swój dzień.
        if (t.DataKsiegowania > kalendarz.Today())
        {
            return null;
        }

        var pewne = (await ProponujAsync(t, uprawnienia, tylkoAutomatyczne: true, ct).ConfigureAwait(false)).Where(p => p.Pewna).ToList();
        return pewne.Count == 1 && pewne[0].Propozycja.Dane.Alokacje?.Sum(a => a.Kwota) == Math.Abs(t.Kwota) ? pewne[0] : null;
    }

    public async Task<Result<DopasowanieTransakcji>> ZapiszAsync(
        TransakcjaBankowa t, DopasowanieDane dane, SposobDopasowania sposob, OcenionaPropozycja? propozycja, EffectivePermissions? uprawnienia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(dane);
        if (rejestr.Cel(dane.Cel) is not { } cel)
        {
            return Error.Validation("wyciagi.cel", "Nieznany rodzaj dopasowania.", new Dictionary<string, string[]> { ["cel"] = ["Nieznany rodzaj dopasowania."] });
        }

        if (!Wolno(cel, uprawnienia, sposob == SposobDopasowania.Automatyczne))
        {
            return BrakUprawnienia;
        }

        if (dane.ZapisId is { } zapisId && (await parowanie.PowiazaneZapisyAsync([zapisId], ct).ConfigureAwait(false)).Count > 0)
        {
            return ZapisZajety;
        }

        if (t.Dopasuj(cel.Kod) is { IsFailure: true } blad)
        {
            return blad.Error;
        }

        var zapis = await cel.ZapiszAsync(t, dane, ct).ConfigureAwait(false);
        if (zapis.IsFailure)
        {
            return zapis.Error;
        }

        var d = DopasowanieTransakcji.Utworz(
            new DopasowanieTransakcjiId(ids.NewId()), t, cel.Kod, zapis.Value.Id, zapis.Value.Utworzony, zapis.Value.Okres, sposob, propozycja?.Pewnosc, propozycja?.Propozycja.Uzasadnienia ?? [],
            sposob == SposobDopasowania.Automatyczne ? null : user.UserId?.Value, time.GetUtcNow());
        parowanie.Add(d);
        return d;
    }

    /// <summary>Cofa dopasowanie razem z zapisem, który z niego powstał.</summary>
    public async Task<Result> CofnijAsync(TransakcjaBankowa t, string powod, EffectivePermissions? uprawnienia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(t);
        if (await parowanie.DopasowanieAsync(t.Id, ct).ConfigureAwait(false) is { } d)
        {
            // Cel z usuniętego pluginu: dopasowanie da się cofnąć, a jego zapis i tak nie ma już modułu.
            if (rejestr.Cel(d.Cel) is { } cel)
            {
                if (!Wolno(cel, uprawnienia, program: false))
                {
                    return BrakUprawnienia;
                }

                if (d is { ZapisUtworzony: true, ZapisId: { } zapisId } && await cel.CofnijAsync(zapisId, powod, ct).ConfigureAwait(false) is { IsFailure: true } blad)
                {
                    return blad;
                }
            }

            d.Cofnij(user.UserId?.Value, time.GetUtcNow());
        }

        return t.Zwolnij();
    }

    internal static decimal Pewnosc(DaneUstawienParowania ustawienia, IEnumerable<UzasadnienieDopasowania> uzasadnienia) =>
        decimal.Round(1m - uzasadnienia.Aggregate(1m, (reszta, u) => reszta * (1m - Math.Clamp(ustawienia.Wagi.GetValueOrDefault(u.Kod) * u.Sila, 0m, 1m))), 4);

    internal static readonly Error BrakUprawnienia = Error.Forbidden("wyciagi.brak_uprawnienia_celu", "Ten rodzaj dopasowania wymaga dodatkowego uprawnienia.");

    internal static readonly Error ZapisZajety = Error.BusinessRule("wyciagi.zapis_zajety", "Wskazany zapis ma już swoją transakcję bankową.");

    private static bool Wolno(ICelDopasowania cel, EffectivePermissions? uprawnienia, bool program) => cel.Uprawnienie is not { } wymagane || (uprawnienia?.Has(wymagane) ?? program);

    private async Task<KontekstParowania> KontekstAsync(TransakcjaBankowa t, DaneUstawienParowania ustawienia, CancellationToken ct)
    {
        string? iban = null;
        IReadOnlySet<Guid> kontrahenci = new HashSet<Guid>();
        if (t.KontrahentIbanZaszyfrowany is { } zaszyfrowany)
        {
            iban = await encryptor.DecryptAsync(zaszyfrowany, WyciagiSupport.Kontekst(t.TenantId, t.Id.Value), ct).ConfigureAwait(false);
            var indeks = await indexer.ComputeAsync(iban, KontrahenciSupport.PurposeIndeks, t.TenantId, ct).ConfigureAwait(false);
            kontrahenci = await parowanie.KontrahenciRachunkuAsync(indeks, t.KontrahentIbanIndeks, ct).ConfigureAwait(false);
        }

        var k = new KontekstParowania(t, iban, ustawienia) { KontrahenciRachunku = kontrahenci };
        return k.NumeryKsef.Count == 0
            ? k
            : new KontekstParowania(t, iban, ustawienia) { KontrahenciRachunku = kontrahenci, DokumentyKsef = await parowanie.DokumentyKsefAsync(k.NumeryKsef, ct).ConfigureAwait(false) };
    }

    private static string Klucz(DopasowanieDane d)
    {
        var alokacje = (d.Alokacje ?? []).OrderBy(a => a.RozrachunekId).Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.RozrachunekId:N}={a.Kwota:0.00}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{d.Cel}|{d.Okres}|{d.ZapisId:N}|{string.Join(';', alokacje)}"))[..12]);
    }
}
