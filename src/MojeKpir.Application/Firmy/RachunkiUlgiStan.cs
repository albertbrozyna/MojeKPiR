using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Money;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

public interface IRachunekFirmyRepository
{
    void Add(RachunekFirmy rachunek);

    void Remove(RachunekFirmy rachunek);

    Task<RachunekFirmy?> GetAsync(RachunekFirmyId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RachunekFirmy>> ListAsync(CancellationToken cancellationToken);
}

public interface IUlgaFirmyRepository
{
    void Add(UlgaFirmy ulga);

    Task<UlgaFirmy?> GetAsync(UlgaFirmyId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<UlgaFirmy>> ListAsync(CancellationToken cancellationToken);
}

public interface IStanPoczatkowyRepository
{
    void Add(StanPoczatkowy stan);

    Task<StanPoczatkowy?> GetAsync(int rok, CancellationToken cancellationToken);

    Task<IReadOnlyList<StanPoczatkowy>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>Rejestr rodzajów ulg (OCP): nowy rodzaj = nowa klasa. Zakres ulg w v1 do potwierdzenia przez właściciela (Q-07).</summary>
public interface IRodzajUlgi
{
    string Kod { get; }

    string Nazwa { get; }
}

internal sealed class UlgaNaStartRodzaj : IRodzajUlgi
{
    public string Kod => "UlgaNaStart";

    public string Nazwa => "Ulga na start";
}

internal sealed class PreferencyjnyZusRodzaj : IRodzajUlgi
{
    public string Kod => "PreferencyjnyZus";

    public string Nazwa => "Preferencyjne składki ZUS";
}

internal sealed class MalyZusPlusRodzaj : IRodzajUlgi
{
    public string Kod => "MalyZusPlus";

    public string Nazwa => "Mały ZUS Plus";
}

internal sealed class ZawieszenieRodzaj : IRodzajUlgi
{
    public string Kod => ZawieszenieDzialalnosci.Rodzaj;

    public string Nazwa => "Zawieszenie działalności";
}

// ---------- Rachunki firmy ----------

public sealed record RachunekFirmyDto(Guid Id, string Iban, string IbanMaskowany, string? NazwaBanku, string Waluta, bool Domyslny, bool RachunekVat)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-rachunek";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal static class RachunkiSupport
{
    public const string PurposeIban = "firma-rachunek";
    public const string PurposeIndeks = "firma-rachunek-iban";

    public static EncryptionContext Context(TenantId tenant, Guid id) => new(tenant, PurposeIban, id.ToString());

    public static async Task<RachunekFirmyDto> ToDtoAsync(RachunekFirmy r, IFieldEncryptor encryptor, CancellationToken ct) =>
        new(
            r.Id.Value,
            await encryptor.DecryptAsync(r.IbanZaszyfrowany, Context(r.TenantId, r.Id.Value), ct).ConfigureAwait(false),
            r.IbanMaskowany, r.NazwaBanku, r.Waluta, r.Domyslny, r.RachunekVat);
}

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record ListaRachunkowFirmy : IQuery<IReadOnlyList<RachunekFirmyDto>>, ITenantScoped;

internal sealed class ListaRachunkowFirmyHandler(IRachunekFirmyRepository rachunki, IFieldEncryptor encryptor)
    : IRequestHandler<ListaRachunkowFirmy, Result<IReadOnlyList<RachunekFirmyDto>>>
{
    public async Task<Result<IReadOnlyList<RachunekFirmyDto>>> Handle(ListaRachunkowFirmy request, CancellationToken cancellationToken)
    {
        var lista = new List<RachunekFirmyDto>();
        foreach (var r in (await rachunki.ListAsync(cancellationToken).ConfigureAwait(false)).OrderBy(r => r.Waluta).ThenByDescending(r => r.Domyslny))
        {
            lista.Add(await RachunkiSupport.ToDtoAsync(r, encryptor, cancellationToken).ConfigureAwait(false));
        }

        return Result<IReadOnlyList<RachunekFirmyDto>>.Success(lista);
    }
}

/// <summary>Dodaje rachunek; pierwszy rachunek w danej walucie jest domyślny automatycznie, ten sam IBAN nie może się powtórzyć.</summary>
[RequiresPermission("firma.edycja")]
public sealed record DodajRachunekFirmy(string Iban, string? NazwaBanku, string? Waluta, bool Domyslny, bool RachunekVat)
    : ICommand<RachunekFirmyDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class DodajRachunekFirmyValidator : AbstractValidator<DodajRachunekFirmy>
{
    public DodajRachunekFirmyValidator()
    {
        RuleFor(x => x.Iban).NotEmpty().MaximumLength(40);
        RuleFor(x => x.NazwaBanku).MaximumLength(RachunekFirmy.MaksymalnaDlugoscNazwyBanku);
    }
}

internal sealed class DodajRachunekFirmyHandler(
    IRachunekFirmyRepository rachunki, IFieldEncryptor encryptor, IBlindIndexer indexer, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<DodajRachunekFirmy, Result<RachunekFirmyDto>>
{
    public async Task<Result<RachunekFirmyDto>> Handle(DodajRachunekFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var iban = Iban.Create(request.Iban);
        if (iban.IsFailure)
        {
            return iban.Error;
        }

        var waluta = Waluta.Create(request.Waluta ?? "PLN");
        if (waluta.IsFailure)
        {
            return waluta.Error;
        }

        var indeks = await indexer.ComputeAsync(iban.Value.Value, RachunkiSupport.PurposeIndeks, tenantId, cancellationToken).ConfigureAwait(false);
        var istniejace = await rachunki.ListAsync(cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(r => r.IbanIndeks == indeks))
        {
            return Error.Conflict("firma.rachunek_duplikat", "Ten rachunek jest już dodany.");
        }

        var id = new RachunekFirmyId(ids.NewId());
        var zaszyfrowany = await encryptor.EncryptAsync(iban.Value.Value, RachunkiSupport.Context(tenantId, id.Value), cancellationToken).ConfigureAwait(false);
        var wWalucie = istniejace.Where(r => r.Waluta == waluta.Value.Kod).ToList();
        var domyslny = request.Domyslny || wWalucie.Count == 0;
        var nowy = RachunekFirmy.Utworz(id, tenantId, zaszyfrowany, indeks, iban.Value.Maskowany(), request.NazwaBanku, waluta.Value.Kod, domyslny, request.RachunekVat);
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        if (domyslny)
        {
            wWalucie.ForEach(r => r.UstawDomyslny(false));
        }

        rachunki.Add(nowy.Value);
        return await RachunkiSupport.ToDtoAsync(nowy.Value, encryptor, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("firma.edycja")]
public sealed record ZmienRachunekFirmy(Guid Id, string? NazwaBanku, bool Domyslny, bool RachunekVat)
    : ICommand<RachunekFirmyDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-rachunek";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZmienRachunekFirmyHandler(IRachunekFirmyRepository rachunki, IFieldEncryptor encryptor)
    : IRequestHandler<ZmienRachunekFirmy, Result<RachunekFirmyDto>>
{
    public async Task<Result<RachunekFirmyDto>> Handle(ZmienRachunekFirmy request, CancellationToken cancellationToken)
    {
        var wszystkie = await rachunki.ListAsync(cancellationToken).ConfigureAwait(false);
        var rachunek = wszystkie.FirstOrDefault(r => r.Id.Value == request.Id);
        if (rachunek is null)
        {
            return Error.NotFound("firma.rachunek_nie_istnieje", "Rachunek nie istnieje.");
        }

        if (!request.Domyslny && rachunek.Domyslny)
        {
            return Error.BusinessRule("firma.rachunek_domyslny", "Aby zmienić rachunek domyślny, ustaw domyślnym inny rachunek tej waluty.");
        }

        var wynik = rachunek.Zmien(request.NazwaBanku, request.RachunekVat);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (request.Domyslny && !rachunek.Domyslny)
        {
            wszystkie.Where(r => r.Waluta == rachunek.Waluta && r.Domyslny).ToList().ForEach(r => r.UstawDomyslny(false));
            rachunek.UstawDomyslny(true);
        }

        return await RachunkiSupport.ToDtoAsync(rachunek, encryptor, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("firma.edycja")]
public sealed record UsunRachunekFirmy(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-rachunek";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunRachunekFirmyHandler(IRachunekFirmyRepository rachunki, Wyciagi.IImportWyciaguRepository wyciagi) : IRequestHandler<UsunRachunekFirmy, Result>
{
    public async Task<Result> Handle(UsunRachunekFirmy request, CancellationToken cancellationToken)
    {
        var wszystkie = await rachunki.ListAsync(cancellationToken).ConfigureAwait(false);
        var rachunek = wszystkie.FirstOrDefault(r => r.Id.Value == request.Id);
        if (rachunek is null)
        {
            return Error.NotFound("firma.rachunek_nie_istnieje", "Rachunek nie istnieje.");
        }

        if (rachunek.Domyslny && wszystkie.Any(r => r.Id != rachunek.Id && r.Waluta == rachunek.Waluta))
        {
            return Error.BusinessRule("firma.rachunek_domyslny", "Nie można usunąć rachunku domyślnego; ustaw najpierw domyślnym inny rachunek tej waluty.").WithKey("firma.rachunek_domyslny.usuniecie");
        }

        if (await wyciagi.IstniejeDlaRachunkuAsync(rachunek.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule("firma.rachunek_ma_wyciagi", "Rachunek ma zaimportowane wyciągi — najpierw je wycofaj.");
        }

        rachunki.Remove(rachunek);
        return Result.Success();
    }
}

// ---------- Ulgi ----------

public sealed record UlgaDto(Guid Id, string Rodzaj, string Nazwa, DateOnly Od, DateOnly? Do) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-ulga";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record ListaUlg : IQuery<IReadOnlyList<UlgaDto>>, ITenantScoped;

internal sealed class ListaUlgHandler(IUlgaFirmyRepository ulgi, IEnumerable<IRodzajUlgi> rodzaje)
    : IRequestHandler<ListaUlg, Result<IReadOnlyList<UlgaDto>>>
{
    public async Task<Result<IReadOnlyList<UlgaDto>>> Handle(ListaUlg request, CancellationToken cancellationToken)
    {
        var nazwy = rodzaje.ToDictionary(r => r.Kod, r => r.Nazwa);
        IReadOnlyList<UlgaDto> lista = [.. (await ulgi.ListAsync(cancellationToken).ConfigureAwait(false))
            .OrderBy(u => u.Od).Select(u => new UlgaDto(u.Id.Value, u.Rodzaj, nazwy.GetValueOrDefault(u.Rodzaj, u.Rodzaj), u.Od, u.Do))];
        return Result<IReadOnlyList<UlgaDto>>.Success(lista);
    }
}

[RequiresPermission("firma.ustawienia-podatkowe")]
public sealed record DodajUlge(string Rodzaj, DateOnly Od, DateOnly? Do) : ICommand<UlgaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-ulga";

    string Security.IAuditSubject.ResourceId => Rodzaj;
}

public sealed class DodajUlgeValidator : AbstractValidator<DodajUlge>
{
    public DodajUlgeValidator() => RuleFor(x => x.Rodzaj).NotEmpty().MaximumLength(64);
}

internal sealed class DodajUlgeHandler(IUlgaFirmyRepository ulgi, IEnumerable<IRodzajUlgi> rodzaje, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<DodajUlge, Result<UlgaDto>>
{
    public async Task<Result<UlgaDto>> Handle(DodajUlge request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var rodzaj = rodzaje.FirstOrDefault(r => r.Kod == request.Rodzaj);
        if (rodzaj is null)
        {
            return Error.Validation("firma.ulga_rodzaj", "Nieznany rodzaj ulgi.");
        }

        var istniejace = await ulgi.ListAsync(cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(u => u.Rodzaj == rodzaj.Kod && u.Nakladasie(request.Od, request.Do)))
        {
            return Error.Conflict("firma.ulga_naklada_sie", "Okres tej ulgi nakłada się na istniejący wpis tego rodzaju.");
        }

        var ulga = UlgaFirmy.Utworz(new UlgaFirmyId(ids.NewId()), tenantId, rodzaj.Kod, request.Od, request.Do);
        if (ulga.IsFailure)
        {
            return ulga.Error;
        }

        ulgi.Add(ulga.Value);
        return new UlgaDto(ulga.Value.Id.Value, rodzaj.Kod, rodzaj.Nazwa, ulga.Value.Od, ulga.Value.Do);
    }
}

[RequiresPermission("firma.ustawienia-podatkowe")]
public sealed record ZakonczUlge(Guid Id, DateOnly Do) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-ulga";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZakonczUlgeHandler(IUlgaFirmyRepository ulgi) : IRequestHandler<ZakonczUlge, Result>
{
    public async Task<Result> Handle(ZakonczUlge request, CancellationToken cancellationToken)
    {
        var ulga = await ulgi.GetAsync(new UlgaFirmyId(request.Id), cancellationToken).ConfigureAwait(false);
        return ulga is null ? Error.NotFound("firma.ulga_nie_istnieje", "Ulga nie istnieje.") : ulga.Zakoncz(request.Do);
    }
}

// ---------- Stan początkowy ----------

public sealed record StanPoczatkowyDto(
    int Rok, string Status, WartosciStanuPoczatkowego Wartosci, int LiczbaKorekt, string? OstatniaKorektaPowod) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-stan-poczatkowy";

    string Security.IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static StanPoczatkowyDto Z(StanPoczatkowy s) => new(s.Rok, s.Status.ToString(), s.Wartosci, s.LiczbaKorekt, s.OstatniaKorektaPowod);
}

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record PobierzStanPoczatkowy(int? Rok) : IQuery<StanPoczatkowyDto>, ITenantScoped;

internal sealed class PobierzStanPoczatkowyHandler(IStanPoczatkowyRepository stany) : IRequestHandler<PobierzStanPoczatkowy, Result<StanPoczatkowyDto>>
{
    public async Task<Result<StanPoczatkowyDto>> Handle(PobierzStanPoczatkowy request, CancellationToken cancellationToken)
    {
        var stan = request.Rok is { } rok
            ? await stany.GetAsync(rok, cancellationToken).ConfigureAwait(false)
            : (await stany.ListAsync(cancellationToken).ConfigureAwait(false)).MaxBy(s => s.Rok);
        return stan is null ? Error.NotFound("firma.stan_brak", "Brak stanu początkowego.") : StanPoczatkowyDto.Z(stan);
    }
}

[RequiresPermission("firma.stan-poczatkowy")]
public sealed record ZapiszStanPoczatkowy(int Rok, WartosciStanuPoczatkowego Wartosci) : ICommand<StanPoczatkowyDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-stan-poczatkowy";

    string Security.IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class ZapiszStanPoczatkowyValidator : AbstractValidator<ZapiszStanPoczatkowy>
{
    public ZapiszStanPoczatkowyValidator()
    {
        RuleFor(x => x.Wartosci).NotNull();
        RuleFor(x => x.Wartosci.Straty).NotNull().When(x => x.Wartosci is not null);
    }
}

internal sealed class ZapiszStanPoczatkowyHandler(IStanPoczatkowyRepository stany, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<ZapiszStanPoczatkowy, Result<StanPoczatkowyDto>>
{
    public async Task<Result<StanPoczatkowyDto>> Handle(ZapiszStanPoczatkowy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var stan = await stany.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        if (stan is null)
        {
            var nowy = StanPoczatkowy.Utworz(new StanPoczatkowyId(ids.NewId()), tenantId, request.Rok, request.Wartosci);
            if (nowy.IsFailure)
            {
                return nowy.Error;
            }

            stany.Add(nowy.Value);
            return StanPoczatkowyDto.Z(nowy.Value);
        }

        var wynik = stan.Zapisz(request.Wartosci);
        return wynik.IsFailure ? wynik.Error : StanPoczatkowyDto.Z(stan);
    }
}

[RequiresPermission("firma.stan-poczatkowy")]
public sealed record ZatwierdzStanPoczatkowy(int Rok) : ICommand<StanPoczatkowyDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-stan-poczatkowy";

    string Security.IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class ZatwierdzStanPoczatkowyHandler(IStanPoczatkowyRepository stany) : IRequestHandler<ZatwierdzStanPoczatkowy, Result<StanPoczatkowyDto>>
{
    public async Task<Result<StanPoczatkowyDto>> Handle(ZatwierdzStanPoczatkowy request, CancellationToken cancellationToken)
    {
        var stan = await stany.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        if (stan is null)
        {
            return Error.NotFound("firma.stan_brak", "Brak stanu początkowego.");
        }

        var wynik = stan.Zatwierdz();
        return wynik.IsFailure ? wynik.Error : StanPoczatkowyDto.Z(stan);
    }
}

[RequiresPermission("firma.stan-poczatkowy")]
public sealed record KorygujStanPoczatkowy(int Rok, WartosciStanuPoczatkowego Wartosci, string? Powod)
    : ICommand<StanPoczatkowyDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-stan-poczatkowy";

    string Security.IAuditSubject.ResourceId => Rok.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class KorygujStanPoczatkowyHandler(IStanPoczatkowyRepository stany) : IRequestHandler<KorygujStanPoczatkowy, Result<StanPoczatkowyDto>>
{
    public async Task<Result<StanPoczatkowyDto>> Handle(KorygujStanPoczatkowy request, CancellationToken cancellationToken)
    {
        var stan = await stany.GetAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        if (stan is null)
        {
            return Error.NotFound("firma.stan_brak", "Brak stanu początkowego.");
        }

        var wynik = stan.Koryguj(request.Wartosci, request.Powod);
        return wynik.IsFailure ? wynik.Error : StanPoczatkowyDto.Z(stan);
    }
}
