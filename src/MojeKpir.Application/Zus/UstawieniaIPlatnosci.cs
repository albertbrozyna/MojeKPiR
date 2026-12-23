using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Zus;

// ---------- Ustawienia ----------

public sealed record UstawieniaZusDto(
    Guid Id, DateOnly ObowiazujeOd, bool DobrowolneChorobowe, decimal? StopaWypadkowa, decimal? ZadeklarowanaPodstawa, bool BezFunduszy, bool SkladkiWKosztach,
    bool ZdrowotnaWgPoprzedniegoRoku, decimal? PrzychodPoprzedniegoRoku, decimal? DochodPoprzedniegoRoku, int? DniPoprzedniegoRoku)
{
    internal static UstawieniaZusDto Z(UstawieniaZus u) => new(
        u.Id.Value, u.ObowiazujeOd, u.Dane.DobrowolneChorobowe, u.Dane.StopaWypadkowa, u.Dane.ZadeklarowanaPodstawa, u.Dane.BezFunduszy, u.Dane.SkladkiWKosztach,
        u.Dane.ZdrowotnaWgPoprzedniegoRoku, u.Dane.PrzychodPoprzedniegoRoku, u.Dane.DochodPoprzedniegoRoku, u.Dane.DniPoprzedniegoRoku);
}

[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record ListaUstawienZus : IQuery<CursorPage<UstawieniaZusDto>>, ITenantScoped;

internal sealed class ListaUstawienZusHandler(IZusRepository zus) : IRequestHandler<ListaUstawienZus, Result<CursorPage<UstawieniaZusDto>>>
{
    public async Task<Result<CursorPage<UstawieniaZusDto>>> Handle(ListaUstawienZus request, CancellationToken cancellationToken) =>
        new CursorPage<UstawieniaZusDto>([.. (await zus.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).Reverse().Select(UstawieniaZusDto.Z)], null);
}

public sealed record UstawieniaZusDane(
    DateOnly ObowiazujeOd, bool DobrowolneChorobowe = false, decimal? StopaWypadkowa = null, decimal? ZadeklarowanaPodstawa = null, bool BezFunduszy = false, bool SkladkiWKosztach = false,
    bool ZdrowotnaWgPoprzedniegoRoku = false, decimal? PrzychodPoprzedniegoRoku = null, decimal? DochodPoprzedniegoRoku = null, int? DniPoprzedniegoRoku = null);

/// <summary>Zapisuje ustawienia od podanego miesiąca; ten sam miesiąc podany ponownie zastępuje wcześniejszy wpis (zmiana trafia do audytu).</summary>
[RequiresPermission("zus.edycja")]
[AllowApiKey]
public sealed record ZapiszUstawieniaZus(UstawieniaZusDane Dane) : ICommand<UstawieniaZusDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZusSupport.TypUstawien;

    string IAuditSubject.ResourceId => ZusSupport.Kod(Dane.ObowiazujeOd);
}

public sealed class ZapiszUstawieniaZusValidator : AbstractValidator<ZapiszUstawieniaZus>
{
    public ZapiszUstawieniaZusValidator() =>
        RuleFor(x => x.Dane.ObowiazujeOd).Must(d => d.Year is >= 2000 and <= 2200).OverridePropertyName("obowiazujeOd").WithMessage("Podaj datę z lat 2000–2200.");
}

internal sealed class ZapiszUstawieniaZusHandler(IZusRepository zus, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<ZapiszUstawieniaZus, Result<UstawieniaZusDto>>
{
    public async Task<Result<UstawieniaZusDto>> Handle(ZapiszUstawieniaZus request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var zasady = (await reguly.ForAsync(d.ObowiazujeOd, cancellationToken).ConfigureAwait(false)).Get(ZusRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var dane = new DaneUstawienZus(
            d.DobrowolneChorobowe, d.StopaWypadkowa, d.ZadeklarowanaPodstawa, d.BezFunduszy, d.SkladkiWKosztach, d.ZdrowotnaWgPoprzedniegoRoku, d.PrzychodPoprzedniegoRoku,
            d.DochodPoprzedniegoRoku, d.DniPoprzedniegoRoku);
        if ((await zus.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(u => u.ObowiazujeOd == d.ObowiazujeOd) is { } istniejace)
        {
            var zmiana = istniejace.Zmien(dane, zasady.Value);
            return zmiana.IsFailure ? zmiana.Error : UstawieniaZusDto.Z(istniejace);
        }

        var nowe = UstawieniaZus.Utworz(new UstawieniaZusId(ids.NewId()), tenantId, d.ObowiazujeOd, dane, zasady.Value);
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        zus.Add(nowe.Value);
        return UstawieniaZusDto.Z(nowe.Value);
    }
}

[RequiresPermission("zus.edycja")]
public sealed record UsunUstawieniaZus(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZusSupport.TypUstawien;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunUstawieniaZusHandler(IZusRepository zus) : IRequestHandler<UsunUstawieniaZus, Result>
{
    public async Task<Result> Handle(UsunUstawieniaZus request, CancellationToken cancellationToken)
    {
        if ((await zus.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(u => u.Id.Value == request.Id) is not { } u)
        {
            return Error.NotFound("zus.ustawienia_nie_istnieja", "Ustawienia ZUS nie istnieją.");
        }

        zus.Remove(u);
        return Result.Success();
    }
}

// ---------- Wpłaty ----------

public sealed record PlatnoscZusDto(
    Guid Id, DateOnly Data, string Miesiac, string Rodzaj, decimal Kwota, decimal Spoleczne, decimal Zdrowotna, decimal Fundusze, string? Opis)
{
    internal static PlatnoscZusDto Z(PlatnoscZus p) =>
        new(p.Id.Value, p.Data, ZusSupport.Kod(p.Miesiac), p.Rodzaj.ToString(), p.Kwota, p.Spoleczne, p.Zdrowotna, p.Fundusze, p.Opis);
}

/// <summary>Wpłaty wg roku daty zapłaty.</summary>
[RequiresPermission("zus.odczyt")]
[AllowApiKey]
public sealed record ListaPlatnosciZus(int? Rok) : IQuery<CursorPage<PlatnoscZusDto>>, ITenantScoped;

public sealed class ListaPlatnosciZusValidator : AbstractValidator<ListaPlatnosciZus>
{
    public ListaPlatnosciZusValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class ListaPlatnosciZusHandler(IZusRepository zus) : IRequestHandler<ListaPlatnosciZus, Result<CursorPage<PlatnoscZusDto>>>
{
    public async Task<Result<CursorPage<PlatnoscZusDto>>> Handle(ListaPlatnosciZus request, CancellationToken cancellationToken) =>
        new CursorPage<PlatnoscZusDto>(
            [
                .. (await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false)).Where(p => request.Rok is null || p.Data.Year == request.Rok).Reverse().Select(PlatnoscZusDto.Z),
            ],
            null);
}

/// <summary>Dane wpłaty. Bez podziału kwota dzieli się proporcjonalnie do należnych składek miesiąca; dopłata roczna w całości dotyczy składki zdrowotnej.</summary>
public sealed record PlatnoscZusDane(
    DateOnly Data, string Miesiac, decimal Kwota, string? Rodzaj = null, decimal? Spoleczne = null, decimal? Zdrowotna = null, decimal? Fundusze = null, string? Opis = null);

[RequiresPermission("zus.edycja")]
[AllowApiKey]
public sealed record ZarejestrujPlatnoscZus(PlatnoscZusDane Dane) : ICommand<PlatnoscZusDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => ZusSupport.TypPlatnosci;

    string IAuditSubject.ResourceId => Dane.Miesiac;
}

public sealed class ZarejestrujPlatnoscZusValidator : AbstractValidator<ZarejestrujPlatnoscZus>
{
    public ZarejestrujPlatnoscZusValidator()
    {
        RuleFor(x => x.Dane.Miesiac).NotEmpty().Matches(ZusSupport.WzorzecMiesiaca).OverridePropertyName("miesiac").WithMessage("Miesiąc w postaci RRRR-MM.");
        RuleFor(x => x.Dane.Data).Must(d => d.Year is >= 2000 and <= 2200).OverridePropertyName("data").WithMessage("Podaj datę z lat 2000–2200.");
        RuleFor(x => x.Dane.Rodzaj).Must(r => r is null || Enum.GetNames<RodzajPlatnosciZus>().Contains(r)).OverridePropertyName("rodzaj").WithMessage("Nieznany rodzaj wpłaty.");
    }
}

internal sealed class ZarejestrujPlatnoscZusHandler(
    IZusRepository zus, LiczenieZus liczenie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZarejestrujPlatnoscZus, Result<PlatnoscZusDto>>
{
    public async Task<Result<PlatnoscZusDto>> Handle(ZarejestrujPlatnoscZus request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        if (ZusSupport.Parsuj(d.Miesiac) is not { } miesiac)
        {
            return ZusSupport.BledneOkres;
        }

        var rodzaj = d.Rodzaj is null ? RodzajPlatnosciZus.Skladki : Enum.Parse<RodzajPlatnosciZus>(d.Rodzaj);
        PodzialPlatnosciZus? podzial;
        if (d.Spoleczne is not null || d.Zdrowotna is not null || d.Fundusze is not null)
        {
            podzial = new PodzialPlatnosciZus(d.Spoleczne ?? 0m, d.Zdrowotna ?? 0m, d.Fundusze ?? 0m);
        }
        else if (rodzaj == RodzajPlatnosciZus.RozliczenieRoczne)
        {
            podzial = new PodzialPlatnosciZus(0m, d.Kwota, 0m);
        }
        else
        {
            podzial = await PodzialAsync(miesiac, d.Kwota, cancellationToken).ConfigureAwait(false);
        }

        var p = PlatnoscZus.Utworz(new PlatnoscZusId(ids.NewId()), tenantId, d.Data, miesiac, rodzaj, d.Kwota, podzial, d.Opis, kalendarz.Today(), time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        zus.Add(p.Value);
        return PlatnoscZusDto.Z(p.Value);
    }

    /// <summary>Należne z zatwierdzonych składek, a gdy ich nie ma — z bieżącego wyliczenia.</summary>
    private async Task<PodzialPlatnosciZus?> PodzialAsync(DateOnly miesiac, decimal kwota, CancellationToken ct)
    {
        var kwoty = (await liczenie.StanAsync(ct).ConfigureAwait(false)).Skladki.LastOrDefault(s => s.Miesiac == miesiac)?.Kwoty;
        if (kwoty is null)
        {
            var r = await liczenie.MiesiacAsync(miesiac, ct).ConfigureAwait(false);
            if (r.IsFailure)
            {
                return null;
            }

            kwoty = r.Value.Kwoty;
        }

        return PodzialPlatnosciZus.Proporcjonalnie(kwota, new PodzialPlatnosciZus(kwoty.Spoleczne.Razem, kwoty.Zdrowotna, kwoty.Spoleczne.Fundusze));
    }
}

[RequiresPermission("zus.edycja")]
public sealed record UsunPlatnoscZus(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZusSupport.TypPlatnosci;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunPlatnoscZusHandler(IZusRepository zus) : IRequestHandler<UsunPlatnoscZus, Result>
{
    public async Task<Result> Handle(UsunPlatnoscZus request, CancellationToken cancellationToken)
    {
        if ((await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(p => p.Id.Value == request.Id) is not { } p)
        {
            return Error.NotFound("zus.platnosc_nie_istnieje", "Wpłata nie istnieje.");
        }

        zus.Remove(p);
        return Result.Success();
    }
}
