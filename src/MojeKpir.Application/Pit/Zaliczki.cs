using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pit;

public sealed record WersjaZaliczkiPitDto(int Wersja, DateTimeOffset ZatwierdzonoO, decimal Zaliczka, string? Uzasadnienie);

/// <summary>
/// Zaliczka okresu liczona na bieżąco, krok po kroku narastająco od początku roku; <see cref="Status"/>: <c>Robocze</c>, <c>Zatwierdzone</c> albo <c>WymagaKorekty</c>.
/// Odliczenia są pokazane w wysokości faktycznie wykorzystanej.
/// </summary>
public sealed record ZaliczkaPitDto(
    string Okres, string Status, int Wersja, string FormaOpodatkowania, decimal Przychod, decimal Koszty, decimal Dochod, decimal Straty, decimal SkladkiSpoleczne,
    decimal SkladkaZdrowotna, decimal OdliczeniaOdDochodu, decimal Podstawa, decimal Podatek, decimal Poprzednie, decimal Zaliczka, DateOnly Termin, decimal Zaplacono, decimal DoZaplaty,
    string? Uzasadnienie, IReadOnlyList<string> Ostrzezenia, IReadOnlyList<WersjaZaliczkiPitDto> Wersje)
{
    internal static ZaliczkaPitDto Z(LiczeniePit.Zaliczka z)
    {
        var k = z.Kwoty;
        var ostatnia = z.Wersje.Count == 0 ? null : z.Wersje[^1];
        var status = ostatnia is null ? StatusyZaliczekPit.Robocze : ostatnia.Zgodna(k, z.Poprzednie) ? StatusyZaliczekPit.Zatwierdzone : StatusyZaliczekPit.WymagaKorekty;
        return new(
            z.Okres.ToString(), status, ostatnia?.Wersja ?? 0, k.Forma, k.Przychod, k.Koszty, k.Dochod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna, k.OdliczeniaOdDochodu, k.Podstawa,
            k.Podatek, z.Poprzednie, z.DoZaplaty, z.Termin, z.Zaplacono, z.DoZaplaty - z.Zaplacono, null, z.Ostrzezenia,
            [.. z.Wersje.Select(w => new WersjaZaliczkiPitDto(w.Wersja, w.ZatwierdzonoO, w.Zaliczka, w.Uzasadnienie))]);
    }
}

public static class StatusyZaliczekPit
{
    public const string Robocze = "Robocze";
    public const string Zatwierdzone = "Zatwierdzone";
    public const string WymagaKorekty = "WymagaKorekty";

    public static readonly IReadOnlyList<string> Wszystkie = [Robocze, Zatwierdzone, WymagaKorekty];
}

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record ZaliczkiPitRoku(int? Rok) : IQuery<CursorPage<ZaliczkaPitDto>>, ITenantScoped;

public sealed class ZaliczkiPitRokuValidator : AbstractValidator<ZaliczkiPitRoku>
{
    public ZaliczkiPitRokuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class ZaliczkiPitRokuHandler(LiczeniePit liczenie, IBusinessCalendar kalendarz) : IRequestHandler<ZaliczkiPitRoku, Result<CursorPage<ZaliczkaPitDto>>>
{
    public async Task<Result<CursorPage<ZaliczkaPitDto>>> Handle(ZaliczkiPitRoku request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var r = await liczenie.ZaliczkiAsync(request.Rok ?? dzis.Year, dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            // Pusta lista zamiast błędu, gdy w wybranym roku nie było jeszcze czego liczyć.
            return r.Error == LiczeniePit.PrzedDzialalnoscia ? new CursorPage<ZaliczkaPitDto>([], null) : r.Error;
        }

        return new CursorPage<ZaliczkaPitDto>([.. r.Value.Reverse().Select(ZaliczkaPitDto.Z)], null);
    }
}

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record PobierzZaliczkePit(string Okres) : IQuery<ZaliczkaPitDto>, ITenantScoped;

internal sealed class PobierzZaliczkePitHandler(LiczeniePit liczenie) : IRequestHandler<PobierzZaliczkePit, Result<ZaliczkaPitDto>>
{
    public async Task<Result<ZaliczkaPitDto>> Handle(PobierzZaliczkePit request, CancellationToken cancellationToken)
    {
        var r = await liczenie.ZaliczkaAsync(request.Okres, cancellationToken).ConfigureAwait(false);
        return r.IsFailure ? r.Error : ZaliczkaPitDto.Z(r.Value);
    }
}

/// <summary><paramref name="Zaliczka"/> — kwota widziana przez użytkownika; inna przy zatwierdzaniu oznacza, że dane zmieniły się w międzyczasie.</summary>
public sealed record ZatwierdzenieZaliczkiPitDane(string? Uzasadnienie, decimal? Zaliczka = null);

/// <summary>Zatwierdza zaliczkę zakończonego okresu albo jej korektę (kolejną wersję).</summary>
[RequiresPermission("pit.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzZaliczkePit(string Okres, ZatwierdzenieZaliczkiPitDane Dane) : ICommand<ZaliczkaPitDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "pit-zaliczka";

    string IAuditSubject.ResourceId => Okres;
}

public sealed class ZatwierdzZaliczkePitValidator : AbstractValidator<ZatwierdzZaliczkePit>
{
    public ZatwierdzZaliczkePitValidator()
    {
        RuleFor(x => x.Okres).Matches(PitWzorce.OkresZaliczki).WithMessage("Okres w postaci RRRR-MM albo RRRR-Qn.");
        RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(ZaliczkaPit.MaksymalnaDlugoscUzasadnienia).OverridePropertyName("uzasadnienie");
    }
}

internal static class PitWzorce
{
    public const string OkresZaliczki = @"^\d{4}-(0[1-9]|1[0-2]|Q[1-4])$";
    public const string OkresWplaty = @"^\d{4}(-(0[1-9]|1[0-2]|Q[1-4]))?$";
}

internal sealed class ZatwierdzZaliczkePitHandler(IPitRepository pit, LiczeniePit liczenie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZatwierdzZaliczkePit, Result<ZaliczkaPitDto>>
{
    public async Task<Result<ZaliczkaPitDto>> Handle(ZatwierdzZaliczkePit request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var r = await liczenie.ZaliczkaAsync(request.Okres, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var z = r.Value;
        if (z.Okres.Koniec >= kalendarz.Today())
        {
            return Error.BusinessRule("pit.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        if (z.Zawieszenie)
        {
            return LiczeniePit.OkresZawieszenia;
        }

        if (request.Dane.Zaliczka is { } widziana && widziana != z.DoZaplaty)
        {
            return Error.Conflict("pit.zaliczka_zmieniona", "Zaliczka zmieniła się w międzyczasie — sprawdź ją jeszcze raz.");
        }

        var nowa = ZaliczkaPit.Zatwierdz(
            new ZaliczkaPitId(ids.NewId()), tenantId, z.Okres, z.Wersje.Count == 0 ? null : z.Wersje[^1], z.Kwoty, z.Poprzednie, request.Dane.Uzasadnienie, time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        pit.Add(nowa.Value);
        return ZaliczkaPitDto.Z(z with { Wersje = [.. z.Wersje, nowa.Value] });
    }
}

/// <summary>Strażnik ustawień firmy: forma opodatkowania i okres zaliczek nie zmieniają się w roku, w którym są zatwierdzone zaliczki.</summary>
internal sealed class PitZatwierdzoneZaliczkiGuard(IPitRepository pit) : IUstawienieFirmyGuard
{
    public async Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken)
    {
        if (rodzaj is not (RodzajUstawienia.FormaOpodatkowania or RodzajUstawienia.OkresZaliczekPit))
        {
            return Result.Success();
        }

        return await pit.OstatniRokZaliczekAsync(cancellationToken).ConfigureAwait(false) >= obowiazujeOd.Year
            ? Error.BusinessRule("pit.ustawienie_rok_rozliczony", "W tym roku są już zatwierdzone zaliczki PIT — podaj datę od kolejnego roku.")
            : Result.Success();
    }
}

/// <summary>Dane do zeznania rocznego (PIT-36 albo PIT-36L) w części dotyczącej działalności; dla roku w toku — prognoza.</summary>
public sealed record RozliczenieRocznePitDto(
    int Rok, string FormaOpodatkowania, decimal Przychod, decimal Koszty, decimal RemanentPoczatkowy, decimal RemanentKoncowy, decimal Dochod, decimal Straty, decimal SkladkiSpoleczne,
    decimal SkladkaZdrowotna, decimal OdliczeniaOdDochodu, decimal Podstawa, decimal PodatekObliczony, decimal OdliczeniaOdPodatku, decimal Podatek, decimal ZaliczkiNalezne,
    decimal Wplacono, decimal DoZaplaty, decimal Nadplata, DateOnly Termin, IReadOnlyList<string> Ostrzezenia);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record RozliczenieRocznePit(int? Rok) : IQuery<RozliczenieRocznePitDto>, ITenantScoped;

public sealed class RozliczenieRocznePitValidator : AbstractValidator<RozliczenieRocznePit>
{
    public RozliczenieRocznePitValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class RozliczenieRocznePitHandler(LiczeniePit liczenie, IBusinessCalendar kalendarz) : IRequestHandler<RozliczenieRocznePit, Result<RozliczenieRocznePitDto>>
{
    public async Task<Result<RozliczenieRocznePitDto>> Handle(RozliczenieRocznePit request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var r = await liczenie.RokAsync(rok, dzis, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var w = r.Value;
        var k = w.Kwoty;
        return new RozliczenieRocznePitDto(
            rok, k.Forma, k.Przychod, k.Koszty, w.RemanentPoczatkowy, w.RemanentKoncowy, k.Dochod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna, k.OdliczeniaOdDochodu, k.Podstawa,
            k.PodatekObliczony, k.OdliczeniaOdPodatku, k.Podatek, w.Zaliczki, w.Wplacono, Math.Max(k.Podatek - w.Wplacono, 0m), Math.Max(w.Wplacono - k.Podatek, 0m), w.Termin, w.Ostrzezenia);
    }
}

/// <summary>
/// Dane do zeznania jako raport — wydruk i eksport (CSV, XLSX i inne) dostarcza silnik raportów. Usługa liczenia jest pobierana dopiero przy wykonaniu:
/// katalog raportów tworzy wszystkie raporty, także gdy moduł PIT albo ZUS jest wyłączony.
/// </summary>
internal sealed class ZeznaniePitRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    public string Code => "pit.zeznanie";

    public string Name => translator.T("pit.raport.zeznanie.nazwa");

    public string Description => translator.T("pit.raport.zeznanie.opis");

    public string? RequiredPermission => "pit.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters => [new("rok", translator.T("pit.filtr.rok"), ReportParameterType.Number, Required: true, Min: 2000, Max: 2200)];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var rok = parameters.Number("rok")!.Value;
        if (rok != decimal.Truncate(rok))
        {
            return Error.Validation(
                "raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { ["parametry.rok"] = [translator.T("kpir.raport.liczba_calkowita")] });
        }

        var r = await services.GetRequiredService<LiczeniePit>().RokAsync((int)rok, kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var k = r.Value.Kwoty;
        (string Klucz, decimal Kwota)[] pozycje =
        [
            ("przychod", k.Przychod), ("koszty", k.Koszty), ("remanent_poczatkowy", r.Value.RemanentPoczatkowy), ("remanent_koncowy", r.Value.RemanentKoncowy), ("dochod", k.Dochod),
            ("straty", k.Straty), ("skladki_spoleczne", k.SkladkiSpoleczne), ("skladka_zdrowotna", k.Zdrowotna), ("odliczenia_od_dochodu", k.OdliczeniaOdDochodu), ("podstawa", k.Podstawa),
            ("podatek_obliczony", k.PodatekObliczony), ("odliczenia_od_podatku", k.OdliczeniaOdPodatku), ("podatek", k.Podatek), ("zaliczki_nalezne", r.Value.Zaliczki),
            ("wplacono", r.Value.Wplacono), ("do_zaplaty", Math.Max(k.Podatek - r.Value.Wplacono, 0m)), ("nadplata", Math.Max(r.Value.Wplacono - k.Podatek, 0m)),
        ];
        return new ReportResult(
            [
                new("pozycja", translator.T("pit.raport.pozycja"), ReportColumnType.Text), new("kwota", translator.T("pit.pole.kwota"), ReportColumnType.Money),
            ],
            [.. pozycje.Select(p => (IReadOnlyList<object?>)[translator.T($"pit.pole.{p.Klucz}"), p.Kwota])]);
    }
}
