using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

/// <summary>Odpowiedź z pochodzeniem. <see cref="Nieaktualna"/> — dotyczy wcześniejszego dnia niż pytany.</summary>
public sealed record OdpowiedzUslugi<T>(T Dane, ZrodloWeryfikacji Zrodlo, DateOnly Dzien, DateTimeOffset PobranoO, bool Nieaktualna, string? Powod);

/// <summary>
/// Zadaje pytanie usłudze: najpierw pamięć odpowiedzi z tego samego dnia, potem usługa (w trybie online i w granicach limitu), a gdy nie odpowie — starsza odpowiedź
/// oznaczona jako nieaktualna. Bez żadnej odpowiedzi zwraca powód z <see cref="WeryfikacjeBledy"/>.
/// </summary>
public sealed class OdpytywanieUslug(IWeryfikacjeMagazyn magazyn, IBusinessCalendar kalendarz, TimeProvider time)
{
    public async Task<Result<OdpowiedzUslugi<T>>> ZapytajAsync<T>(
        string usluga, IReadOnlyList<string> klucz, DateOnly dzien, UslugaOptions opcje, int limit, Func<CancellationToken, Task<Result<T>>> pobierz, CancellationToken ct)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(opcje);
        ArgumentNullException.ThrowIfNull(pobierz);
        var skrot = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', klucz))));
        var dzis = kalendarz.Today();
        var teraz = time.GetUtcNow();
        var zapamietana = await magazyn.OstatniaAsync(usluga, skrot, dzien, ct).ConfigureAwait(false);
        if (zapamietana is not null && zapamietana.Dzien == dzien && (dzien < dzis || teraz - zapamietana.PobranoO < TimeSpan.FromMinutes(opcje.CacheMinuty)))
        {
            return Zapamietana<T>(zapamietana, ZrodloWeryfikacji.Cache, dzien, null);
        }

        Error powod;
        if (opcje.Tryb != TrybWeryfikacji.Online)
        {
            powod = WeryfikacjeBledy.Wylaczona;
        }
        else if (!await magazyn.ZajmijZapytanieAsync(usluga, dzis, limit, ct).ConfigureAwait(false))
        {
            powod = WeryfikacjeBledy.Limit;
        }
        else
        {
            var wynik = await pobierz(ct).ConfigureAwait(false);
            if (wynik.IsSuccess)
            {
                await magazyn.ZapiszAsync(usluga, skrot, new OdpowiedzZapamietana(JsonSerializer.Serialize(wynik.Value), dzien, teraz), ct).ConfigureAwait(false);
                return new OdpowiedzUslugi<T>(wynik.Value, ZrodloWeryfikacji.Online, dzien, teraz, false, null);
            }

            powod = wynik.Error;
            if (powod.Code == WeryfikacjeBledy.Limit.Code)
            {
                await magazyn.WyczerpLimitAsync(usluga, dzis, limit, ct).ConfigureAwait(false);
            }
        }

        return zapamietana is null
            ? powod
            : Zapamietana<T>(zapamietana, opcje.Tryb == TrybWeryfikacji.Online ? ZrodloWeryfikacji.Cache : ZrodloWeryfikacji.Offline, dzien, powod.Code);
    }

    private static OdpowiedzUslugi<T> Zapamietana<T>(OdpowiedzZapamietana z, ZrodloWeryfikacji zrodlo, DateOnly dzien, string? powod) =>
        new(JsonSerializer.Deserialize<T>(z.Tresc)!, zrodlo, z.Dzien, z.PobranoO, z.Dzien != dzien, powod);
}

/// <summary>Sprawdza kontrahenta w rejestrach i zapisuje dowód (ADR-095). Wynik jest informacją: niczego nie blokuje.</summary>
public sealed class SprawdzanieKontrahentow(
    OdpytywanieUslug uslugi, IBialaListaVatClient wykaz, IViesClient vies, IWeryfikacjaKontrahentaRepository weryfikacje, IFieldEncryptor encryptor, IFirmaRepository firmy,
    IBusinessCalendar kalendarz, IIdGenerator ids, TimeProvider time, IOptions<BialaListaOptions> opcjeWykazu, IOptions<ViesOptions> opcjeVies)
{
    public const string UslugaStatus = "wykaz.status";
    public const string UslugaRachunek = "wykaz.rachunek";
    public const string UslugaPodmiot = "wykaz.podmiot";
    public const string UslugaVies = "vies";

    /// <summary>Ile lat wstecz przed rokiem sprawdzania wykaz podaje dane (art. 96b ust. 2 ustawy o VAT).</summary>
    private const int LataWstecz = 5;

    public static readonly Error BrakNip = Error.BusinessRule("weryfikacja.brak_nip", "Kontrahent nie ma NIP, więc nie da się go sprawdzić w wykazie podatników VAT.");
    public static readonly Error BrakVatUe = Error.BusinessRule("weryfikacja.brak_vat_ue", "Kontrahent nie ma numeru VAT UE ani NIP, więc nie da się go sprawdzić w VIES.");
    public static readonly Error RachunekZagraniczny = Error.BusinessRule("weryfikacja.rachunek_zagraniczny", "W wykazie są tylko polskie rachunki.");

    public Result<DateOnly> Dzien(DateOnly? podany)
    {
        var dzis = kalendarz.Today();
        return podany is not { } d ? dzis
            : d > dzis || d < new DateOnly(dzis.Year - LataWstecz, 1, 1)
                ? Error.Validation("weryfikacja.dzien", "Wykaz podaje dane od pięciu lat wstecz do dziś.", new Dictionary<string, string[]> { ["data"] = ["Wykaz podaje dane od pięciu lat wstecz do dziś."] })
                : d;
    }

    public async Task<Result<WeryfikacjaKontrahenta>> StatusAsync(Kontrahent k, DateOnly dzien, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        if (k.Nip is not { } nip)
        {
            return BrakNip;
        }

        var odpowiedz = await StatusWykazuAsync(nip, dzien, ct).ConfigureAwait(false);
        if (BrakOdpowiedziBezSladu(odpowiedz) is { } blad)
        {
            return blad;
        }

        return Dowod(k, odpowiedz, RodzajWeryfikacji.WykazStatus, nip, dzien, s => (s.Status == StatusWykazu.Czynny, s.Status, s.IdentyfikatorZapytania, s.CzasZrodla));
    }

    public async Task<Result<WeryfikacjaKontrahenta>> RachunekAsync(Kontrahent k, RachunekKontrahenta r, DateOnly dzien, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        ArgumentNullException.ThrowIfNull(r);
        if (k.Nip is not { } nip)
        {
            return BrakNip;
        }

        var numer = await encryptor.DecryptAsync(r.NumerZaszyfrowany, KontrahenciSupport.Context(r.TenantId, r.Id.Value), ct).ConfigureAwait(false);
        if (Iban.Create(numer) is not { IsSuccess: true, Value.Nrb: { } nrb })
        {
            return RachunekZagraniczny;
        }

        var opcje = opcjeWykazu.Value;
        var odpowiedz = await uslugi.ZapytajAsync(
            UslugaRachunek, [nip, nrb], dzien, opcje, opcje.LimitRachunkow, c => wykaz.SprawdzRachunekAsync(nip, nrb, dzien, c), ct).ConfigureAwait(false);
        if (BrakOdpowiedziBezSladu(odpowiedz) is { } blad)
        {
            return blad;
        }

        // „Nie” oznacza też podmiot, który nie jest podatnikiem czynnym: jego rachunków wykaz nie zawiera. Te przypadki rozdziela status.
        string? status = null;
        if (odpowiedz is { IsSuccess: true, Value: { Nieaktualna: false, Dane.Przypisany: false } })
        {
            status = await StatusWykazuAsync(nip, dzien, ct).ConfigureAwait(false) is { IsSuccess: true, Value: { Nieaktualna: false } s } ? s.Dane.Status : null;
        }

        if (odpowiedz is { IsSuccess: true, Value.Nieaktualna: false })
        {
            r.UstawWeryfikacje(
                odpowiedz.Value.Dane.Przypisany ? StatusRachunku.NaWykazie : status is null or StatusWykazu.Czynny ? StatusRachunku.SpozaWykazu : StatusRachunku.BezPodatnikaCzynnego, dzien);
        }

        return Dowod(k, odpowiedz, RodzajWeryfikacji.WykazRachunek, nip, dzien, o => (o.Przypisany, o.Przypisany ? StatusWykazu.Czynny : status, o.IdentyfikatorZapytania, o.CzasZrodla), r);
    }

    public async Task<Result<WeryfikacjaKontrahenta>> ViesAsync(Kontrahent k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        var numer = k.RodzajIdentyfikatora switch
        {
            RodzajIdentyfikatora.NumerVatUe => NumerVatUe.Create(k.Identyfikator),
            RodzajIdentyfikatora.Nip => NumerVatUe.Create("PL" + k.Identyfikator),
            _ => BrakVatUe,
        };
        if (numer.IsFailure)
        {
            return BrakVatUe;
        }

        var opcje = opcjeVies.Value;
        NumerVatUe? pytajacy = null;
        if (opcje.PrzekazujNumerFirmy && (await firmy.GetAsync(ct).ConfigureAwait(false))?.Nip is { } wlasny && NumerVatUe.Create("PL" + wlasny) is { IsSuccess: true } w)
        {
            pytajacy = w.Value;
        }

        // VIES odpowiada tylko na dzień zapytania. Identyfikator należy do pytającego, dlatego jest częścią klucza pamięci.
        var dzis = kalendarz.Today();
        var odpowiedz = await uslugi.ZapytajAsync(
            UslugaVies, [numer.Value.Value, pytajacy?.Value ?? string.Empty], dzis, opcje, opcje.LimitDobowy, c => vies.SprawdzNumerAsync(numer.Value, pytajacy, c), ct).ConfigureAwait(false);
        return BrakOdpowiedziBezSladu(odpowiedz) is { } blad
            ? blad
            : Dowod(k, odpowiedz, RodzajWeryfikacji.Vies, numer.Value.Value, dzis, v => (v.Wazny, null, v.IdentyfikatorZapytania, v.CzasZrodla));
    }

    public Task<Result<OdpowiedzUslugi<PodmiotWykazu>>> PodmiotAsync(string nip, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        var opcje = opcjeWykazu.Value;
        return uslugi.ZapytajAsync(UslugaPodmiot, [nip], dzis, opcje, opcje.LimitDanychPodmiotu, c => wykaz.PobierzDanePodmiotuAsync(nip, dzis, c), ct);
    }

    private Task<Result<OdpowiedzUslugi<StatusWykazu>>> StatusWykazuAsync(string nip, DateOnly dzien, CancellationToken ct)
    {
        var opcje = opcjeWykazu.Value;
        return uslugi.ZapytajAsync(UslugaStatus, [nip], dzien, opcje, opcje.LimitStatusow, c => wykaz.SprawdzNipAsync(nip, dzien, c), ct);
    }

    /// <summary>Wyłączona usługa to ustawienie programu, nie próba sprawdzenia — nie zostawia dowodu.</summary>
    private static Error? BrakOdpowiedziBezSladu<T>(Result<OdpowiedzUslugi<T>> odpowiedz)
        where T : class => odpowiedz.IsFailure && odpowiedz.Error.Code == WeryfikacjeBledy.Wylaczona.Code ? odpowiedz.Error : null;

    private WeryfikacjaKontrahenta Dowod<T>(
        Kontrahent k, Result<OdpowiedzUslugi<T>> odpowiedz, RodzajWeryfikacji rodzaj, string identyfikator, DateOnly dzien, Func<T, (bool Tak, string? Kod, string? Id, string? Czas)> odczytaj,
        RachunekKontrahenta? r = null)
        where T : class
    {
        DaneWeryfikacji dane;
        if (odpowiedz.IsFailure)
        {
            dane = new DaneWeryfikacji(rodzaj, identyfikator, dzien, WynikWeryfikacji.Nieustalony, ZrodloWeryfikacji.Brak, Powod: odpowiedz.Error.Code);
        }
        else
        {
            var o = odpowiedz.Value;
            var (tak, kod, id, czas) = odczytaj(o.Dane);
            dane = new DaneWeryfikacji(
                rodzaj, identyfikator, o.Dzien, tak ? WynikWeryfikacji.Potwierdzony : WynikWeryfikacji.Niepotwierdzony, o.Zrodlo, kod, id, czas, o.PobranoO, o.Nieaktualna, o.Powod);
        }

        var w = WeryfikacjaKontrahenta.Zapisz(
            new WeryfikacjaKontrahentaId(ids.NewId()), k.TenantId, k.Id, dane with { RachunekId = r?.Id.Value, RachunekMaskowany = r?.NumerMaskowany }, time.GetUtcNow());
        weryfikacje.Add(w);
        return w;
    }
}

/// <summary>Uruchamia codzienne sprawdzanie: każdy rachunek w osobnej transakcji, firmy po kolei; kończy, gdy usługa przestaje odpowiadać.</summary>
public sealed class ReweryfikacjaRachunkow(IServiceScopeFactory scopes, IBusinessCalendar kalendarz, IOptions<BialaListaOptions> options)
{
    /// <summary>Jeden przebieg po wszystkich firmach.</summary>
    /// <returns>Liczba rachunków z odpowiedzią.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var opcje = options.Value;
        var dzis = kalendarz.Today();
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWeryfikacjeMagazyn>().UsunStarszeAsync(dzis.AddDays(-opcje.PrzechowujOdpowiedziDni), cancellationToken).ConfigureAwait(false);
            if (opcje.Tryb != TrybWeryfikacji.Online || !opcje.CodzienneSprawdzanie)
            {
                return 0;
            }

            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var sprawdzone = 0;
        foreach (var firma in firmy)
        {
            var kolejka = await WFirmieAsync(
                firma, sp => sp.GetRequiredService<IWeryfikacjaKontrahentaRepository>().DoSprawdzeniaAsync(dzis, opcje.MaksRachunkowFirmy, cancellationToken), cancellationToken).ConfigureAwait(false);
            foreach (var (kontrahentId, rachunekId) in kolejka)
            {
                var wynik = await WFirmieAsync(firma, sp => SprawdzAsync(sp, kontrahentId, rachunekId, dzis, cancellationToken), cancellationToken).ConfigureAwait(false);
                if (wynik == false)
                {
                    return sprawdzone;
                }

                sprawdzone += wynik == true ? 1 : 0;
            }
        }

        return sprawdzone;
    }

    /// <summary>Jeden rachunek.</summary>
    /// <returns><c>true</c> — jest odpowiedź, <c>false</c> — usługa nie odpowiada, <c>null</c> — tego rachunku nie da się sprawdzić.</returns>
    private static async Task<bool?> SprawdzAsync(IServiceProvider sp, KontrahentId kontrahentId, RachunekKontrahentaId rachunekId, DateOnly dzis, CancellationToken ct)
    {
        if (await sp.GetRequiredService<IKontrahentRepository>().GetAsync(kontrahentId, ct).ConfigureAwait(false) is not { } k
            || (await sp.GetRequiredService<IRachunekKontrahentaRepository>().ListAsync(kontrahentId, ct).ConfigureAwait(false)).FirstOrDefault(r => r.Id == rachunekId) is not { } r)
        {
            return null;
        }

        var wynik = await sp.GetRequiredService<SprawdzanieKontrahentow>().RachunekAsync(k, r, dzis, ct).ConfigureAwait(false);
        return wynik.IsFailure || wynik.Value.Powod == WeryfikacjeBledy.Odrzucona.Code ? null : wynik.Value is { Nieaktualna: false, Wynik: not WynikWeryfikacji.Nieustalony };
    }

    private async Task<T> WFirmieAsync<T>(Guid firma, Func<IServiceProvider, Task<T>> praca, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(new Domain.SharedKernel.Primitives.TenantId(firma), null);
        var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(ct).ConfigureAwait(false);
        try
        {
            var wynik = await praca(sp).ConfigureAwait(false);
            await unitOfWork.CommitAsync(ct).ConfigureAwait(false);
            return wynik;
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }
}
