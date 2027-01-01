using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public sealed record StawkaRozliczeniaVatDto(string Stawka, decimal Podstawa, decimal Podatek);

public sealed record WersjaRozliczeniaVatDto(
    int Wersja, DateTimeOffset ZatwierdzonoO, decimal VatNalezny, decimal VatNaliczony, decimal DoWplaty, decimal DoZwrotu, decimal DoPrzeniesienia, string? Uzasadnienie);

/// <summary>
/// Rozliczenie VAT okresu liczone na bieżąco z ewidencji; <see cref="Status"/>: <c>Robocze</c>, <c>Zatwierdzone</c> albo <c>WymagaKorekty</c>
/// (po zatwierdzeniu doszły zapisy lub zmieniła się kwota z poprzedniego okresu).
/// </summary>
public sealed record RozliczenieVatDto(
    string Okres, string Nazwa, DateOnly OkresOd, DateOnly OkresDo, DateOnly Termin, string Status, int Wersja, IReadOnlyList<StawkaRozliczeniaVatDto> Stawki, ZakupyRozliczeniaVat Zakupy,
    decimal VatNalezny, decimal VatNaliczony, decimal ZPrzeniesienia, decimal DoWplaty, decimal Nadwyzka, decimal DoZwrotu, decimal DoPrzeniesienia, string? TerminZwrotu,
    string? Uzasadnienie, int LiczbaZapisow, int LiczbaOczekujacych, bool ZPrzeniesieniaZPoprzedniego, IReadOnlyList<string> Ostrzezenia, IReadOnlyList<WersjaRozliczeniaVatDto> Wersje)
{
    /// <summary>Suma wpłat zapisanych dla tego okresu.</summary>
    public decimal Zaplacono { get; init; }

    public decimal PozostaloDoZaplaty => Math.Max(DoWplaty - Zaplacono, 0m);
}

public static class StatusyRozliczeniaVat
{
    public const string Robocze = "Robocze";
    public const string Zatwierdzone = "Zatwierdzone";
    public const string WymagaKorekty = "WymagaKorekty";

    public static readonly IReadOnlyList<string> Wszystkie = [Robocze, Zatwierdzone, WymagaKorekty];
}

/// <summary>
/// Decyzje podatnika: kwota z poprzedniej deklaracji (tylko pierwszy okres w systemie), zwrot i jego termin, uzasadnienie korekty.
/// <paramref name="LiczbaZapisow"/> — liczba zapisów widziana przez użytkownika; inna przy zatwierdzaniu oznacza, że ewidencja zmieniła się w międzyczasie.
/// </summary>
public sealed record RozliczenieVatDane(decimal? ZPrzeniesienia, decimal? DoZwrotu, string? TerminZwrotu, string? Uzasadnienie, int? LiczbaZapisow = null);

/// <summary>Wyliczenie rozliczenia okresu z zapisów i wcześniejszych rozliczeń.</summary>
public sealed class RozliczanieVat(IVatRepository vat, VatKontekst kontekst, IRuleSetResolver reguly, DniWolneKatalog dniWolne, UjecieDowodow dowody, IWplatyVatRepository wplaty)
{
    public static readonly Error BrakOkresu = Error.BusinessRule("vat.brak_okresu", "Ustaw w danych firmy okres rozliczania VAT (miesięczny albo kwartalny).");

    public static readonly Error NieCzynny = Error.BusinessRule("vat.nie_czynny", "Firma nie jest w tym okresie czynnym podatnikiem VAT — nie składa rozliczenia.");

    internal sealed record Wyliczenie(
        OkresPodatkowy Okres, IReadOnlyList<ZapisVat> Zapisy, RozliczenieVat? Ostatnia, bool MaPoprzednie, bool Luka, KwotyRozliczeniaVat Kwoty, RozliczenieVatDto Dto);

    private IReadOnlyList<WplataVat>? _wplaty;

    internal async Task<Result<OkresPodatkowy>> OkresAsync(DateOnly miesiac, CancellationToken ct)
    {
        if (await kontekst.OkresAsync(miesiac, ct).ConfigureAwait(false) is not { } okres)
        {
            return BrakOkresu;
        }

        return await kontekst.CzynnyAsync(okres.Koniec, ct).ConfigureAwait(false) == true || await kontekst.CzynnyAsync(okres.Poczatek, ct).ConfigureAwait(false) == true
            ? okres
            : NieCzynny;
    }

    internal async Task<Result<Wyliczenie>> WyliczAsync(OkresPodatkowy okres, RozliczenieVatDane? dane, IReadOnlyList<ZapisVat>? zapisy, CancellationToken ct)
    {
        var zasady = (await reguly.ForAsync(okres.Koniec, ct).ConfigureAwait(false)).Get(VatRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        zapisy ??= await vat.UjeteAsync(okres.Poczatek, okres.Koniec, ct).ConfigureAwait(false);
        var wOkresie = zapisy.Where(z => z.Miesiac is { } m && okres.Zawiera(m)).ToList();
        var wszystkie = await kontekst.RozliczeniaAsync(ct).ConfigureAwait(false);
        var wersje = wszystkie.Where(r => r.OkresOd == okres.Poczatek).OrderBy(r => r.Wersja).ToList();
        var ostatnia = wersje.LastOrDefault();
        var poprzednie = wszystkie.Where(r => r.Okres.Koniec == okres.Poczatek.AddDays(-1)).MaxBy(r => r.Wersja);
        var luka = poprzednie is null && wszystkie.Any(r => r.OkresOd < okres.Poczatek);
        if (poprzednie is not null && dane?.ZPrzeniesienia is { } reczna && reczna != poprzednie.DoPrzeniesienia)
        {
            return Error.Validation(
                "vat.rozliczenie_niepoprawne", "Dane rozliczenia VAT są niepoprawne.",
                new Dictionary<string, string[]> { ["zPrzeniesienia"] = ["Kwota wynika z poprzedniego rozliczenia i nie można jej zmienić."] });
        }

        var zPrzeniesienia = poprzednie?.DoPrzeniesienia ?? dane?.ZPrzeniesienia ?? ostatnia?.Kwoty.ZPrzeniesienia ?? 0m;
        Result<KwotyRozliczeniaVat> kwoty;
        if (dane is not null)
        {
            kwoty = KwotyRozliczeniaVat.Oblicz(wOkresie, zPrzeniesienia, new DyspozycjaNadwyzkiVat(dane.DoZwrotu ?? 0m, dane.TerminZwrotu), zasady.Value);
        }
        else
        {
            // Bez decyzji użytkownika obowiązuje dyspozycja z ostatniej wersji, ograniczona do aktualnej nadwyżki.
            kwoty = KwotyRozliczeniaVat.Oblicz(wOkresie, zPrzeniesienia, new DyspozycjaNadwyzkiVat(0m, null), zasady.Value);
            if (kwoty.IsSuccess && ostatnia is { Kwoty: { DoZwrotu: > 0m } poprzednia } && Math.Min(poprzednia.DoZwrotu, kwoty.Value.Nadwyzka) is > 0m and var zwrot)
            {
                kwoty = KwotyRozliczeniaVat.Oblicz(wOkresie, zPrzeniesienia, new DyspozycjaNadwyzkiVat(zwrot, poprzednia.TerminZwrotu), zasady.Value);
            }
        }

        if (kwoty.IsFailure)
        {
            return kwoty.Error;
        }

        var czekajace = (await vat.OczekujaceAsync(ct).ConfigureAwait(false)).Where(d => d.DataVat <= okres.Koniec).ToList();
        var oczekujace = czekajace.Count;
        var status = ostatnia is null ? StatusyRozliczeniaVat.Robocze
            : wOkresie.Any(z => z.RozliczenieId is null) || !ostatnia.Kwoty.TakieSame(kwoty.Value) ? StatusyRozliczeniaVat.WymagaKorekty
            : StatusyRozliczeniaVat.Zatwierdzone;
        var ostrzezenia = new List<string>();
        if (oczekujace > 0)
        {
            ostrzezenia.Add("vat.ostrzezenie.oczekujace");
        }

        if (await dowody.StawkaKrajowaAsync(czekajace, okres, ct).ConfigureAwait(false))
        {
            ostrzezenia.Add("vat.ostrzezenie.stawka_krajowa");
        }

        if (luka)
        {
            ostrzezenia.Add("vat.ostrzezenie.luka");
        }

        foreach (var dzien in wOkresie.Where(z => z.Rejestr == RejestrVat.Sprzedaz).Select(z => z.DataVat).Distinct())
        {
            if (await kontekst.CzynnyAsync(dzien, ct).ConfigureAwait(false) != true)
            {
                ostrzezenia.Add("vat.ostrzezenie.status_vat");
                break;
            }
        }

        var k = kwoty.Value;
        _wplaty ??= await wplaty.WszystkieAsync(ct).ConfigureAwait(false);
        var zaplacono = _wplaty.Where(w => w.Okres == okres.ToString()).Sum(w => w.Kwota);
        if (ostatnia is not null && zaplacono > k.DoWplaty)
        {
            ostrzezenia.Add("vat.ostrzezenie.nadplata");
        }

        // Wpłata „za listopad” przy rozliczeniu kwartalnym (i odwrotnie) nie pasuje do żadnego okresu, więc po cichu by nie liczyła się nigdzie.
        if (_wplaty.Any(w => LiczeniePit.Parsuj(w.Okres) is { } o && o.Rodzaj != okres.Rodzaj && o.Poczatek <= okres.Koniec && o.Koniec >= okres.Poczatek))
        {
            ostrzezenia.Add("vat.ostrzezenie.wplata_inny_okres");
        }

        var termin = DzienRoboczy.Przesun(zasady.Value.Termin(okres), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);
        var dto = new RozliczenieVatDto(
            okres.Poczatek.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), okres.ToString(), okres.Poczatek, okres.Koniec, termin, status, ostatnia?.Wersja ?? 0,
            [.. k.Stawki.Select(s => new StawkaRozliczeniaVatDto(s.Stawka, s.Podstawa, s.Podatek))], k.Zakupy!, k.VatNalezny, k.VatNaliczony, k.ZPrzeniesienia, k.DoWplaty, k.Nadwyzka,
            k.DoZwrotu, k.DoPrzeniesienia, k.TerminZwrotu, dane?.Uzasadnienie, wOkresie.Count, oczekujace, poprzednie is not null, ostrzezenia,
            [
                .. wersje.Select(r => new WersjaRozliczeniaVatDto(
                    r.Wersja, r.ZatwierdzonoO, r.Kwoty.VatNalezny, r.Kwoty.VatNaliczony, r.Kwoty.DoWplaty, r.Kwoty.DoZwrotu, r.Kwoty.DoPrzeniesienia, r.Uzasadnienie)),
            ])
        {
            Zaplacono = zaplacono,
        };
        return new Wyliczenie(okres, wOkresie, ostatnia, poprzednie is not null, luka, k, dto);
    }
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record RozliczeniaVatRoku(int? Rok) : IQuery<CursorPage<RozliczenieVatDto>>, ITenantScoped;

public sealed class RozliczeniaVatRokuValidator : AbstractValidator<RozliczeniaVatRoku>
{
    public RozliczeniaVatRokuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class RozliczeniaVatRokuHandler(IVatRepository vat, RozliczanieVat rozliczanie, IBusinessCalendar kalendarz)
    : IRequestHandler<RozliczeniaVatRoku, Result<CursorPage<RozliczenieVatDto>>>
{
    public async Task<Result<CursorPage<RozliczenieVatDto>>> Handle(RozliczeniaVatRoku request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var zapisy = await vat.UjeteAsync(new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31), cancellationToken).ConfigureAwait(false);
        var wynik = new List<RozliczenieVatDto>();
        for (var miesiac = new DateOnly(rok, 1, 1); miesiac.Year == rok && miesiac <= dzis;)
        {
            // Miesiące bez obowiązku rozliczania (brak statusu, zwolnienie, sprzed ewidencji) po prostu nie występują na liście.
            var okres = await rozliczanie.OkresAsync(miesiac, cancellationToken).ConfigureAwait(false);
            if (okres.IsFailure)
            {
                miesiac = miesiac.AddMonths(1);
                continue;
            }

            var r = await rozliczanie.WyliczAsync(okres.Value, null, zapisy, cancellationToken).ConfigureAwait(false);
            if (r.IsFailure)
            {
                return r.Error;
            }

            wynik.Add(r.Value.Dto);
            miesiac = okres.Value.Koniec.AddDays(1);
        }

        wynik.Reverse();
        return new CursorPage<RozliczenieVatDto>(wynik, null);
    }
}

/// <summary>Rozliczenie okresu obejmującego miesiąc <paramref name="Okres"/> (<c>RRRR-MM</c>); z <paramref name="Dane"/> — podgląd z decyzjami użytkownika, bez zapisu.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record PobierzRozliczenieVat(string Okres, RozliczenieVatDane? Dane = null) : IQuery<RozliczenieVatDto>, ITenantScoped;

public sealed class PobierzRozliczenieVatValidator : AbstractValidator<PobierzRozliczenieVat>
{
    public PobierzRozliczenieVatValidator() => RuleFor(x => x.Okres).Matches(VatSupport.WzorzecMiesiaca).WithMessage("Okres w postaci RRRR-MM.");
}

internal sealed class PobierzRozliczenieVatHandler(RozliczanieVat rozliczanie) : IRequestHandler<PobierzRozliczenieVat, Result<RozliczenieVatDto>>
{
    public async Task<Result<RozliczenieVatDto>> Handle(PobierzRozliczenieVat request, CancellationToken cancellationToken)
    {
        if (OkresyVat.ParsujMiesiac(request.Okres) is not { } miesiac)
        {
            return Error.Validation("vat.okres", "Okres w postaci RRRR-MM.");
        }

        var okres = await rozliczanie.OkresAsync(miesiac, cancellationToken).ConfigureAwait(false);
        if (okres.IsFailure)
        {
            return okres.Error;
        }

        var r = await rozliczanie.WyliczAsync(okres.Value, request.Dane, null, cancellationToken).ConfigureAwait(false);
        return r.IsFailure ? r.Error : r.Value.Dto;
    }
}

/// <summary>Zatwierdza rozliczenie albo jego korektę (kolejną wersję) i zamraża objęte nią zapisy ewidencji.</summary>
[RequiresPermission("vat.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzRozliczenieVat(string Okres, RozliczenieVatDane Dane) : ICommand<RozliczenieVatDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => VatSupport.TypRozliczenia;

    string IAuditSubject.ResourceId => Okres;
}

public sealed class ZatwierdzRozliczenieVatValidator : AbstractValidator<ZatwierdzRozliczenieVat>
{
    public ZatwierdzRozliczenieVatValidator()
    {
        RuleFor(x => x.Okres).Matches(VatSupport.WzorzecMiesiaca).WithMessage("Okres w postaci RRRR-MM.");
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(ZapisVat.MaksymalnaDlugoscUzasadnienia).When(x => x.Dane is not null).OverridePropertyName("uzasadnienie");
    }
}

internal sealed class ZatwierdzRozliczenieVatHandler(
    IVatRepository vat, RozliczanieVat rozliczanie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZatwierdzRozliczenieVat, Result<RozliczenieVatDto>>
{
    public async Task<Result<RozliczenieVatDto>> Handle(ZatwierdzRozliczenieVat request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (OkresyVat.ParsujMiesiac(request.Okres) is not { } miesiac)
        {
            return Error.Validation("vat.okres", "Okres w postaci RRRR-MM.");
        }

        var okres = await rozliczanie.OkresAsync(miesiac, cancellationToken).ConfigureAwait(false);
        if (okres.IsFailure)
        {
            return okres.Error;
        }

        if (okres.Value.Koniec >= kalendarz.Today())
        {
            return Error.BusinessRule("vat.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        // Zapisy śledzone, bo zatwierdzenie je zamraża.
        var zapisy = await vat.UjeteDoZmianyAsync(okres.Value.Poczatek, okres.Value.Koniec, cancellationToken).ConfigureAwait(false);
        var wyliczenie = await rozliczanie.WyliczAsync(okres.Value, request.Dane, zapisy, cancellationToken).ConfigureAwait(false);
        if (wyliczenie.IsFailure)
        {
            return wyliczenie.Error;
        }

        var w = wyliczenie.Value;
        if (w.Luka)
        {
            return Error.BusinessRule("vat.poprzedni_niezatwierdzony", "Najpierw zatwierdź rozliczenie poprzedniego okresu — wynika z niego kwota do przeniesienia.");
        }

        if (request.Dane.LiczbaZapisow is { } widziane && widziane != w.Zapisy.Count)
        {
            return Error.Conflict("vat.ewidencja_zmieniona", "Ewidencja zmieniła się w międzyczasie — sprawdź rozliczenie jeszcze raz.");
        }

        var nowe = w.Zapisy.Where(z => z.RozliczenieId is null).ToList();
        var teraz = time.GetUtcNow();
        var r = RozliczenieVat.Zatwierdz(
            new RozliczenieVatId(ids.NewId()), tenantId, okres.Value, w.Ostatnia, w.Kwoty, nowe.Count > 0, request.Dane.Uzasadnienie, teraz);
        if (r.IsFailure)
        {
            return r.Error;
        }

        vat.Add(r.Value);
        foreach (var z in nowe)
        {
            var wynik = z.Rozlicz(r.Value.Id.Value);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }
        }

        var k = w.Kwoty;
        return w.Dto with
        {
            Status = StatusyRozliczeniaVat.Zatwierdzone, Wersja = r.Value.Wersja, Uzasadnienie = null,
            Wersje = [.. w.Dto.Wersje, new WersjaRozliczeniaVatDto(r.Value.Wersja, teraz, k.VatNalezny, k.VatNaliczony, k.DoWplaty, k.DoZwrotu, k.DoPrzeniesienia, r.Value.Uzasadnienie)],
        };
    }
}

/// <summary>Strażnik ustawień firmy: status, okres i metoda kasowa VAT nie zmieniają się wstecz w okresach już rozliczonych.</summary>
internal sealed class VatRozliczonyOkresGuard(VatKontekst kontekst) : IUstawienieFirmyGuard
{
    public async Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken)
    {
        if (rodzaj is not (RodzajUstawienia.StatusVat or RodzajUstawienia.OkresVat or RodzajUstawienia.KasowyVat))
        {
            return Result.Success();
        }

        return (await kontekst.RozliczeniaAsync(cancellationToken).ConfigureAwait(false)).Any(r => r.Okres.Koniec >= obowiazujeOd)
            ? Error.BusinessRule("vat.ustawienie_okres_rozliczony", "Zmiana dotyczy okresu z zatwierdzonym rozliczeniem VAT — podaj datę po tym okresie.")
            : Result.Success();
    }
}

// ---------- Limit zwolnienia podmiotowego ----------

/// <summary><see cref="Poziom"/>: <c>ok</c>, <c>ostrzezenie</c>, <c>alarm</c>, <c>przekroczony</c>.</summary>
public sealed record LimitZwolnieniaVatDto(
    int Rok, decimal Limit, bool Proporcjonalny, decimal Sprzedaz, decimal ZwolnionaPrzedmiotowo, decimal WykorzystanieProc, string Poziom, DateOnly? DataPrzekroczenia,
    string? NumerPrzekroczenia, decimal SprzedazPoprzedniegoRoku, bool? CzynnyPodatnik);

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record StanLimituZwolnienia(int? Rok) : IQuery<LimitZwolnieniaVatDto>, ITenantScoped;

public sealed class StanLimituZwolnieniaValidator : AbstractValidator<StanLimituZwolnienia>
{
    public StanLimituZwolnieniaValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class StanLimituZwolnieniaHandler(
    IVatRepository vat, VatKontekst kontekst, IRuleSetResolver reguly, IBusinessCalendar kalendarz, IOptions<VatOptions> opcje)
    : IRequestHandler<StanLimituZwolnienia, Result<LimitZwolnieniaVatDto>>
{
    private const string PrefiksZwolnieniaPodmiotowego = "art113";

    public async Task<Result<LimitZwolnieniaVatDto>> Handle(StanLimituZwolnienia request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var koniec = new DateOnly(rok, 12, 31);
        var zestaw = await reguly.ForAsync(koniec, cancellationToken).ConfigureAwait(false);
        var limit = zestaw.Get(FakturaRuleKeys.LimitZwolnieniaPodmiotowego);
        var zasady = zestaw.Get(FakturaRuleKeys.Zasady);
        if (limit.IsFailure || zasady.IsFailure)
        {
            return limit.IsFailure ? limit.Error : zasady.Error;
        }

        var start = (await kontekst.FirmaAsync(cancellationToken).ConfigureAwait(false))?.DataRozpoczeciaDzialalnosci;
        var zasadyFaktury = zasady.Value with { TransakcjeZagraniczne = FakturySupport.Transakcje(zestaw) };
        var limitRoku = LimitZwolnieniaVat.LimitRoku(limit.Value, rok, start);
        var stan = LimitZwolnieniaVat.Oblicz(limitRoku, await SprzedazAsync(rok, zasadyFaktury, cancellationToken).ConfigureAwait(false));
        var poprzedni = LimitZwolnieniaVat.Oblicz(limit.Value, await SprzedazAsync(rok - 1, zasadyFaktury, cancellationToken).ConfigureAwait(false));
        var poziom = stan.Przekroczenie is not null || poprzedni.Sprzedaz > limit.Value ? "przekroczony"
            : stan.Wykorzystanie >= opcje.Value.ProgAlarmuLimitu ? "alarm"
            : stan.Wykorzystanie >= opcje.Value.ProgOstrzezeniaLimitu ? "ostrzezenie"
            : "ok";
        return new LimitZwolnieniaVatDto(
            rok, limitRoku, limitRoku != limit.Value, stan.Sprzedaz, stan.ZwolnionaPrzedmiotowo, stan.Wykorzystanie, poziom, stan.Przekroczenie?.Data, stan.Przekroczenie?.Numer,
            poprzedni.Sprzedaz, await kontekst.CzynnyAsync(dzis < koniec ? dzis : koniec, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IEnumerable<SprzedazDoLimitu>> SprzedazAsync(int rok, Domain.Dokumenty.ZasadyFakturyVat zasady, CancellationToken ct) =>
        (await vat.SprzedazAsync(new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31), ct).ConfigureAwait(false)).Select(f =>
        {
            // Limit obejmuje sprzedaż w rozumieniu art. 2 pkt 22 — bez dostaw i usług poza terytorium kraju.
            var sumy = (f.PodsumowaniePln ?? []).Where(s => zasady.Transakcja(s.StawkaVat)?.WliczanaDoLimituZwolnienia != false).ToList();
            var przedmiotowo = f.PodstawaZwolnieniaKod?.StartsWith(PrefiksZwolnieniaPodmiotowego, StringComparison.Ordinal) != true;
            return new SprzedazDoLimitu(
                f.DataSprzedazy ?? f.DataWystawienia, f.Numer ?? string.Empty, sumy.Sum(s => s.Netto),
                przedmiotowo ? sumy.Where(s => zasady.CzyZwolniona(s.StawkaVat)).Sum(s => s.Netto) : 0m);
        });
}
