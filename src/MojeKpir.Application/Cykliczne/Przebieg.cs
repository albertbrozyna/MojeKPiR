using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Cykliczne;

public sealed class CykliczneOptions
{
    public const string Section = "Cykliczne";

    public string Cron { get; set; } = "0 0/15 * * * ?";

    /// <summary>Godzina czasu polskiego, od której powstają faktury na dany dzień.</summary>
    public int OdGodziny { get; set; } = 6;

    /// <summary>Tyle terminów jednego harmonogramu najwyżej w jednym przebiegu (nadrabianie długiej przerwy); reszta w następnym.</summary>
    public int MaksTerminow { get; set; } = 24;
}

/// <summary>Rozlicza terminy: zapis w historii i przesunięcie harmonogramu idą zawsze razem z fakturą, w jednej transakcji.</summary>
internal sealed class RozliczanieTerminow(
    IHarmonogramFakturRepository repo, IFakturaRepository faktury, FakturaHarmonogramu fabryka, ICustomFieldsService poleWlasne, DniWolneKatalog dni, IBusinessCalendar kalendarz, IIdGenerator ids,
    TimeProvider time)
{
    public void ZapiszPominiete(HarmonogramFaktur h, IEnumerable<TerminFaktury> terminy, Guid? uzytkownik)
    {
        foreach (var t in terminy)
        {
            repo.Add(WystawienieCykliczne.Pominiety(new WystawienieCykliczneId(ids.NewId()), h, t, uzytkownik, time.GetUtcNow()));
        }
    }

    /// <summary>Zapisuje pominięcia stojące przed najbliższym terminem do wystawienia i zwraca ten termin.</summary>
    public TerminFaktury? NastepnyPoPominietych(HarmonogramFaktur h, Guid? uzytkownik)
    {
        while (h.Nierozliczone(dni.CzyWolny).FirstOrDefault() is { } t)
        {
            if (!h.CzyPominiety(t.Termin))
            {
                return t;
            }

            Pomin(h, t, uzytkownik);
        }

        return null;
    }

    public void Pomin(HarmonogramFaktur h, TerminFaktury t, Guid? uzytkownik)
    {
        ZapiszPominiete(h, [t], uzytkownik);
        h.Rozlicz(t, false, dni.CzyWolny);
    }

    /// <summary>Dodaje szkic faktury. Po terminie datą wystawienia jest dzisiaj — program nigdy nie wystawia faktury z datą wsteczną.</summary>
    public async Task<Result<SzkicTerminu>> SzkicAsync(HarmonogramFaktur h, TerminFaktury t, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        var szkic = await fabryka.ZbudujAsync(h, t, t.DataWystawienia < dzis ? dzis : t.DataWystawienia, h.Wystawiono + 1, ct).ConfigureAwait(false);
        if (szkic.IsFailure)
        {
            return szkic;
        }

        var f = szkic.Value.Faktura;
        faktury.Add(f);
        var pola = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, null, true, ct).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : szkic;
    }

    public void Zakoncz(HarmonogramFaktur h, TerminFaktury t, Faktura f, WynikTerminu wynik, string? uwaga, Guid? uzytkownik)
    {
        repo.Add(WystawienieCykliczne.ZFaktura(new WystawienieCykliczneId(ids.NewId()), h, t, wynik, f.Id.Value, f.BruttoRazem, uwaga, uzytkownik, time.GetUtcNow()));
        h.Rozlicz(t, true, dni.CzyWolny);
    }
}

/// <summary>
/// Automatyczny przebieg jednego harmonogramu. Każdy termin to osobna transakcja z blokadą wiersza, a unikalność terminu w bazie jest drugim zabezpieczeniem —
/// równoległe przebiegi i restart w dowolnym momencie dają najwyżej jedną fakturę. Wystawia tylko w dniu terminu i tylko z aktualnym potwierdzeniem; do KSeF nic nie zleca.
/// </summary>
internal sealed class PrzebiegHarmonogramu(
    IHarmonogramFakturRepository repo, IUnitOfWork uow, RozliczanieTerminow rozliczanie, WystawianieFaktur wystawianie, FakturaHarmonogramu fabryka, WysylkaFakturyCyklicznej wysylka,
    PowiadomieniaCykliczne powiadomienia, PrawoAutomatu prawo, IAuditLog audyt, IAuditChangeCollector zmiany, DniWolneKatalog dni, IBusinessCalendar kalendarz,
    TimeProvider time, IOptions<CykliczneOptions> options)
{
    private const string BrakKursu = "cykliczne.brak_kursu";

    public async Task RunAsync(Guid id, CancellationToken ct)
    {
        for (var i = 0; i < options.Value.MaksTerminow; i++)
        {
            await uow.BeginAsync(ct).ConfigureAwait(false);
            var (dalej, blad) = await TerminAsync(new HarmonogramFakturId(id), ct).ConfigureAwait(false);
            if (blad is not null)
            {
                // Faktura i zużyty numer znikają; zostaje tylko widoczny powód.
                await uow.RollbackAsync(ct).ConfigureAwait(false);
                await NiepowodzenieAsync(id, blad, blad.Code != BrakKursu, ct).ConfigureAwait(false);
                return;
            }

            try
            {
                await uow.CommitAsync(ct).ConfigureAwait(false);
            }
            catch (ConcurrencyConflictException)
            {
                // Ten termin załatwił już inny przebieg.
                return;
            }

            if (!dalej)
            {
                return;
            }
        }
    }

    /// <summary>Zapisuje powód: błąd danych wstrzymuje harmonogram, przejściowy (kurs, awaria) zostawia go do następnego przebiegu.</summary>
    public async Task NiepowodzenieAsync(Guid id, Error blad, bool wstrzymaj, CancellationToken ct)
    {
        await uow.BeginAsync(ct).ConfigureAwait(false);
        if (await repo.WolnyDoZmianyAsync(new HarmonogramFakturId(id), ct).ConfigureAwait(false) is { Status: StatusHarmonogramu.Aktywny } h)
        {
            // Ponawiany co kwadrans ten sam błąd zostawia jeden ślad dziennie.
            var znany = !wstrzymaj && h.Powod is { } p && p.Kod == blad.Code && kalendarz.ToBusinessDate(p.O) == kalendarz.Today();

            // Opis zapisujemy tylko, gdy wnosi coś ponad tłumaczony komunikat kodu.
            var opis = blad.Details is { Count: > 0 } ? HarmonogramySerwis.Opis(blad) : null;
            if (wstrzymaj)
            {
                h.WstrzymajZPowodu(blad.Code, opis ?? blad.Message, time.GetUtcNow());
            }
            else
            {
                h.OdnotujBlad(blad.Code, opis, time.GetUtcNow());
            }

            if (!znany)
            {
                await powiadomienia.NiepowodzenieAsync(h, wstrzymaj, ct).ConfigureAwait(false);
                await AudytAsync(h, wstrzymaj ? "cykliczne.wstrzymano" : "cykliczne.blad", AuditOutcome.Failure, blad.Code, ct).ConfigureAwait(false);
            }
        }

        await uow.CommitAsync(ct).ConfigureAwait(false);
    }

    private async Task<(bool Dalej, Error? Blad)> TerminAsync(HarmonogramFakturId id, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        if (await repo.WolnyDoZmianyAsync(id, ct).ConfigureAwait(false) is not { Status: StatusHarmonogramu.Aktywny, NastepnaData: { } data } h || data > dzis)
        {
            return (false, null);
        }

        // Dzień wystawienia liczymy jeszcze raz: kalendarz dni wolnych mógł się zmienić od zapisu.
        if (h.Nierozliczone(dni.CzyWolny).FirstOrDefault() is not { } t || t.DataWystawienia > dzis)
        {
            return (false, null);
        }

        if (h.CzyPominiety(t.Termin))
        {
            rozliczanie.Pomin(h, t, null);
            await AudytAsync(h, "cykliczne.pominieto", AuditOutcome.Success, null, ct).ConfigureAwait(false);
            return (true, null);
        }

        var zalegly = t.DataWystawienia < dzis;
        var uwaga = zalegly || h.Tryb == TrybHarmonogramu.Szkic ? null : await PrzeszkodaAutomatuAsync(h, ct).ConfigureAwait(false);
        var szkic = await rozliczanie.SzkicAsync(h, t, ct).ConfigureAwait(false);
        if (szkic.IsFailure)
        {
            return (false, szkic.Error);
        }

        var f = szkic.Value.Faktura;
        var wynik = zalegly ? WynikTerminu.ZaleglySzkic : WynikTerminu.Szkic;
        if (!zalegly && uwaga is null && h.TrybObowiazujacy != TrybHarmonogramu.Szkic)
        {
            if (f.Waluta != Faktura.WalutaKrajowa && f.Kurs is null)
            {
                return (false, Error.Failure(BrakKursu, "Nie udało się pobrać kursu waluty — program spróbuje ponownie."));
            }

            var wystawiona = await wystawianie.WystawAsync(f, ct).ConfigureAwait(false);
            if (wystawiona.IsFailure)
            {
                return (false, wystawiona.Error);
            }

            wynik = WynikTerminu.Wystawiona;
            uwaga = h.TrybObowiazujacy == TrybHarmonogramu.WystawIWyslij ? await wysylka.ZlecAsync(h, f, ct).ConfigureAwait(false) : null;
        }

        rozliczanie.Zakoncz(h, t, f, wynik, uwaga, null);
        await powiadomienia.FakturaAsync(h, t, f, wynik, uwaga, ct).ConfigureAwait(false);
        await AudytAsync(h, wynik == WynikTerminu.Wystawiona ? "cykliczne.wystawiono" : "cykliczne.szkic", AuditOutcome.Success, uwaga, ct).ConfigureAwait(false);
        await audyt.AppendAsync(
            new AuditRecord(
                AuditActorType.System, null, wynik == WynikTerminu.Wystawiona ? "cykliczne.wystawiono" : "cykliczne.szkic", FakturySupport.TypZasobu, f.Id.Value.ToString(), AuditOutcome.Success, null, null, null),
            ct).ConfigureAwait(false);
        return (true, null);
    }

    /// <summary>Automat działa tylko wtedy, gdy zgadza się wszystko, co potwierdził człowiek, a ten człowiek nadal może wystawiać faktury.</summary>
    private async Task<string?> PrzeszkodaAutomatuAsync(HarmonogramFaktur h, CancellationToken ct)
    {
        if (h.Potwierdzenie is not { } p)
        {
            return "cykliczne.uwaga.niepotwierdzony";
        }

        if (p.Odcisk != await fabryka.OdciskAsync(h, ct).ConfigureAwait(false))
        {
            h.CofnijPotwierdzenie();
            return "cykliczne.uwaga.dane_zmienione";
        }

        if (await prawo.MozeAsync(p.UzytkownikId, h.Tryb, ct).ConfigureAwait(false))
        {
            return null;
        }

        h.CofnijPotwierdzenie();
        return "cykliczne.uwaga.brak_uprawnien";
    }

    private Task AudytAsync(HarmonogramFaktur h, string akcja, AuditOutcome wynik, string? kod, CancellationToken ct)
    {
        var z = zmiany.Collect();
        return audyt.AppendAsync(new AuditRecord(AuditActorType.System, null, akcja, CykliczneSupport.TypZasobu, h.Id.Value.ToString(), wynik, kod, z.Before, z.After), ct);
    }
}

/// <summary>
/// Czy zgodę danej osoby można wykonać: musi być członkiem firmy z uprawnieniami do automatu i do wystawiania. Operator biura bez członkostwa nie może jej udzielić —
/// zgoda na faktury bez sprawdzania należy do firmy, w której imieniu powstają.
/// </summary>
internal sealed class PrawoAutomatu(ICzlonkostwoRepository czlonkowie, IRolaRepository role)
{
    public async Task<bool> MozeAsync(Guid uzytkownik, TrybHarmonogramu tryb, CancellationToken ct)
    {
        if ((await czlonkowie.ListAsync(ct).ConfigureAwait(false)).FirstOrDefault(c => c.JestAktywne && c.UserId.Value == uzytkownik) is not { } czlonek)
        {
            return false;
        }

        string[] wymagane = tryb == TrybHarmonogramu.WystawIWyslij
            ? [CykliczneSupport.Automat, "faktury.wystaw", "faktury.wysylka"] : [CykliczneSupport.Automat, "faktury.wystaw"];
        var kody = (await role.ListAsync(ct).ConfigureAwait(false)).Where(r => czlonek.Role.Contains(r.Id.Value)).SelectMany(r => r.Uprawnienia).ToHashSet(StringComparer.Ordinal);
        return wymagane.All(kody.Contains);
    }
}

/// <summary>Wiadomość do kontrahenta z tym samym szablonem, którego używa wysyłka ręczna.</summary>
internal sealed class WysylkaFakturyCyklicznej(
    IKontrahenciQueries kontrahenci, IWysylkaFakturyRepository wysylki, PdfFakturyService pdf, IEmailSender poczta, ICustomFieldsService polaWlasne, IRuleSetResolver reguly, ITranslator translator,
    IIdGenerator ids, TimeProvider time)
{
    /// <summary>Zwraca kod powodu, dla którego wiadomość nie wyjdzie; faktura jest wtedy wystawiona, a wysłanie zostaje człowiekowi.</summary>
    public async Task<string?> ZlecAsync(HarmonogramFaktur h, Faktura f, CancellationToken ct)
    {
        if (!poczta.IsConfigured)
        {
            return "cykliczne.uwaga.poczta";
        }

        if ((await kontrahenci.MigawkaAsync(h.KontrahentId, ct).ConfigureAwait(false))?.Email is not { Length: > 0 } adres)
        {
            return "cykliczne.uwaga.brak_adresu";
        }

        var wyglad = await pdf.WygladAsync(ct).ConfigureAwait(false);
        var jezyk = pdf.Jezyk(h.Tresc.Jezyk, wyglad);
        var t = translator.ForLanguage(jezyk);
        var dto = await FakturaOdczyt.DtoAsync(f, polaWlasne, reguly, ct).ConfigureAwait(false);
        var w = WysylkaFaktury.Zlec(
            new WysylkaFakturyId(ids.NewId()), h.TenantId, f, adres, WydrukiSupport.Tekst(wyglad.EmailTemat, "wydruk.email.temat", dto, t),
            WydrukiSupport.Tekst(wyglad.EmailTresc, "wydruk.email.tresc", dto, t), jezyk, time.GetUtcNow());
        if (w.IsFailure)
        {
            return "cykliczne.uwaga.wysylka";
        }

        wysylki.Add(w.Value);
        return null;
    }
}

/// <summary>Powiadomienia dla osób, które prowadzą harmonogramy w tej firmie.</summary>
internal sealed class PowiadomieniaCykliczne(ICzlonkostwoRepository czlonkowie, IRolaRepository role, INotificationService powiadomienia, ITranslator translator, IBusinessCalendar kalendarz)
{
    public const string Typ = "faktury.cykliczne";

    public Task FakturaAsync(HarmonogramFaktur h, TerminFaktury t, Faktura f, WynikTerminu wynik, string? uwaga, CancellationToken ct)
    {
        var tresc = translator.T(
            "cykliczne.powiadomienie.tresc",
            new Dictionary<string, object?>
            {
                ["nazwa"] = h.Nazwa, ["nabywca"] = f.Nabywca?.Nazwa, ["kwota"] = translator.FormatMoney(f.BruttoRazem, f.Waluta), ["termin"] = translator.FormatDate(t.DataWystawienia),
            });
        return WyslijAsync(
            translator.T($"cykliczne.powiadomienie.{wynik}"), uwaga is null ? tresc : $"{tresc} {translator.T(uwaga)}", $"cykliczne:{h.Id.Value:N}:{Dzien(t.Termin)}",
            wynik == WynikTerminu.ZaleglySzkic || uwaga is not null ? PoziomPowiadomienia.Ostrzezenie : PoziomPowiadomienia.Info, $"/faktury/{f.Id.Value}", ct);
    }

    public Task NiepowodzenieAsync(HarmonogramFaktur h, bool wstrzymany, CancellationToken ct) => WyslijAsync(
        translator.T(wstrzymany ? "cykliczne.powiadomienie.wstrzymany" : "cykliczne.powiadomienie.blad"),
        translator.T(
            "cykliczne.powiadomienie.powod",
            new Dictionary<string, object?> { ["nazwa"] = h.Nazwa, ["powod"] = h.Powod!.Opis ?? translator.T(h.Powod.Kod) }),
        $"cykliczne:{h.Id.Value:N}:{(wstrzymany ? "wstrzymany" : "blad")}:{Dzien(kalendarz.Today())}", PoziomPowiadomienia.Ostrzezenie, $"/faktury-cykliczne/{h.Id.Value}", ct);

    private async Task WyslijAsync(string tytul, string tresc, string klucz, PoziomPowiadomienia poziom, string link, CancellationToken ct)
    {
        var uprawnione = (await role.ListAsync(ct).ConfigureAwait(false)).Where(r => r.Uprawnienia.Contains(CykliczneSupport.Edycja)).Select(r => r.Id.Value).ToHashSet();
        foreach (var c in (await czlonkowie.ListAsync(ct).ConfigureAwait(false)).Where(c => c.JestAktywne && c.Role.Any(uprawnione.Contains)))
        {
            await powiadomienia.NotifyAsync(
                new NotificationRequest(c.UserId.Value, Typ, tytul, tresc.Length > ReguliPowiadomien.MaksTresc ? tresc[..ReguliPowiadomien.MaksTresc] : tresc, klucz, poziom, link), ct)
                .ConfigureAwait(false);
        }
    }

    private static string Dzien(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>Uruchamia harmonogramy każdej firmy; każdy w osobnym zakresie, więc błąd jednego nie zatrzymuje innych ani innych firm.</summary>
public sealed partial class CykliczneJobRunner(IServiceScopeFactory scopes, ILogger<CykliczneJobRunner> logger)
{
    private static readonly Error Wewnetrzny = Error.Failure("cykliczne.blad_wewnetrzny", "Nieoczekiwany błąd programu — faktura powstanie w następnym przebiegu.");

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            firmy = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var firma in firmy)
        {
            IReadOnlyList<Guid> harmonogramy = [];
            await BezpiecznieAsync(
                firma, null,
                async s =>
                {
                    var uow = s.GetRequiredService<IUnitOfWork>();
                    await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
                    harmonogramy = await s.GetRequiredService<IHarmonogramFakturRepository>().DoWystawieniaAsync(s.GetRequiredService<IBusinessCalendar>().Today(), cancellationToken).ConfigureAwait(false);
                    await uow.RollbackAsync(cancellationToken).ConfigureAwait(false);
                }).ConfigureAwait(false);
            foreach (var id in harmonogramy)
            {
                if (!await BezpiecznieAsync(firma, id, s => s.GetRequiredService<PrzebiegHarmonogramu>().RunAsync(id, cancellationToken)).ConfigureAwait(false))
                {
                    await BezpiecznieAsync(firma, id, s => s.GetRequiredService<PrzebiegHarmonogramu>().NiepowodzenieAsync(id, Wewnetrzny, false, cancellationToken)).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task<bool> BezpiecznieAsync(Guid firma, Guid? harmonogram, Func<IServiceProvider, Task> praca)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
        try
        {
            await praca(scope.ServiceProvider).ConfigureAwait(false);
            return true;
        }
#pragma warning disable CA1031 // izolacja firm i harmonogramów: każdy błąd kończy tylko ten jeden przebieg
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            LogBlad(ex, harmonogram, firma);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Harmonogram faktur {HarmonogramId} firmy {TenantId} zakończył przebieg błędem")]
    private partial void LogBlad(Exception ex, Guid? harmonogramId, Guid tenantId);
}

internal sealed class FakturyCykliczneJob(IServiceScopeFactory scopes, IBusinessCalendar kalendarz, TimeProvider time, IOptions<CykliczneOptions> options) : IRecurringJob
{
    public string Name => "faktury-cykliczne";

    public string CronExpression => options.Value.Cron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if (kalendarz.ToBusinessDate(time.GetUtcNow().AddHours(-options.Value.OdGodziny)) < kalendarz.Today())
        {
            return;
        }

        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CykliczneJobRunner>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}
