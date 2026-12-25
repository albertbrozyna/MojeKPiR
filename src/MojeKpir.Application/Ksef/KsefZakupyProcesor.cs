using System.Diagnostics.CodeAnalysis;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Przyrostowe pobieranie faktur zakupu jednej firmy (ADR-097, <c>przyrostowe-pobieranie-faktur.md</c> i <c>hwm.md</c>, V-06). Faktury strony i przesunięcie punktu zapisuje jedna
/// transakcja, a żądania do KSeF są poza transakcjami: po przerwaniu w dowolnym miejscu następny przebieg zaczyna od ostatniej zapisanej faktury, a powtórzone odsiewa numer KSeF.
/// </summary>
internal sealed class KsefZakupyProcesor(
    IKsefRepository ksef, IKsefZakupyRepository zakupy, IUzgodnienieKsefRepository sprzedaz, IKsefZakupyGateway brama, IUnitOfWork uow, ITenantContext tenant, IIdGenerator ids, TimeProvider time,
    IOptions<KsefOptions> options)
{
    /// <summary>„Data początkowa późniejsza niż znacznik HWM” — od ostatniego razu nic nie przybyło.</summary>
    private const int NicNowego = 21183;

    private const int MaksZnakow = 10_000_000;

    private KsefOptions Opcje => options.Value;

    /// <summary>Czy w tym wywołaniu wykonano przebieg (zakupów albo listy sprzedaży, ADR-101).</summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        if (KsefZakupySupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), Opcje) is not { IsSuccess: true, Value: var polaczenie })
        {
            return false;
        }

        List<ImportKsef> importy = [];
        foreach (var zakres in Enum.GetValues<ZakresImportuKsef>())
        {
            if (await zakupy.ImportAsync(polaczenie.Srodowisko, zakres, cancellationToken).ConfigureAwait(false) is { } import)
            {
                importy.Add(import);
            }
        }

        var wykonano = false;
        foreach (var import in importy)
        {
            // Limit żądań KSeF jest wspólny dla obu list: odmowa przy jednej wstrzymuje też drugą, a budżet stron jest dzielony.
            var teraz = time.GetUtcNow();
            if (import.CzasNaPrzebieg(teraz) && !importy.Exists(i => i.WstrzymanyDo > teraz))
            {
                await PrzebiegAsync(polaczenie, import, Strony(import, importy.Count(i => i.NastepnyO is not null) > 1), cancellationToken).ConfigureAwait(false);
                wykonano = true;
            }
        }

        return wykonano;
    }

    private int Strony(ImportKsef import, bool obie) =>
        import.Zakres == ZakresImportuKsef.Sprzedaz ? Opcje.Pobieranie.MaksStronSprzedazy
        : obie ? Math.Max(1, Opcje.Pobieranie.MaksStron - Opcje.Pobieranie.MaksStronSprzedazy) : Opcje.Pobieranie.MaksStron;

    private async Task PrzebiegAsync(PolaczenieKsef polaczenie, ImportKsef import, int strony, CancellationToken cancellationToken)
    {
        // Zajęcie przebiegu z kontrolą współbieżności (xmin): druga instancja programu dostanie konflikt i nie wyśle żadnego żądania.
        await ZapiszAsync(
            () =>
            {
                import.DopasujNip(polaczenie.Nip);
                import.Rozpocznij(time.GetUtcNow());
            },
            cancellationToken).ConfigureAwait(false);
        var (kompletny, blad) = await ListaAsync(polaczenie, import, strony, cancellationToken).ConfigureAwait(false);
        var pliki = import.Zakres == ZakresImportuKsef.Zakup;
        blad ??= pliki ? await PlikiAsync(polaczenie, import, cancellationToken).ConfigureAwait(false) : null;

        var plik = blad is null && pliki ? await zakupy.NajblizszyPlikAsync(import.Srodowisko, cancellationToken).ConfigureAwait(false) : null;
        await ZapiszAsync(
            () =>
            {
                var teraz = time.GetUtcNow();
                if (blad is null)
                {
                    var najwczesniej = teraz + Opcje.Pobieranie.Kontynuacja;
                    import.Zakoncz(kompletny, !kompletny || plik <= najwczesniej ? najwczesniej : plik, teraz);
                }
                else if (blad.Rodzaj == RodzajBleduKsef.Limit)
                {
                    import.Wstrzymaj(blad.Opis, teraz + (blad.PonowPo is { } p && p > TimeSpan.Zero ? p : Opcje.Pobieranie.Kontynuacja));
                }
                else
                {
                    import.Niepowodzenie(blad.Kod, blad.Opis, teraz + Opcje.Odstep(import.Proby + 2, Los()), Opcje.Pobieranie.MaksProb);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    [SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Rozrzut odstępów ponowień — bez znaczenia dla bezpieczeństwa.")]
    private static double Los() => Random.Shared.NextDouble();

    private async Task ZapiszAsync(Action zmiana, CancellationToken ct)
    {
        await uow.BeginAsync(ct).ConfigureAwait(false);
        zmiana();
        await uow.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Kolejne strony i okna od osiągniętego punktu do znacznika HWM albo do limitu stron.</summary>
    private async Task<(bool Kompletny, BladKsef? Blad)> ListaAsync(PolaczenieKsef polaczenie, ImportKsef import, int strony, CancellationToken ct)
    {
        var o = Opcje.Pobieranie;
        var (od, koniec, strona) = Okno(import);
        for (var i = 0; i < strony; i++)
        {
            var wynik = await brama.ListaZakupowAsync(polaczenie, new ZapytanieZakupowKsef(od, koniec, strona, o.RozmiarStrony, import.Zakres), ct).ConfigureAwait(false);
            if (wynik.Blad is { } blad)
            {
                return blad.Kod == NicNowego ? (true, null) : (false, blad);
            }

            var w = wynik.Wartosc!;
            DateTimeOffset? ostatnia = w.Faktury.Count == 0 ? null : w.Faktury.Max(f => f.DataZapisu);
            await ZapiszStroneAsync(import, w, ostatnia, koniec, ct).ConfigureAwait(false);
            if (!w.Wiecej)
            {
                if (w.Hwm is null)
                {
                    return (false, new BladKsef(RodzajBleduKsef.Niepewny, null, "KSeF nie podał znacznika kompletności listy (HWM)."));
                }

                if (koniec is null || w.Hwm < koniec)
                {
                    return (true, null);
                }

                (od, koniec, strona) = Okno(import);
            }
            else if (w.Ucieta)
            {
                if (ostatnia is null || import.Punkt <= od)
                {
                    return (false, new BladKsef(RodzajBleduKsef.Niepewny, null, "KSeF zwrócił uciętą listę bez możliwości kontynuacji."));
                }

                (od, koniec, strona) = Okno(import);
            }
            else
            {
                strona++;
            }
        }

        return (false, null);
    }

    /// <summary>Koniec okna podajemy tylko dla zaległości; ostatnie okno kończy znacznik HWM.</summary>
    private (DateTimeOffset Od, DateTimeOffset? Koniec, int Strona) Okno(ImportKsef import)
    {
        var koniec = import.Punkt.AddDays(Opcje.Pobieranie.OknoDni);
        return (import.Punkt, koniec < time.GetUtcNow() ? koniec : null, 0);
    }

    private async Task ZapiszStroneAsync(ImportKsef import, StronaZakupowKsef w, DateTimeOffset? ostatnia, DateTimeOffset? koniec, CancellationToken ct)
    {
        var faktury = w.Faktury.DistinctBy(f => f.NumerKsef).ToList();
        List<string> numery = [.. faktury.Select(f => f.NumerKsef)];
        var zakup = import.Zakres == ZakresImportuKsef.Zakup;
        var znane = zakup
            ? await zakupy.ZnaneNumeryAsync(import.Srodowisko, numery, ct).ConfigureAwait(false) : await sprzedaz.ZnaneNumeryAsync(import.Srodowisko, numery, ct).ConfigureAwait(false);
        await ZapiszAsync(
            () =>
            {
                var teraz = time.GetUtcNow();
                var nowe = faktury.Where(f => !znane.Contains(f.NumerKsef)).ToList();
                foreach (var f in nowe)
                {
                    if (zakup)
                    {
                        zakupy.Add(FakturaZakupuKsef.Wykryj(new FakturaZakupuKsefId(ids.NewId()), tenant.Current!.Value, import.Srodowisko, f, teraz));
                    }
                    else
                    {
                        sprzedaz.Add(new FakturaSprzedazyKsef(new FakturaSprzedazyKsefId(ids.NewId()), tenant.Current!.Value, import.Srodowisko, f, teraz));
                    }
                }

                import.ZapiszStrone(nowe.Count, ostatnia, w.Hwm, teraz);
                if (!w.Wiecej)
                {
                    import.ZamknijOkno(w.Hwm is { } hwm ? hwm < koniec || koniec is null ? hwm : koniec : null);
                }
            },
            ct).ConfigureAwait(false);
    }

    /// <summary>Pobiera i archiwizuje brakujące pliki. Zwraca błąd dotyczący całego połączenia.</summary>
    private async Task<BladKsef?> PlikiAsync(PolaczenieKsef polaczenie, ImportKsef import, CancellationToken ct)
    {
        var o = Opcje.Pobieranie;
        foreach (var f in await zakupy.DoPobraniaAsync(import.Srodowisko, time.GetUtcNow(), o.MaksPlikow, ct).ConfigureAwait(false))
        {
            var wynik = await brama.PobierzFaktureAsync(polaczenie, f.NumerKsef, ct).ConfigureAwait(false);
            if (wynik.Blad is { Rodzaj: RodzajBleduKsef.Limit or RodzajBleduKsef.Uwierzytelnienie } blad)
            {
                return blad;
            }

            await ZapiszAsync(
                () =>
                {
                    var teraz = time.GetUtcNow();
                    var nastepna = teraz + o.Kontynuacja;
                    import.Przedluz(teraz);
                    if (wynik.Wartosc is not { } tresc)
                    {
                        f.PlikNiedostepny(FakturaZakupuKsef.ProblemPobranie, wynik.Blad?.Opis, nastepna, o.MaksProb);
                    }
                    else if (PlikKsef.SkrotPliku(tresc) == f.Skrot && Niezgodnosc(tresc, f) is { } opis)
                    {
                        f.OdrzucPlik(opis);
                    }
                    else if (f.PrzyjmijPlik(new PlikFakturyZakupuKsefId(ids.NewId()), tresc, teraz, nastepna, o.MaksProb) is { } plik)
                    {
                        zakupy.Add(plik);
                    }
                },
                ct).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Plik FA musi mieć ten sam numer faktury i NIP sprzedawcy co lista KSeF. Innych struktur (np. FA_RR, PEF) nie znamy — zostaje sam skrót.</summary>
    private static string? Niezgodnosc(byte[] tresc, FakturaZakupuKsef f)
    {
        XDocument dokument;
        try
        {
            using var strumien = new MemoryStream(tresc, writable: false);
            dokument = BezpiecznyXml.Wczytaj(strumien, MaksZnakow);
        }
        catch (XmlException)
        {
            return "XML";
        }

        if (!OdczytFa.CzyFaktura(dokument))
        {
            return null;
        }

        string? Pole(string rodzic, string nazwa) => dokument.Root!.Elements().Where(e => e.Name.LocalName == rodzic).Descendants().FirstOrDefault(e => e.Name.LocalName == nazwa)?.Value.Trim();
        return DokumentZakupu.NormalizujNumer(Pole("Fa", "P_2")) != DokumentZakupu.NormalizujNumer(f.NumerFaktury) ? "P_2"
            : DokumentZakupu.NormalizujNip(Pole("Podmiot1", "NIP")) != DokumentZakupu.NormalizujNip(f.SprzedawcaNip) ? "NIP" : null;
    }
}

/// <summary>Uruchamia <see cref="KsefZakupyProcesor"/> dla każdej firmy osobno; błąd jednej firmy nie zatrzymuje pozostałych.</summary>
public sealed partial class KsefZakupyJobRunner(IServiceScopeFactory scopes, IOptions<KsefOptions> options, ILogger<KsefZakupyJobRunner> logger)
{
    /// <summary>Liczba firm, dla których wykonano przebieg.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.PobieranieWlaczone)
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
                razem += await scope.ServiceProvider.GetRequiredService<KsefZakupyProcesor>().RunAsync(cancellationToken).ConfigureAwait(false) ? 1 : 0;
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Pobieranie faktur z KSeF dla firmy {TenantId} zakończyło się błędem")]
    private partial void LogFirma(Exception ex, Guid tenantId);
}

/// <summary>Zadanie w tle: sprawdza co minutę, której firmie minął termin pobierania.</summary>
internal sealed class KsefZakupyJob(IServiceScopeFactory scopes, IOptions<KsefOptions> options) : IRecurringJob
{
    public string Name => "ksef-zakupy";

    public string CronExpression => options.Value.Cron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KsefZakupyJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
