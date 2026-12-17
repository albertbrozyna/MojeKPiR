using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Slowniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Slowniki;

/// <summary>Dane nowego słownika: kod (niezmienny), nazwa domyślna i opcjonalne tłumaczenia nazwy (<c>język → tekst</c>).</summary>
public sealed record SlownikDane(string? Kod, string? Nazwa, IReadOnlyDictionary<string, string>? NazwaTlumaczenia, string? Opis);

/// <summary>Zmiana słownika (bez kodu — kod jest niezmienny, bo zapisują go dane, np. pola własne).</summary>
public sealed record SlownikZmiana(string? Nazwa, IReadOnlyDictionary<string, string>? NazwaTlumaczenia, string? Opis);

public sealed record PozycjaSlownikaDane(string? Kod, string? Etykieta, IReadOnlyDictionary<string, string>? EtykietaTlumaczenia, string? Kolor, string? Wartosc);

public sealed record PozycjaSlownikaZmiana(string? Etykieta, IReadOnlyDictionary<string, string>? EtykietaTlumaczenia, string? Kolor, string? Wartosc);

public sealed record KolejnoscPozycji(IReadOnlyList<string>? Kody);

internal static class SlownikiKomendySupport
{
    public static async Task<Result<SlownikDto>> ZmienAsync(
        ISlownikWlasnyRepository slowniki, ITranslator translator, Guid id, Func<SlownikWlasny, Result> zmiana, CancellationToken cancellationToken)
    {
        if (await slowniki.GetAsync(new SlownikWlasnyId(id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SlownikiSupport.NieIstnieje;
        }

        var wynik = zmiana(s);
        return wynik.IsFailure ? wynik.Error : SlownikiSupport.Z(s, translator);
    }
}

[RequiresPermission("slowniki.edycja")]
public sealed record UtworzSlownik(SlownikDane Dane) : ICommand<SlownikDto>, ITenantScoped;

public sealed class UtworzSlownikValidator : AbstractValidator<UtworzSlownik>
{
    public UtworzSlownikValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Kod).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscKodu).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Nazwa).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscNazwy).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Opis).MaximumLength(SlownikWlasny.MaksymalnaDlugoscOpisu).When(x => x.Dane is not null);
    }
}

internal sealed class UtworzSlownikHandler(
    ISlownikWlasnyRepository slowniki, RejestrSlownikow rejestr, ITenantContext tenant, IIdGenerator ids, TimeProvider time, ITranslator translator)
    : IRequestHandler<UtworzSlownik, Result<SlownikDto>>
{
    public async Task<Result<SlownikDto>> Handle(UtworzSlownik request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var nowy = SlownikWlasny.Utworz(
            new SlownikWlasnyId(ids.NewId()), tenantId, d.Kod, new TekstWielojezyczny(d.Nazwa, d.NazwaTlumaczenia), d.Opis, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        var s = nowy.Value;
        if (rejestr.JestWbudowany(s.Kod) || await slowniki.FindByKodAsync(s.Kod, cancellationToken).ConfigureAwait(false) is not null)
        {
            return SlownikiSupport.KodZajety;
        }

        if (await slowniki.CountAsync(cancellationToken).ConfigureAwait(false) >= SlownikiSupport.MaksymalnaLiczbaSlownikow)
        {
            return SlownikiSupport.Limit;
        }

        slowniki.Add(s);
        return SlownikiSupport.Z(s, translator);
    }
}

[RequiresPermission("slowniki.edycja")]
public sealed record ZmienSlownik(Guid Id, SlownikZmiana Dane) : ICommand<SlownikDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienSlownikValidator : AbstractValidator<ZmienSlownik>
{
    public ZmienSlownikValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Nazwa).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscNazwy).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Opis).MaximumLength(SlownikWlasny.MaksymalnaDlugoscOpisu).When(x => x.Dane is not null);
    }
}

internal sealed class ZmienSlownikHandler(ISlownikWlasnyRepository slowniki, ITranslator translator) : IRequestHandler<ZmienSlownik, Result<SlownikDto>>
{
    public Task<Result<SlownikDto>> Handle(ZmienSlownik request, CancellationToken cancellationToken) =>
        SlownikiKomendySupport.ZmienAsync(
            slowniki, translator, request.Id, s => s.Zmien(new TekstWielojezyczny(request.Dane.Nazwa, request.Dane.NazwaTlumaczenia), request.Dane.Opis), cancellationToken);
}

[RequiresPermission("slowniki.edycja")]
public sealed record DezaktywujSlownik(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class DezaktywujSlownikHandler(ISlownikWlasnyRepository slowniki) : IRequestHandler<DezaktywujSlownik, Result>
{
    public async Task<Result> Handle(DezaktywujSlownik request, CancellationToken cancellationToken) =>
        await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } s ? s.Dezaktywuj() : SlownikiSupport.NieIstnieje;
}

[RequiresPermission("slowniki.edycja")]
public sealed record AktywujSlownik(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AktywujSlownikHandler(ISlownikWlasnyRepository slowniki) : IRequestHandler<AktywujSlownik, Result>
{
    public async Task<Result> Handle(AktywujSlownik request, CancellationToken cancellationToken) =>
        await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } s ? s.Aktywuj() : SlownikiSupport.NieIstnieje;
}

// ---------- Pozycje ----------

[RequiresPermission("slowniki.edycja")]
public sealed record DodajPozycjeSlownika(Guid Id, PozycjaSlownikaDane Dane) : ICommand<SlownikDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class DodajPozycjeSlownikaValidator : AbstractValidator<DodajPozycjeSlownika>
{
    public DodajPozycjeSlownikaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Kod).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscKodu).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Etykieta).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscEtykiety).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Wartosc).MaximumLength(SlownikWlasny.MaksymalnaDlugoscWartosci).When(x => x.Dane is not null);
    }
}

internal sealed class DodajPozycjeSlownikaHandler(ISlownikWlasnyRepository slowniki, ITranslator translator) : IRequestHandler<DodajPozycjeSlownika, Result<SlownikDto>>
{
    public Task<Result<SlownikDto>> Handle(DodajPozycjeSlownika request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        return SlownikiKomendySupport.ZmienAsync(
            slowniki, translator, request.Id, s => s.DodajPozycje(d.Kod, new TekstWielojezyczny(d.Etykieta, d.EtykietaTlumaczenia), d.Kolor, d.Wartosc), cancellationToken);
    }
}

[RequiresPermission("slowniki.edycja")]
public sealed record ZmienPozycjeSlownika(Guid Id, string KodPozycji, PozycjaSlownikaZmiana Dane) : ICommand<SlownikDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienPozycjeSlownikaValidator : AbstractValidator<ZmienPozycjeSlownika>
{
    public ZmienPozycjeSlownikaValidator()
    {
        RuleFor(x => x.KodPozycji).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscKodu);
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Etykieta).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscEtykiety).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Wartosc).MaximumLength(SlownikWlasny.MaksymalnaDlugoscWartosci).When(x => x.Dane is not null);
    }
}

internal sealed class ZmienPozycjeSlownikaHandler(ISlownikWlasnyRepository slowniki, ITranslator translator) : IRequestHandler<ZmienPozycjeSlownika, Result<SlownikDto>>
{
    public Task<Result<SlownikDto>> Handle(ZmienPozycjeSlownika request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        return SlownikiKomendySupport.ZmienAsync(
            slowniki, translator, request.Id, s => s.ZmienPozycje(request.KodPozycji, new TekstWielojezyczny(d.Etykieta, d.EtykietaTlumaczenia), d.Kolor, d.Wartosc), cancellationToken);
    }
}

[RequiresPermission("slowniki.edycja")]
public sealed record UstawKolejnoscPozycjiSlownika(Guid Id, KolejnoscPozycji Dane) : ICommand<SlownikDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UstawKolejnoscPozycjiSlownikaValidator : AbstractValidator<UstawKolejnoscPozycjiSlownika>
{
    public UstawKolejnoscPozycjiSlownikaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Kody).NotNull().Must(k => k!.Count <= SlownikWlasny.MaksymalnaLiczbaPozycji).When(x => x.Dane is not null);
    }
}

internal sealed class UstawKolejnoscPozycjiSlownikaHandler(ISlownikWlasnyRepository slowniki, ITranslator translator)
    : IRequestHandler<UstawKolejnoscPozycjiSlownika, Result<SlownikDto>>
{
    public Task<Result<SlownikDto>> Handle(UstawKolejnoscPozycjiSlownika request, CancellationToken cancellationToken) =>
        SlownikiKomendySupport.ZmienAsync(slowniki, translator, request.Id, s => s.UstawKolejnosc(request.Dane.Kody), cancellationToken);
}

[RequiresPermission("slowniki.edycja")]
public sealed record DezaktywujPozycjeSlownika(Guid Id, string KodPozycji) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class DezaktywujPozycjeSlownikaHandler(ISlownikWlasnyRepository slowniki) : IRequestHandler<DezaktywujPozycjeSlownika, Result>
{
    public async Task<Result> Handle(DezaktywujPozycjeSlownika request, CancellationToken cancellationToken) =>
        await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } s
            ? s.DezaktywujPozycje(request.KodPozycji)
            : SlownikiSupport.NieIstnieje;
}

[RequiresPermission("slowniki.edycja")]
public sealed record AktywujPozycjeSlownika(Guid Id, string KodPozycji) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AktywujPozycjeSlownikaHandler(ISlownikWlasnyRepository slowniki) : IRequestHandler<AktywujPozycjeSlownika, Result>
{
    public async Task<Result> Handle(AktywujPozycjeSlownika request, CancellationToken cancellationToken) =>
        await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } s
            ? s.AktywujPozycje(request.KodPozycji)
            : SlownikiSupport.NieIstnieje;
}
