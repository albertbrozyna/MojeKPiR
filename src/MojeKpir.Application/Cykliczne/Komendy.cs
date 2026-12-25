using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Cykliczne;

// ---------- Zapytania ----------

[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record SzukajHarmonogramow(string? Fraza, string? Status, Guid? KontrahentId, string? Sort, int? Limit, string? Kursor) : IQuery<CursorPage<HarmonogramDto>>, ITenantScoped;

public sealed class SzukajHarmonogramowValidator : AbstractValidator<SzukajHarmonogramow>
{
    public SzukajHarmonogramowValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Status).Must(s => Enum.GetNames<StatusHarmonogramu>().Contains(s)).When(x => !string.IsNullOrEmpty(x.Status)).WithMessage("Nieznany status harmonogramu.");
    }
}

internal sealed class SzukajHarmonogramowHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, ICursorCodec cursors)
    : IRequestHandler<SzukajHarmonogramow, Result<CursorPage<HarmonogramDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["nazwa", "nastepnaData", "utworzonoO"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<HarmonogramDto>>> Handle(SzukajHarmonogramow request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("nastepnaData", false), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var (pole, przesuniecie, s) = strona.Value;
        var status = string.IsNullOrEmpty(request.Status) ? (StatusHarmonogramu?)null : Enum.Parse<StatusHarmonogramu>(request.Status);
        var wiersze = await repo.SzukajAsync(new KryteriaHarmonogramow(request.Fraza?.Trim(), status, request.KontrahentId, pole.Name, pole.Descending, przesuniecie, s.Limit), cancellationToken)
            .ConfigureAwait(false);
        var nazwy = await repo.NazwyKontrahentowAsync([.. wiersze.Select(h => h.KontrahentId).Distinct()], cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, h => serwis.Dto(h, nazwy.GetValueOrDefault(h.KontrahentId)));
    }
}

[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record PobierzHarmonogram(Guid Id) : IQuery<HarmonogramDto>, ITenantScoped;

internal sealed class PobierzHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis) : IRequestHandler<PobierzHarmonogram, Result<HarmonogramDto>>
{
    public async Task<Result<HarmonogramDto>> Handle(PobierzHarmonogram request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new HarmonogramFakturId(request.Id), cancellationToken).ConfigureAwait(false) is { } h
            ? await serwis.SzczegolyAsync(h, cancellationToken).ConfigureAwait(false) : CykliczneSupport.NieIstnieje;
}

/// <summary>Najbliższe terminy zapisanego harmonogramu z kwotami.</summary>
[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record TerminyHarmonogramu(Guid Id, int? Liczba) : IQuery<IReadOnlyList<TerminHarmonogramuDto>>, ITenantScoped;

public sealed class TerminyHarmonogramuValidator : AbstractValidator<TerminyHarmonogramu>
{
    public const int Domyslnie = 6;
    public const int Maksymalnie = 24;

    public TerminyHarmonogramuValidator() => RuleFor(x => x.Liczba).InclusiveBetween(1, Maksymalnie).When(x => x.Liczba is not null);
}

internal sealed class TerminyHarmonogramuHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis)
    : IRequestHandler<TerminyHarmonogramu, Result<IReadOnlyList<TerminHarmonogramuDto>>>
{
    public async Task<Result<IReadOnlyList<TerminHarmonogramuDto>>> Handle(TerminyHarmonogramu request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new HarmonogramFakturId(request.Id), cancellationToken).ConfigureAwait(false) is { } h
            ? Result<IReadOnlyList<TerminHarmonogramuDto>>.Success(
                await serwis.TerminyAsync(h, request.Liczba ?? TerminyHarmonogramuValidator.Domyslnie, cancellationToken).ConfigureAwait(false))
            : CykliczneSupport.NieIstnieje;
}

/// <summary>Podgląd niezapisanego formularza; <see cref="Id"/> — edytowany harmonogram, żeby liczyły się już wystawione faktury.</summary>
[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record PodgladHarmonogramu(HarmonogramDane Dane, Guid? Id, int? Liczba) : IQuery<IReadOnlyList<TerminHarmonogramuDto>>, ITenantScoped;

public sealed class PodgladHarmonogramuValidator : AbstractValidator<PodgladHarmonogramu>
{
    public PodgladHarmonogramuValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new HarmonogramDaneValidator()).OverridePropertyName(string.Empty);
        RuleFor(x => x.Liczba).InclusiveBetween(1, TerminyHarmonogramuValidator.Maksymalnie).When(x => x.Liczba is not null);
    }
}

internal sealed class PodgladHarmonogramuHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<PodgladHarmonogramu, Result<IReadOnlyList<TerminHarmonogramuDto>>>
{
    public async Task<Result<IReadOnlyList<TerminHarmonogramuDto>>> Handle(PodgladHarmonogramu request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var dane = await serwis.DaneAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        HarmonogramFaktur h;
        if (request.Id is { } id)
        {
            if (await repo.GetAsync(new HarmonogramFakturId(id), cancellationToken).ConfigureAwait(false) is not { } zapisany)
            {
                return CykliczneSupport.NieIstnieje;
            }

            // Zapytanie nie zapisuje zmian, więc wczytany obiekt służy tylko do obliczeń.
            var zmiana = zapisany.Zmien(dane.Value, serwis.Dzis, serwis.Wolny, time.GetUtcNow());
            if (zmiana.IsFailure)
            {
                return zmiana.Error;
            }

            h = zapisany;
        }
        else
        {
            var nowy = HarmonogramFaktur.Utworz(new HarmonogramFakturId(ids.NewId()), tenantId, dane.Value, serwis.Dzis, serwis.Wolny, null, time.GetUtcNow());
            if (nowy.IsFailure)
            {
                return nowy.Error;
            }

            h = nowy.Value;
        }

        return Result<IReadOnlyList<TerminHarmonogramuDto>>.Success(
            await serwis.TerminyAsync(h, request.Liczba ?? TerminyHarmonogramuValidator.Domyslnie, cancellationToken).ConfigureAwait(false));
    }
}

[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record HistoriaHarmonogramu(Guid Id, int? Limit, string? Kursor) : IQuery<CursorPage<WystawienieDto>>, ITenantScoped;

internal sealed class HistoriaHarmonogramuHandler(IHarmonogramFakturRepository repo, ICursorCodec cursors, ITranslator translator)
    : IRequestHandler<HistoriaHarmonogramu, Result<CursorPage<WystawienieDto>>>
{
    public async Task<Result<CursorPage<WystawienieDto>>> Handle(HistoriaHarmonogramu request, CancellationToken cancellationToken)
    {
        var id = new HarmonogramFakturId(request.Id);
        if (await repo.GetAsync(id, cancellationToken).ConfigureAwait(false) is null)
        {
            return CykliczneSupport.NieIstnieje;
        }

        var strona = RozrachunkiSupport.Strona(cursors, null, new HashSet<string>(["termin"]), new SortField("termin", true), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var wiersze = await repo.HistoriaAsync(id, strona.Value.Przesuniecie, strona.Value.Strona.Limit, cancellationToken).ConfigureAwait(false);
        var faktury = await repo.FakturyAsync([.. wiersze.Select(w => w.FakturaId).OfType<Guid>()], cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, w =>
        {
            var f = w.FakturaId is { } fid ? faktury.GetValueOrDefault(fid) : null;
            return new WystawienieDto(
                w.Id.Value, w.Termin, w.DataWystawienia, w.OkresOd, w.OkresDo, w.Wynik.ToString(), f is null ? null : w.FakturaId, f?.Numer, f?.Status, w.Brutto, w.Waluta,
                w.Uwaga is { } u ? translator.T(u) : null, w.UzytkownikId is null, w.UtworzonoO);
        });
    }
}

/// <summary>Zmienne do nazw pozycji i uwag z przykładem w wybranym języku faktury.</summary>
[RequiresPermission(CykliczneSupport.Odczyt)]
[AllowApiKey]
public sealed record ZmienneFakturyCyklicznej(string? Jezyk) : IQuery<IReadOnlyList<ZmiennaDto>>, ITenantScoped;

internal sealed class ZmienneFakturyCyklicznejHandler(IEnumerable<IZmiennaFaktury> zmienne, IBusinessCalendar kalendarz, ITranslator translator, TranslationCatalog jezyki)
    : IRequestHandler<ZmienneFakturyCyklicznej, Result<IReadOnlyList<ZmiennaDto>>>
{
    public Task<Result<IReadOnlyList<ZmiennaDto>>> Handle(ZmienneFakturyCyklicznej request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var od = new DateOnly(dzis.Year, dzis.Month, 1);
        var t = request.Jezyk is { } j && jezyki.Languages.Any(l => l.Code == j) ? translator.ForLanguage(j) : translator;
        var kontekst = new KontekstZmiennych(new TerminFaktury(dzis, dzis, od, od.AddMonths(1).AddDays(-1)), dzis, 1, t);
        return Task.FromResult(Result<IReadOnlyList<ZmiennaDto>>.Success([.. zmienne.Select(z => new ZmiennaDto(z.Kod, translator.T($"cykliczne.zmienna.{z.Kod}"), z.Wartosc(kontekst)))]));
    }
}

/// <summary>Wartości początkowe harmonogramu z istniejącej faktury — bez zapisu.</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
[AllowApiKey]
public sealed record HarmonogramZFaktury(Guid FakturaId) : IQuery<HarmonogramDane>, ITenantScoped;

internal sealed class HarmonogramZFakturyHandler(IFakturaRepository faktury, HarmonogramySerwis serwis) : IRequestHandler<HarmonogramZFaktury, Result<HarmonogramDane>>
{
    public async Task<Result<HarmonogramDane>> Handle(HarmonogramZFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.FakturaId), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (f.Rodzaj != RodzajFaktury.Podstawowa || f.Korekta is not null)
        {
            return CykliczneSupport.FakturaNieDoPowtarzania;
        }

        // Pierwszy termin: ten sam dzień następnego miesiąca, ale nie wcześniej niż dziś. Ostatni dzień miesiąca zostaje ostatnim dniem.
        var ostatni = f.DataWystawienia.Day == DateTime.DaysInMonth(f.DataWystawienia.Year, f.DataWystawienia.Month);
        var poczatek = f.DataWystawienia.AddMonths(1);
        while (poczatek < serwis.Dzis)
        {
            poczatek = poczatek.AddMonths(1);
        }

        var dzien = ostatni ? 31 : f.DataWystawienia.Day;
        poczatek = new DateOnly(poczatek.Year, poczatek.Month, Math.Min(dzien, DateTime.DaysInMonth(poczatek.Year, poczatek.Month)));
        var nazwa = f.Nabywca?.Nazwa ?? f.Pozycje.Select(p => p.Nazwa).FirstOrDefault();
        return new HarmonogramDane(
            nazwa?.Length > HarmonogramFaktur.MaksymalnaDlugoscNazwy ? nazwa[..HarmonogramFaktur.MaksymalnaDlugoscNazwy] : nazwa, f.KontrahentId, nameof(CzestotliwoscFaktur.Miesiac), 1, poczatek,
            null, null, dzien, null, null, nameof(OkresFaktury.Biezacy), nameof(DataSprzedazyCyklu.DzienWystawienia), f.Waluta, null, f.MetodaLiczenia.ToString(),
            f.TerminPlatnosci is { } termin && termin >= f.DataWystawienia ? Math.Min(termin.DayNumber - f.DataWystawienia.DayNumber, TrescFakturyCyklicznej.MaksDniPlatnosci) : null,
            f.MechanizmPodzielonejPlatnosci, f.PodstawaZwolnieniaKod, f.PodstawaZwolnieniaKod is null ? null : f.PodstawaZwolnienia, f.Uwagi,
            [.. f.Pozycje.Select(p => new PozycjaHarmonogramuDane(
                p.Nazwa, p.Jednostka, p.Ilosc, p.CenaJednostkowa, p.StawkaVat, p.Pkwiu, p.StawkaRyczaltu, p.Cn, p.PozycjaKataloguId, nameof(ZrodloCeny.Stala), []))]);
    }
}

// ---------- Komendy ----------

/// <summary>Długości tekstów; pozostałe zasady sprawdza domena, a treść faktury — te same reguły co przy zwykłej fakturze.</summary>
public sealed class HarmonogramDaneValidator : AbstractValidator<HarmonogramDane>
{
    public HarmonogramDaneValidator()
    {
        RuleFor(x => x.Nazwa).MaximumLength(HarmonogramFaktur.MaksymalnaDlugoscNazwy).OverridePropertyName("nazwa");
        RuleFor(x => x.Waluta).MaximumLength(3).OverridePropertyName("waluta");
        RuleFor(x => x.Jezyk).MaximumLength(16).OverridePropertyName("jezyk");
        RuleFor(x => x.PodstawaZwolnieniaKod).MaximumLength(32).OverridePropertyName("podstawaZwolnieniaKod");
        RuleFor(x => x.PodstawaZwolnieniaPrzepis).MaximumLength(Faktura.MaksymalnaDlugoscPodstawy).OverridePropertyName("podstawaZwolnieniaPrzepis");
        RuleFor(x => x.Uwagi).MaximumLength(Faktura.MaksymalnaDlugoscUwag).OverridePropertyName("uwagi");
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= TrescFakturyCyklicznej.MaksPozycji).OverridePropertyName("pozycje");
        RuleForEach(x => x.Pozycje).NotNull().ChildRules(p =>
        {
            p.RuleFor(x => x.Nazwa).MaximumLength(Faktura.MaksymalnaDlugoscPozycji);
            p.RuleFor(x => x.Jednostka).MaximumLength(Faktura.MaksymalnaDlugoscJednostki);
            p.RuleFor(x => x.StawkaVat).MaximumLength(Faktura.MaksymalnaDlugoscStawki);
            p.RuleFor(x => x.Pkwiu).MaximumLength(16);
            p.RuleFor(x => x.StawkaRyczaltu).MaximumLength(16);
            p.RuleFor(x => x.Cn).MaximumLength(Faktura.MaksymalnaDlugoscCn);
        }).OverridePropertyName("pozycje");
    }
}

/// <summary>Tworzy harmonogram roboczy: nic nie wystawia, dopóki człowiek go nie uruchomi.</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
[AllowApiKey]
public sealed record UtworzHarmonogram(HarmonogramDane Dane) : ICommand<HarmonogramDto>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzHarmonogramValidator : AbstractValidator<UtworzHarmonogram>
{
    public UtworzHarmonogramValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new HarmonogramDaneValidator()).OverridePropertyName(string.Empty);
}

internal sealed class UtworzHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzHarmonogram, Result<HarmonogramDto>>
{
    public async Task<Result<HarmonogramDto>> Handle(UtworzHarmonogram request, CancellationToken cancellationToken)
    {
        var dane = await serwis.DaneAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var h = HarmonogramFaktur.Utworz(
            new HarmonogramFakturId(ids.NewId()), tenant.Current!.Value, dane.Value, serwis.Dzis, serwis.Wolny, user.UserId?.Value, time.GetUtcNow());
        if (h.IsFailure)
        {
            return h.Error;
        }

        if (await serwis.BladNajblizszegoAsync(h.Value, cancellationToken).ConfigureAwait(false) is { } blad)
        {
            return blad;
        }

        repo.Add(h.Value);
        return await serwis.SzczegolyAsync(h.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Podstawa komend na jednym harmonogramie: blokada wiersza i szczegóły w odpowiedzi.</summary>
internal abstract class HarmonogramHandler<TCommand>(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis) : IRequestHandler<TCommand, Result<HarmonogramDto>>
    where TCommand : ICommand<HarmonogramDto>
{
    protected HarmonogramySerwis Serwis { get; } = serwis;

    public async Task<Result<HarmonogramDto>> Handle(TCommand request, CancellationToken cancellationToken)
    {
        if (await repo.DoZmianyAsync(new HarmonogramFakturId(IdZ(request)), cancellationToken).ConfigureAwait(false) is not { } h)
        {
            return CykliczneSupport.NieIstnieje;
        }

        var wynik = await WykonajAsync(request, h, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : await Serwis.SzczegolyAsync(h, cancellationToken).ConfigureAwait(false);
    }

    protected abstract Guid IdZ(TCommand request);

    protected abstract Task<Result> WykonajAsync(TCommand request, HarmonogramFaktur h, CancellationToken ct);
}

[RequiresPermission(CykliczneSupport.Edycja)]
[AllowApiKey]
public sealed record ZmienHarmonogram(Guid Id, HarmonogramDane Dane) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienHarmonogramValidator : AbstractValidator<ZmienHarmonogram>
{
    public ZmienHarmonogramValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new HarmonogramDaneValidator()).OverridePropertyName(string.Empty);
}

internal sealed class ZmienHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, RozliczanieTerminow rozliczanie, ICurrentUser user, TimeProvider time)
    : HarmonogramHandler<ZmienHarmonogram>(repo, serwis)
{
    protected override Guid IdZ(ZmienHarmonogram request) => request.Id;

    protected override async Task<Result> WykonajAsync(ZmienHarmonogram request, HarmonogramFaktur h, CancellationToken ct)
    {
        if (user.IsApiKey && h.Status != StatusHarmonogramu.Roboczy)
        {
            return Result.Failure(CykliczneSupport.TylkoRoboczy);
        }

        var dane = await Serwis.DaneAsync(request.Dane, ct).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return Result.Failure(dane.Error);
        }

        var porzucone = h.Zmien(dane.Value, Serwis.Dzis, Serwis.Wolny, time.GetUtcNow());
        if (porzucone.IsFailure)
        {
            return Result.Failure(porzucone.Error);
        }

        rozliczanie.ZapiszPominiete(h, porzucone.Value, user.UserId?.Value);
        return await Serwis.BladNajblizszegoAsync(h, ct).ConfigureAwait(false) is { } blad ? Result.Failure(blad) : Result.Success();
    }
}

[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record UruchomHarmonogram(Guid Id) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UruchomHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, TimeProvider time) : HarmonogramHandler<UruchomHarmonogram>(repo, serwis)
{
    protected override Guid IdZ(UruchomHarmonogram request) => request.Id;

    protected override async Task<Result> WykonajAsync(UruchomHarmonogram request, HarmonogramFaktur h, CancellationToken ct)
    {
        var wynik = h.Uruchom(Serwis.Dzis, Serwis.Wolny, time.GetUtcNow());
        return wynik.IsSuccess && await Serwis.BladNajblizszegoAsync(h, ct).ConfigureAwait(false) is { } blad ? Result.Failure(blad) : wynik;
    }
}

[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record WstrzymajHarmonogram(Guid Id) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WstrzymajHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, TimeProvider time) : HarmonogramHandler<WstrzymajHarmonogram>(repo, serwis)
{
    protected override Guid IdZ(WstrzymajHarmonogram request) => request.Id;

    protected override Task<Result> WykonajAsync(WstrzymajHarmonogram request, HarmonogramFaktur h, CancellationToken ct) => Task.FromResult(h.Wstrzymaj(time.GetUtcNow()));
}

/// <summary>Wznawia harmonogram. <see cref="Zalegle"/>: za terminy z przerwy powstaną szkice; bez tego zostaną zapisane w historii jako pominięte.</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record WznowHarmonogram(Guid Id, bool Zalegle) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WznowHarmonogramHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, RozliczanieTerminow rozliczanie, ICurrentUser user, TimeProvider time)
    : HarmonogramHandler<WznowHarmonogram>(repo, serwis)
{
    protected override Guid IdZ(WznowHarmonogram request) => request.Id;

    protected override async Task<Result> WykonajAsync(WznowHarmonogram request, HarmonogramFaktur h, CancellationToken ct)
    {
        var pominiete = h.Wznow(request.Zalegle, Serwis.Dzis, Serwis.Wolny, time.GetUtcNow());
        if (pominiete.IsFailure)
        {
            return Result.Failure(pominiete.Error);
        }

        rozliczanie.ZapiszPominiete(h, pominiete.Value, user.UserId?.Value);
        return await Serwis.BladNajblizszegoAsync(h, ct).ConfigureAwait(false) is { } blad ? Result.Failure(blad) : Result.Success();
    }
}

/// <summary>Pomija jeden termin; <see cref="Pomin"/> = <c>false</c> cofa pominięcie.</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record PominTerminHarmonogramu(Guid Id, DateOnly Termin, bool Pomin) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PominTerminHarmonogramuHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, TimeProvider time) : HarmonogramHandler<PominTerminHarmonogramu>(repo, serwis)
{
    protected override Guid IdZ(PominTerminHarmonogramu request) => request.Id;

    protected override Task<Result> WykonajAsync(PominTerminHarmonogramu request, HarmonogramFaktur h, CancellationToken ct) =>
        Task.FromResult(request.Pomin ? h.Pomin(request.Termin, Serwis.Wolny, time.GetUtcNow()) : h.PrzywrocTermin(request.Termin, time.GetUtcNow()));
}

/// <summary>Od razu przygotowuje szkic faktury za najbliższy termin (zawsze szkic, także przy włączonym automacie).</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record PrzygotujFaktureHarmonogramu(Guid Id) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzygotujFaktureHarmonogramuHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, RozliczanieTerminow rozliczanie, ICurrentUser user)
    : HarmonogramHandler<PrzygotujFaktureHarmonogramu>(repo, serwis)
{
    protected override Guid IdZ(PrzygotujFaktureHarmonogramu request) => request.Id;

    protected override async Task<Result> WykonajAsync(PrzygotujFaktureHarmonogramu request, HarmonogramFaktur h, CancellationToken ct)
    {
        if (h.Status != StatusHarmonogramu.Aktywny)
        {
            return Result.Failure(BledyHarmonogramu.NieAktywny);
        }

        var kto = user.UserId?.Value;
        if (rozliczanie.NastepnyPoPominietych(h, kto) is not { } t)
        {
            return Result.Failure(BledyHarmonogramu.BrakTerminow);
        }

        var szkic = await rozliczanie.SzkicAsync(h, t, ct).ConfigureAwait(false);
        if (szkic.IsFailure)
        {
            return Result.Failure(szkic.Error);
        }

        rozliczanie.Zakoncz(h, t, szkic.Value.Faktura, t.DataWystawienia < Serwis.Dzis ? WynikTerminu.ZaleglySzkic : WynikTerminu.Szkic, null, kto);
        return Result.Success();
    }
}

/// <summary>
/// Zgoda na wystawianie bez sprawdzania. Wymaga ponownego potwierdzenia tożsamości i obejmuje wyłącznie dane, które użytkownik widział (<see cref="Odcisk"/>);
/// każda późniejsza zmiana cofa ją do szkiców. Nie obejmuje KSeF.
/// </summary>
[RequiresPermission(CykliczneSupport.Automat)]
[RequiresStepUp]
public sealed record WlaczAutomatHarmonogramu(Guid Id, string? Tryb, string? Odcisk) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class WlaczAutomatHarmonogramuValidator : AbstractValidator<WlaczAutomatHarmonogramu>
{
    public WlaczAutomatHarmonogramuValidator()
    {
        RuleFor(x => x.Tryb).Must(t => t is nameof(TrybHarmonogramu.Wystaw) or nameof(TrybHarmonogramu.WystawIWyslij)).WithMessage("Wybierz: Wystaw albo WystawIWyslij.");
        RuleFor(x => x.Odcisk).NotEmpty().MaximumLength(64);
    }
}

internal sealed class WlaczAutomatHarmonogramuHandler(
    IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, FakturaHarmonogramu faktury, ICurrentPermissions uprawnienia, ICurrentUser user, TimeProvider time)
    : HarmonogramHandler<WlaczAutomatHarmonogramu>(repo, serwis)
{
    protected override Guid IdZ(WlaczAutomatHarmonogramu request) => request.Id;

    protected override async Task<Result> WykonajAsync(WlaczAutomatHarmonogramu request, HarmonogramFaktur h, CancellationToken ct)
    {
        var tryb = Enum.Parse<TrybHarmonogramu>(request.Tryb!);
        var moje = await uprawnienia.GetAsync(ct).ConfigureAwait(false);
        if (user.UserId is not { } kto || moje?.Has("faktury.wystaw") != true || (tryb == TrybHarmonogramu.WystawIWyslij && !moje.Has("faktury.wysylka")))
        {
            return Result.Failure(CykliczneSupport.BrakPrawaWystawiania);
        }

        var odcisk = await faktury.OdciskAsync(h, ct).ConfigureAwait(false);
        return odcisk != request.Odcisk ? Result.Failure(CykliczneSupport.OdciskNieaktualny) : h.PotwierdzAutomat(tryb, kto.Value, odcisk, time.GetUtcNow());
    }
}

/// <summary>Wyłączenie automatu niczego nie wystawia, więc wystarczy zwykła edycja.</summary>
[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record WylaczAutomatHarmonogramu(Guid Id) : ICommand<HarmonogramDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WylaczAutomatHarmonogramuHandler(IHarmonogramFakturRepository repo, HarmonogramySerwis serwis, TimeProvider time)
    : HarmonogramHandler<WylaczAutomatHarmonogramu>(repo, serwis)
{
    protected override Guid IdZ(WylaczAutomatHarmonogramu request) => request.Id;

    protected override Task<Result> WykonajAsync(WylaczAutomatHarmonogramu request, HarmonogramFaktur h, CancellationToken ct) => Task.FromResult(h.WylaczAutomat(time.GetUtcNow()));
}

[RequiresPermission(CykliczneSupport.Edycja)]
public sealed record UsunHarmonogram(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunHarmonogramHandler(IHarmonogramFakturRepository repo) : IRequestHandler<UsunHarmonogram, Result>
{
    public async Task<Result> Handle(UsunHarmonogram request, CancellationToken cancellationToken)
    {
        if (await repo.DoZmianyAsync(new HarmonogramFakturId(request.Id), cancellationToken).ConfigureAwait(false) is not { } h)
        {
            return Result.Failure(CykliczneSupport.NieIstnieje);
        }

        if (h.Status != StatusHarmonogramu.Roboczy)
        {
            return Result.Failure(CykliczneSupport.MaHistorie);
        }

        repo.Remove(h);
        return Result.Success();
    }
}
