using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

public interface IFakturaKasowaRepository
{
    void Add(FakturaKasowaKpir faktura);

    void Remove(FakturaKasowaKpir faktura);

    Task<FakturaKasowaKpir?> GetAsync(FakturaKasowaId id, CancellationToken cancellationToken);

    /// <summary>Faktury wystawione w roku (najwyżej 2000) wg daty wystawienia.</summary>
    Task<IReadOnlyList<FakturaKasowaKpir>> ListAsync(int rok, CancellationToken cancellationToken);

    Task<bool> NumerZajetyAsync(int rok, string numer, FakturaKasowaId? pomin, CancellationToken cancellationToken);
}

public interface IMetodaKasowaRepository
{
    void Add(MetodaKasowaKpir metoda);

    void Remove(MetodaKasowaKpir metoda);

    Task<MetodaKasowaKpir?> GetAsync(int rok, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record UregulowanieFakturyKasowejDto(DateOnly Data, decimal Kwota);

public sealed record DaneFakturyKasowejDto(
    DateOnly DataWystawienia, string? Numer, string? Kontrahent, decimal KwotaNaleznosci, IReadOnlyList<UregulowanieFakturyKasowejDto>? Uregulowania, string? Uwagi = null)
{
    internal DaneFakturyKasowej DoDomeny() => new(DataWystawienia, Numer, Kontrahent, KwotaNaleznosci, Uregulowania?.Select(u => new UregulowanieFakturyKasowej(u.Data, u.Kwota)).ToList(), Uwagi);
}

/// <summary>Uregulowanie z datą powstania przychodu (art. 14c ust. 2) — <c>null</c>, gdy brak reguły metody kasowej na dzień wystawienia.</summary>
public sealed record UregulowanieFakturyKasowejWidokDto(DateOnly Data, decimal Kwota, DateOnly? DataPrzychodu);

public sealed record FakturaKasowaDto(
    Guid Id, DateOnly DataWystawienia, int Rok, string Numer, string? Kontrahent, decimal KwotaNaleznosci, IReadOnlyList<UregulowanieFakturyKasowejWidokDto> Uregulowania,
    decimal Uregulowano, decimal Pozostalo, DateOnly? DataUregulowania, DateOnly? TerminPrzychodu, string Status, string? Uwagi, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => FakturyKasoweSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static FakturaKasowaDto Z(FakturaKasowaKpir f, RegulaMetodyKasowej? regula) => new(
        f.Id.Value, f.DataWystawienia, f.Rok, f.Numer, f.Kontrahent, f.KwotaNaleznosci,
        [.. f.Uregulowania.Select(u => new UregulowanieFakturyKasowejWidokDto(u.Data, u.Kwota, regula is null ? null : f.DataPrzychodu(u, regula.LataDoPowstaniaPrzychodu)))],
        f.Uregulowano, f.Pozostalo, f.DataUregulowania, regula is null ? null : f.DataWystawienia.AddYears(regula.LataDoPowstaniaPrzychodu),
        FakturyKasoweSupport.Status(f), f.Uwagi, f.UtworzonoO);
}

public sealed record DaneMetodyKasowejDto(decimal PrzychodPoprzedniegoRoku, DateOnly? DataOswiadczenia, bool Kontynuacja, DateOnly? RozpoczecieDzialalnosci, string? Uwagi = null)
{
    internal DaneMetodyKasowej DoDomeny() => new(PrzychodPoprzedniegoRoku, DataOswiadczenia, Kontynuacja, RozpoczecieDzialalnosci, Uwagi);
}

/// <summary>Stan metody kasowej roku: znacznik (zadeklarowana), dane oświadczenia i warunki z reguły obowiązującej w roku (limit, termin).</summary>
public sealed record MetodaKasowaDto(
    int Rok, bool Stosowana, decimal? PrzychodPoprzedniegoRoku, DateOnly? DataOswiadczenia, bool Kontynuacja, DateOnly? RozpoczecieDzialalnosci, string? Uwagi,
    decimal? LimitPrzychodow, DateOnly? TerminOswiadczenia, int? LataDoPowstaniaPrzychodu, DateTimeOffset? ZmienionoO);

public static class FakturyKasoweSupport
{
    public const string TypZasobu = "faktura-kasowa-kpir";

    public static readonly Error NieIstnieje = Error.NotFound("kpir.faktura_kasowa_nie_istnieje", "Faktura w ewidencji faktur kasowych nie istnieje.");

    public static string Status(FakturaKasowaKpir f) => f.DataUregulowania is not null ? "Uregulowana" : f.Uregulowano > 0 ? "CzesciowoUregulowana" : "Nieuregulowana";

    /// <summary>Reguła metody kasowej na dzień (<c>null</c>, gdy brak danych na ten dzień — np. lata przed 2026, BACKLOG P-12).</summary>
    public static async Task<RegulaMetodyKasowej?> RegulaLubBrakAsync(IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var regula = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(KpirEwidencjeRuleKeys.MetodaKasowa);
        return regula.IsSuccess && regula.Value.Waliduj().IsSuccess ? regula.Value : null;
    }

    public static async Task<Result<RegulaMetodyKasowej>> RegulaAsync(IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var regula = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(KpirEwidencjeRuleKeys.MetodaKasowa);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        var poprawna = regula.Value.Waliduj();
        return poprawna.IsFailure ? poprawna.Error : regula.Value;
    }

    public static async Task<Result> NumerWolnyAsync(IFakturaKasowaRepository faktury, DaneFakturyKasowejDto d, FakturaKasowaId? pomin, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(d.Numer) && await faktury.NumerZajetyAsync(d.DataWystawienia.Year, d.Numer.Trim(), pomin, ct).ConfigureAwait(false)
            ? Error.Conflict("kpir.faktura_kasowa_numer", "Faktura o tym numerze jest już w ewidencji tego roku.")
            : Result.Success();
}

public sealed class DaneFakturyKasowejDtoValidator : AbstractValidator<DaneFakturyKasowejDto>
{
    public DaneFakturyKasowejDtoValidator()
    {
        RuleFor(x => x.DataWystawienia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data wystawienia: rok 2000–2200.");
        RuleFor(x => x.Uregulowania).Must(u => u is null || u.Count <= FakturaKasowaKpir.MaksymalnaLiczbaUregulowan)
            .WithMessage($"Najwyżej {FakturaKasowaKpir.MaksymalnaLiczbaUregulowan} uregulowań.");
    }
}

// ---------- Faktury kasowe ----------

[RequiresPermission("kpir.odczyt")]
public sealed record ListaFakturKasowych(int Rok) : IQuery<IReadOnlyList<FakturaKasowaDto>>, ITenantScoped;

public sealed class ListaFakturKasowychValidator : AbstractValidator<ListaFakturKasowych>
{
    public ListaFakturKasowychValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
}

internal sealed class ListaFakturKasowychHandler(IFakturaKasowaRepository faktury, IRuleSetResolver reguly)
    : IRequestHandler<ListaFakturKasowych, Result<IReadOnlyList<FakturaKasowaDto>>>
{
    public async Task<Result<IReadOnlyList<FakturaKasowaDto>>> Handle(ListaFakturKasowych request, CancellationToken cancellationToken)
    {
        var lista = await faktury.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        var regula = await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, new DateOnly(request.Rok, 12, 31), cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<FakturaKasowaDto>>.Success([.. lista.Select(f => FakturaKasowaDto.Z(f, regula))]);
    }
}

[RequiresPermission("kpir.odczyt")]
public sealed record PobierzFaktureKasowa(Guid Id) : IQuery<FakturaKasowaDto>, ITenantScoped;

internal sealed class PobierzFaktureKasowaHandler(IFakturaKasowaRepository faktury, IRuleSetResolver reguly) : IRequestHandler<PobierzFaktureKasowa, Result<FakturaKasowaDto>>
{
    public async Task<Result<FakturaKasowaDto>> Handle(PobierzFaktureKasowa request, CancellationToken cancellationToken) =>
        await faktury.GetAsync(new FakturaKasowaId(request.Id), cancellationToken).ConfigureAwait(false) is { } f
            ? FakturaKasowaDto.Z(f, await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, f.DataWystawienia, cancellationToken).ConfigureAwait(false))
            : FakturyKasoweSupport.NieIstnieje;
}

[RequiresPermission("kpir.ewidencje")]
public sealed record UtworzFaktureKasowa(DaneFakturyKasowejDto Dane) : ICommand<FakturaKasowaDto>, ITenantScoped;

public sealed class UtworzFaktureKasowaValidator : AbstractValidator<UtworzFaktureKasowa>
{
    public UtworzFaktureKasowaValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneFakturyKasowejDtoValidator());
}

internal sealed class UtworzFaktureKasowaHandler(IFakturaKasowaRepository faktury, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzFaktureKasowa, Result<FakturaKasowaDto>>
{
    public async Task<Result<FakturaKasowaDto>> Handle(UtworzFaktureKasowa request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var wolny = await FakturyKasoweSupport.NumerWolnyAsync(faktury, request.Dane, null, cancellationToken).ConfigureAwait(false);
        if (wolny.IsFailure)
        {
            return wolny.Error;
        }

        var f = FakturaKasowaKpir.Utworz(new FakturaKasowaId(ids.NewId()), tenantId, request.Dane.DoDomeny(), time.GetUtcNow());
        if (f.IsFailure)
        {
            return f.Error;
        }

        faktury.Add(f.Value);
        return FakturaKasowaDto.Z(f.Value, await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, f.Value.DataWystawienia, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Zmiana pozycji ewidencji faktur kasowych, w tym dopisanie uregulowań (art. 14c ust. 3 — także częściowych).</summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record ZmienFaktureKasowa(Guid Id, DaneFakturyKasowejDto Dane) : ICommand<FakturaKasowaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturyKasoweSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienFaktureKasowaValidator : AbstractValidator<ZmienFaktureKasowa>
{
    public ZmienFaktureKasowaValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneFakturyKasowejDtoValidator());
}

internal sealed class ZmienFaktureKasowaHandler(IFakturaKasowaRepository faktury, IRuleSetResolver reguly) : IRequestHandler<ZmienFaktureKasowa, Result<FakturaKasowaDto>>
{
    public async Task<Result<FakturaKasowaDto>> Handle(ZmienFaktureKasowa request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaKasowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturyKasoweSupport.NieIstnieje;
        }

        var wolny = await FakturyKasoweSupport.NumerWolnyAsync(faktury, request.Dane, f.Id, cancellationToken).ConfigureAwait(false);
        if (wolny.IsFailure)
        {
            return wolny.Error;
        }

        var wynik = f.Zmien(request.Dane.DoDomeny());
        return wynik.IsFailure
            ? wynik.Error
            : FakturaKasowaDto.Z(f, await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, f.DataWystawienia, cancellationToken).ConfigureAwait(false));
    }
}

[RequiresPermission("kpir.ewidencje")]
public sealed record UsunFaktureKasowa(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturyKasoweSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunFaktureKasowaHandler(IFakturaKasowaRepository faktury) : IRequestHandler<UsunFaktureKasowa, Result>
{
    public async Task<Result> Handle(UsunFaktureKasowa request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaKasowaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturyKasoweSupport.NieIstnieje;
        }

        faktury.Remove(f);
        return Result.Success();
    }
}

// ---------- Metoda kasowa ----------

[RequiresPermission("kpir.odczyt")]
public sealed record PobierzMetodeKasowa(int Rok) : IQuery<MetodaKasowaDto>, ITenantScoped;

public sealed class PobierzMetodeKasowaValidator : AbstractValidator<PobierzMetodeKasowa>
{
    public PobierzMetodeKasowaValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
}

internal sealed class PobierzMetodeKasowaHandler(IMetodaKasowaRepository metody, IRuleSetResolver reguly) : IRequestHandler<PobierzMetodeKasowa, Result<MetodaKasowaDto>>
{
    public async Task<Result<MetodaKasowaDto>> Handle(PobierzMetodeKasowa request, CancellationToken cancellationToken)
    {
        var m = await metody.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        var regula = await FakturyKasoweSupport.RegulaLubBrakAsync(reguly, new DateOnly(request.Rok, 1, 1), cancellationToken).ConfigureAwait(false);
        return MetodaKasowaWidok.Z(request.Rok, m, regula);
    }
}

internal static class MetodaKasowaWidok
{
    public static MetodaKasowaDto Z(int rok, MetodaKasowaKpir? m, RegulaMetodyKasowej? regula) => new(
        rok, m is not null, m?.PrzychodPoprzedniegoRoku, m?.DataOswiadczenia, m?.Kontynuacja ?? false, m?.RozpoczecieDzialalnosci, m?.Uwagi,
        regula?.LimitPrzychodowPoprzedniegoRoku, regula?.TerminOswiadczenia(rok, m?.RozpoczecieDzialalnosci), regula?.LataDoPowstaniaPrzychodu, m?.ZmienionoO);
}

/// <summary>Zadeklarowanie (albo zmiana danych) metody kasowej na rok — limit przychodów i termin oświadczenia z reguły obowiązującej 1 stycznia roku.</summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record UstawMetodeKasowa(int Rok, DaneMetodyKasowejDto Dane) : ICommand<MetodaKasowaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "metoda-kasowa-kpir";

    string IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class UstawMetodeKasowaValidator : AbstractValidator<UstawMetodeKasowa>
{
    public UstawMetodeKasowaValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Dane).NotNull();
    }
}

internal sealed class UstawMetodeKasowaHandler(IMetodaKasowaRepository metody, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UstawMetodeKasowa, Result<MetodaKasowaDto>>
{
    public async Task<Result<MetodaKasowaDto>> Handle(UstawMetodeKasowa request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var regula = await FakturyKasoweSupport.RegulaAsync(reguly, new DateOnly(request.Rok, 1, 1), cancellationToken).ConfigureAwait(false);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        var m = await metody.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        if (m is null)
        {
            var nowa = MetodaKasowaKpir.Utworz(new MetodaKasowaKpirId(ids.NewId()), tenantId, request.Rok, request.Dane.DoDomeny(), regula.Value, time.GetUtcNow());
            if (nowa.IsFailure)
            {
                return nowa.Error;
            }

            metody.Add(nowa.Value);
            return MetodaKasowaWidok.Z(request.Rok, nowa.Value, regula.Value);
        }

        var wynik = m.Zmien(request.Dane.DoDomeny(), regula.Value, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : MetodaKasowaWidok.Z(request.Rok, m, regula.Value);
    }
}

/// <summary>Usunięcie znacznika metody kasowej roku (np. rezygnacja zgłoszona do 20 lutego — art. 14c ust. 11 albo błędna deklaracja).</summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record UsunMetodeKasowa(int Rok) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "metoda-kasowa-kpir";

    string IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class UsunMetodeKasowaHandler(IMetodaKasowaRepository metody) : IRequestHandler<UsunMetodeKasowa, Result>
{
    public async Task<Result> Handle(UsunMetodeKasowa request, CancellationToken cancellationToken)
    {
        if (await metody.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false) is not { } m)
        {
            return Error.NotFound("kpir.metoda_kasowa_brak", "Metoda kasowa nie jest zadeklarowana na ten rok.");
        }

        metody.Remove(m);
        return Result.Success();
    }
}
