using System.Diagnostics.CodeAnalysis;
using System.Xml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Komunikacja z KSeF dla jednej firmy (ADR-094). Każdy krok to osobna transakcja, a żądania do KSeF są poza transakcjami. Zamiar przesłania utrwalamy przed żądaniem,
/// więc po awarii w dowolnym miejscu następny przebieg wie, czy najpierw sprawdzić sesję, czy można wysłać.
/// </summary>
internal sealed class KsefProcesor(
    IKsefRepository ksef, IKsefGateway brama, IUnitOfWork uow, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<KsefOptions> options)
{
    /// <summary>Kody 400 przy przesyłaniu, które dotyczą sesji, a nie faktury: limit faktur, brak sesji, zły stan, przerwa serwisowa (OpenAPI KSeF 2.0).</summary>
    private static readonly HashSet<int> BledySesji = [21155, 21173, 21180, 21184];

    /// <summary>Ostateczne odmowy przyjęcia faktury: uprawnienia, załącznik, plik, semantyka.</summary>
    private static readonly HashSet<int> Odmowy = [410, 415, 430, 450];

    /// <summary>Przetwarzanie przerwane po stronie KSeF — faktury nie przyjęto i wolno ją przesłać ponownie.</summary>
    private static readonly HashSet<int> Przerwane = [405, 435, 500, 550];

    /// <summary>Kody wyjątków KSeF są pięciocyfrowe; mniejszy kod to sam stan HTTP, który nic nie mówi o fakturze.</summary>
    private const int PierwszyKodWyjatku = 10000;

    /// <summary>
    /// Awaria KSeF może trwać dłużej niż wszystkie próby, a fakturę offline trzeba dosłać w terminie — błędy łączności i odczytu nie wstrzymują jej, tylko rozrzedzają próby
    /// (do <see cref="KsefOptions.BackoffMaks"/>). Wolno tak robić, bo żaden z tych błędów nie prowadzi do ponownego przesłania bez sprawdzenia sesji.
    /// </summary>
    private int LimitLacznosci(WysylkaKsef w) => w.ZadeklarowanaOffline ? int.MaxValue : Opcje.MaksProb;

    private const int Duplikat = 440;
    private const int Sukces = 200;
    private const int SesjaOtwarta = 100;

    private KsefOptions Opcje => options.Value;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        if (KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), Opcje) is not { IsSuccess: true, Value: var polaczenie })
        {
            return 0;
        }

        var teraz = time.GetUtcNow();
        var wysylki = await ksef.DoObslugiAsync(polaczenie.Srodowisko, teraz, Opcje.MaksNaPrzebieg, cancellationToken).ConfigureAwait(false);
        var sesje = await ksef.SesjeNiezakonczoneAsync(polaczenie.Srodowisko, teraz.AddMinutes(-1), 5, cancellationToken).ConfigureAwait(false);

        // Najpierw to, co już mogło trafić do KSeF; błąd uwierzytelnienia albo limit kończy przebieg.
        foreach (var w in wysylki.Where(w => w.Status != StatusWysylkiKsef.Oczekuje))
        {
            if (await SprawdzAsync(polaczenie, w, cancellationToken).ConfigureAwait(false) is { } blad)
            {
                await PrzerwijAsync(polaczenie, wysylki, blad, cancellationToken).ConfigureAwait(false);
                return wysylki.Count;
            }
        }

        foreach (var grupa in wysylki.Where(w => w.Status == StatusWysylkiKsef.Oczekuje && w.NastepnaProbaO <= teraz).GroupBy(w => w.Formularz).ToList())
        {
            if (await WyslijAsync(polaczenie, grupa.Key, [.. grupa], cancellationToken).ConfigureAwait(false) is { } blad)
            {
                await PrzerwijAsync(polaczenie, wysylki, blad, cancellationToken).ConfigureAwait(false);
                return wysylki.Count;
            }
        }

        foreach (var s in sesje)
        {
            await OdswiezSesjeAsync(polaczenie, s, cancellationToken).ConfigureAwait(false);
        }

        return wysylki.Count;
    }

    private DateTimeOffset Za(int proby) => time.GetUtcNow() + Opcje.Odstep(proby, Los());

    [SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Rozrzut odstępów ponowień — bez znaczenia dla bezpieczeństwa.")]
    private static double Los() => Random.Shared.NextDouble();

    private async Task ZapiszAsync(Action zmiana, CancellationToken ct)
    {
        await uow.BeginAsync(ct).ConfigureAwait(false);
        zmiana();
        await uow.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Błąd dotyczący całego połączenia: zapis stanu i odłożenie wszystkich wysyłek bez zużywania prób.</summary>
    private Task PrzerwijAsync(PolaczenieKsef polaczenie, IReadOnlyList<WysylkaKsef> wysylki, BladKsef blad, CancellationToken ct) =>
        ZapiszAsync(
            () =>
            {
                var teraz = time.GetUtcNow();
                if (blad.Rodzaj == RodzajBleduKsef.Uwierzytelnienie)
                {
                    polaczenie.ZapiszSprawdzenie(blad.Opis, teraz);
                }

                var kiedy = teraz + (blad.PonowPo is { } p && p > TimeSpan.Zero ? p : blad.Rodzaj == RodzajBleduKsef.Limit ? Opcje.BackoffPodstawa : Opcje.Odstep(4, Los()));
                foreach (var w in wysylki.Where(w => w.NastepnaProbaO <= kiedy))
                {
                    w.Odloz(kiedy);
                }
            },
            ct);

    /// <summary>Zwraca błąd tylko wtedy, gdy dotyczy całego połączenia.</summary>
    private async Task<BladKsef?> SprawdzAsync(PolaczenieKsef polaczenie, WysylkaKsef w, CancellationToken ct)
    {
        if (w.Status == StatusWysylkiKsef.Przesylana)
        {
            if (await UzgodnijAsync(polaczenie, w, ct).ConfigureAwait(false) is { } blad)
            {
                return blad;
            }
        }

        if (w is { Status: StatusWysylkiKsef.Przetwarzana } && await StatusAsync(polaczenie, w, ct).ConfigureAwait(false) is { } bladStatusu)
        {
            return bladStatusu;
        }

        return w is { Status: StatusWysylkiKsef.Przyjeta, MaUpo: false } ? await UpoAsync(polaczenie, w, ct).ConfigureAwait(false) : null;
    }

    private static bool DotyczyPolaczenia(BladKsef blad) => blad.Rodzaj is RodzajBleduKsef.Limit or RodzajBleduKsef.Uwierzytelnienie;

    /// <summary>
    /// Nie wiemy, czy KSeF odebrał plik. Szukamy go w sesji po skrócie; uznajemy za nieodebrany dopiero, gdy sesja jest zakończona i go w niej nie ma.
    /// Stan sesji czytamy przed listą — odwrotna kolejność mogłaby pominąć fakturę odebraną między odczytami.
    /// </summary>
    private async Task<BladKsef?> UzgodnijAsync(PolaczenieKsef polaczenie, WysylkaKsef w, CancellationToken ct)
    {
        var status = await brama.StatusSesjiAsync(polaczenie, w.RefSesji!, ct).ConfigureAwait(false);
        if (status.Blad is { } b1)
        {
            return await NieudanyOdczytAsync(w, b1, ct).ConfigureAwait(false);
        }

        var faktury = await brama.FakturySesjiAsync(polaczenie, w.RefSesji!, ct).ConfigureAwait(false);
        if (faktury.Blad is { } b2)
        {
            return await NieudanyOdczytAsync(w, b2, ct).ConfigureAwait(false);
        }

        var teraz = time.GetUtcNow();
        if (faktury.Wartosc!.FirstOrDefault(f => f.Skrot == w.Skrot) is { } znaleziona)
        {
            await ZapiszAsync(() => w.PotwierdzOdbior(znaleziona.Referencja, teraz, teraz), ct).ConfigureAwait(false);
            return null;
        }

        if (status.Wartosc!.Kod is not (SesjaOtwarta or 170))
        {
            await ZapiszAsync(() => w.NieOdebrano(null, null, teraz, Opcje.MaksProb), ct).ConfigureAwait(false);
            return null;
        }

        if (status.Wartosc.Kod == SesjaOtwarta)
        {
            await brama.ZamknijSesjeAsync(polaczenie, w.RefSesji!, ct).ConfigureAwait(false);
        }

        await ZapiszAsync(() => w.Nierozstrzygnieta(status.Wartosc.Kod, status.Wartosc.Opis, Za(w.Proby), LimitLacznosci(w)), ct).ConfigureAwait(false);
        return null;
    }

    private async Task<BladKsef?> NieudanyOdczytAsync(WysylkaKsef w, BladKsef blad, CancellationToken ct)
    {
        if (DotyczyPolaczenia(blad))
        {
            return blad;
        }

        await ZapiszAsync(() => w.Nierozstrzygnieta(blad.Kod, blad.Opis, Za(w.Proby), LimitLacznosci(w)), ct).ConfigureAwait(false);
        return null;
    }

    private async Task<BladKsef?> StatusAsync(PolaczenieKsef polaczenie, WysylkaKsef w, CancellationToken ct)
    {
        var wynik = await brama.StatusFakturyAsync(polaczenie, w.RefSesji!, w.RefFaktury!, ct).ConfigureAwait(false);
        if (wynik.Blad is { } blad)
        {
            return await NieudanyOdczytAsync(w, blad, ct).ConfigureAwait(false);
        }

        var f = wynik.Wartosc!;
        var (kod, opis) = f.Status;
        var teraz = time.GetUtcNow();
        if (kod == Duplikat)
        {
            return await DuplikatAsync(polaczenie, w, f, ct).ConfigureAwait(false);
        }

        await ZapiszAsync(
            () =>
            {
                if (kod is 100 or 150)
                {
                    // Im dłużej KSeF przetwarza, tym rzadziej pytamy.
                    var minuty = Math.Clamp((teraz - (w.PrzeslanoO ?? teraz)).TotalMinutes / 2, 1, 30);
                    w.Odloz(teraz.AddMinutes(minuty));
                }
                else if (kod == Sukces)
                {
                    Przyjmij(w, f, opis, null);
                }
                else if (Odmowy.Contains(kod))
                {
                    w.Odrzuc(kod, opis, teraz);
                }
                else if (Przerwane.Contains(kod))
                {
                    w.NieOdebrano(kod, opis, Za(w.Proby), Opcje.MaksProb);
                }
                else
                {
                    w.Nierozstrzygnieta(kod, opis, Za(w.Proby), Opcje.MaksProb);
                }
            },
            ct).ConfigureAwait(false);
        return null;
    }

    private void Przyjmij(WysylkaKsef w, FakturaWSesjiKsef f, string? opis, string? sesja)
    {
        var teraz = time.GetUtcNow();
        if (f.NumerKsef is not { } numer)
        {
            w.Nierozstrzygnieta(f.Status.Kod, opis, Za(w.Proby), Opcje.MaksProb);
        }
        else if (w.Przyjmij(numer, f.DataNadania ?? teraz, f.Offline, teraz, sesja, f.Referencja) is { IsFailure: true } odmowa)
        {
            w.Nierozstrzygnieta(f.Status.Kod, odmowa.Error.Message, Za(w.Proby), Opcje.MaksProb);
        }
    }

    /// <summary>
    /// KSeF ma już fakturę o tym numerze. Jeżeli w pierwotnej sesji leży dokładnie nasz plik (ten sam skrót), to wcześniejsze przesłanie się powiodło — przejmujemy jego numer.
    /// Inny plik pod tym samym numerem to błąd, który musi wyjaśnić człowiek.
    /// </summary>
    private async Task<BladKsef?> DuplikatAsync(PolaczenieKsef polaczenie, WysylkaKsef w, FakturaWSesjiKsef f, CancellationToken ct)
    {
        FakturaWSesjiKsef? pierwotna = null;
        if (f.PierwotnaSesja is { } sesja)
        {
            var faktury = await brama.FakturySesjiAsync(polaczenie, sesja, ct).ConfigureAwait(false);
            if (faktury.Blad is { } blad)
            {
                if (blad.Rodzaj != RodzajBleduKsef.Odmowa)
                {
                    return await NieudanyOdczytAsync(w, blad, ct).ConfigureAwait(false);
                }
            }
            else
            {
                pierwotna = faktury.Wartosc!.FirstOrDefault(x => x.Skrot == w.Skrot && x.Status.Kod == Sukces && x.NumerKsef is not null);
            }
        }

        await ZapiszAsync(
            () =>
            {
                if (pierwotna is null)
                {
                    w.Odrzuc(f.Status.Kod, f.PierwotnyNumerKsef is { } numer ? $"{f.Status.Opis} ({numer})" : f.Status.Opis, time.GetUtcNow());
                }
                else
                {
                    Przyjmij(w, pierwotna, f.Status.Opis, f.PierwotnaSesja);
                }
            },
            ct).ConfigureAwait(false);
        return null;
    }

    private async Task<BladKsef?> UpoAsync(PolaczenieKsef polaczenie, WysylkaKsef w, CancellationToken ct)
    {
        var upo = await brama.PobierzUpoAsync(polaczenie, w.RefSesji!, w.RefFaktury!, ct).ConfigureAwait(false);
        if (upo.Blad is { } blad && DotyczyPolaczenia(blad))
        {
            return blad;
        }

        await ZapiszAsync(
            () =>
            {
                if (upo.Wartosc is { } tresc && CzyUpoFaktury(tresc, w))
                {
                    ksef.Add(new PlikKsef(new PlikKsefId(ids.NewId()), w.TenantId, w.Id, RodzajPlikuKsef.Upo, tresc, time.GetUtcNow()));
                    w.ZapiszUpo();
                }
                else
                {
                    w.UpoNiedostepne(Za(w.Proby), Opcje.MaksProb);
                }
            },
            ct).ConfigureAwait(false);
        return null;
    }

    /// <summary>UPO musi dotyczyć tej faktury: ten sam numer KSeF i skrót przesłanego pliku (<c>upo-v4-3.xsd</c>).</summary>
    private static bool CzyUpoFaktury(byte[] tresc, WysylkaKsef w)
    {
        try
        {
            using var strumien = new MemoryStream(tresc, writable: false);
            return BezpiecznyXml.Wczytaj(strumien, 5_000_000).Descendants().Where(e => e.Name.LocalName == "Dokument").Any(d =>
                d.Elements().Any(e => e.Name.LocalName == "NumerKSeFDokumentu" && e.Value.Trim() == w.NumerKsef)
                && d.Elements().Any(e => e.Name.LocalName == "SkrotDokumentu" && e.Value.Trim() == w.Skrot));
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>Wysyła faktury jednej struktury we wspólnej sesji. Zwraca błąd dotyczący całego połączenia.</summary>
    private async Task<BladKsef?> WyslijAsync(PolaczenieKsef polaczenie, FormularzKsef formularz, IReadOnlyList<WysylkaKsef> wysylki, CancellationToken ct)
    {
        var otwarta = await brama.OtworzSesjeAsync(polaczenie, formularz, ct).ConfigureAwait(false);
        if (otwarta.Blad is { } blad)
        {
            if (DotyczyPolaczenia(blad))
            {
                return blad;
            }

            // Bez sesji nic nie wyszło; niepewne otwarcie zostawia najwyżej pustą sesję, którą KSeF anuluje.
            await ZapiszAsync(() => wysylki.ToList().ForEach(w => w.NieOdebrano(blad.Kod, blad.Opis, Za(w.Proby), LimitLacznosci(w))), ct).ConfigureAwait(false);
            return null;
        }

        using var robocza = otwarta.Wartosc!;
        var sesja = SesjaKsef.Otworz(new SesjaKsefId(ids.NewId()), tenant.Current!.Value, polaczenie.Srodowisko, robocza.Referencja, robocza.WaznaDo, time.GetUtcNow());
        await ZapiszAsync(
            () =>
            {
                ksef.Add(sesja);
                polaczenie.ZapiszSprawdzenie(null, time.GetUtcNow());
            },
            ct).ConfigureAwait(false);
        BladKsef? koniec = null;
        foreach (var w in wysylki)
        {
            if (await PrzeslijAsync(polaczenie, sesja, robocza, w, ct).ConfigureAwait(false) is { } przerwanie)
            {
                koniec = przerwanie;
                break;
            }
        }

        var zamknieta = await brama.ZamknijSesjeAsync(polaczenie, sesja.Referencja, ct).ConfigureAwait(false);
        if (zamknieta.Blad is null)
        {
            await ZapiszAsync(() => sesja.Zamknij(time.GetUtcNow()), ct).ConfigureAwait(false);
        }

        return koniec is { } k && DotyczyPolaczenia(k) ? k : null;
    }

    /// <summary>Zwraca błąd, po którym nie należy przesyłać następnych faktur w tej sesji.</summary>
    private async Task<BladKsef?> PrzeslijAsync(PolaczenieKsef polaczenie, SesjaKsef sesja, ISesjaRoboczaKsef robocza, WysylkaKsef w, CancellationToken ct)
    {
        var plik = await ksef.PlikAsync(w.Id, RodzajPlikuKsef.Faktura, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Brak pliku wysyłki {w.Id.Value}.");

        // Zamiar w bazie przed żądaniem: od tej chwili awaria oznacza „sprawdź w sesji”, a nie „wyślij jeszcze raz”.
        await ZapiszAsync(() => w.RozpocznijPrzesylanie(sesja, time.GetUtcNow() + TimeSpan.FromSeconds(Opcje.TimeoutSekundy * 2)), ct).ConfigureAwait(false);
        var wynik = await brama.WyslijFaktureAsync(polaczenie, robocza, new PlikDoWyslaniaKsef(plik.Tresc, w.ZadeklarowanaOffline, w.SkrotKorygowanej), ct).ConfigureAwait(false);
        var teraz = time.GetUtcNow();
        if (wynik.Blad is not { } blad)
        {
            await ZapiszAsync(() => w.PotwierdzOdbior(wynik.Wartosc!, teraz, teraz.AddSeconds(5)), ct).ConfigureAwait(false);
            return null;
        }

        switch (blad.Rodzaj)
        {
            case RodzajBleduKsef.Niepewny:
                await ZapiszAsync(() => w.Nierozstrzygnieta(blad.Kod, blad.Opis, Za(0), LimitLacznosci(w)), ct).ConfigureAwait(false);
                return blad;
            case RodzajBleduKsef.Odmowa when blad.Kod is >= PierwszyKodWyjatku and { } kod && !BledySesji.Contains(kod):
                await ZapiszAsync(() => w.Odrzuc(blad.Kod, blad.Opis, teraz), ct).ConfigureAwait(false);
                return null;
            default:
                await ZapiszAsync(() => w.NieOdebrano(blad.Kod, blad.Opis, Za(w.Proby), Opcje.MaksProb, !DotyczyPolaczenia(blad)), ct).ConfigureAwait(false);
                return blad;
        }
    }

    /// <summary>Końcowy stan sesji; sesję otwartą po awarii zamyka.</summary>
    private async Task OdswiezSesjeAsync(PolaczenieKsef polaczenie, SesjaKsef sesja, CancellationToken ct)
    {
        var status = await brama.StatusSesjiAsync(polaczenie, sesja.Referencja, ct).ConfigureAwait(false);
        if (status.Wartosc is not { } s)
        {
            return;
        }

        if (s.Kod == SesjaOtwarta)
        {
            await brama.ZamknijSesjeAsync(polaczenie, sesja.Referencja, ct).ConfigureAwait(false);
        }

        await ZapiszAsync(() => sesja.ZapiszStatus(s.Kod, s.Opis, time.GetUtcNow()), ct).ConfigureAwait(false);
    }
}

/// <summary>Uruchamia <see cref="KsefProcesor"/> w kontekście każdej firmy osobno; błąd jednej firmy nie zatrzymuje pozostałych.</summary>
public sealed partial class KsefJobRunner(IServiceScopeFactory scopes, IOptions<KsefOptions> options, ILogger<KsefJobRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.WysylkaWlaczona)
        {
            return 0;
        }

        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var razem = 0;
        foreach (var firma in firmy)
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            try
            {
                razem += await scope.ServiceProvider.GetRequiredService<KsefProcesor>().RunAsync(cancellationToken).ConfigureAwait(false);
                await scope.ServiceProvider.GetRequiredService<PilnowanieOffline>().RunAsync(cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // izolacja firm: każdy błąd kończy tylko przebieg tej firmy
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogFirma(ex, firma);
            }
        }

        return razem;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Obsługa KSeF dla firmy {TenantId} zakończyła się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}

/// <summary>Zadanie w tle: wysyłka, sprawdzanie stanu i pobieranie UPO.</summary>
internal sealed class KsefJob(IServiceScopeFactory scopes, IOptions<KsefOptions> options) : IRecurringJob
{
    public string Name => "ksef-wysylka";

    public string CronExpression => options.Value.Cron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KsefJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
