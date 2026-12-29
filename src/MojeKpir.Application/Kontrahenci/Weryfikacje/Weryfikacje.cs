using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

/// <summary>Moduł weryfikacji kontrahentów (etap 04b, ADR-095): wykaz podatników VAT i VIES.</summary>
public sealed class WeryfikacjeModule : IModule
{
    public string Name => "Weryfikacje";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<BialaListaOptions>(configuration.GetSection(BialaListaOptions.Section));
        services.Configure<ViesOptions>(configuration.GetSection(ViesOptions.Section));
        services.AddScoped<OdpytywanieUslug>();
        services.AddScoped<SprawdzanieKontrahentow>();
        services.AddScoped<ZlecenieSprawdzenia>();
        services.AddScoped<OstrzezeniaKontrahenta>();
        services.AddScoped<ReweryfikacjaRachunkow>();
        services.AddScoped<Rozrachunki.IOstrzezeniePlatnosci, OstrzezenieRachunkuPlatnosci>();
    }
}

internal sealed class ReweryfikacjaRachunkowJob(IServiceScopeFactory scopes, IOptions<BialaListaOptions> options) : IRecurringJob
{
    public string Name => "weryfikacja-rachunkow";

    public string CronExpression => options.Value.CodzienneSprawdzanieCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ReweryfikacjaRachunkow>().RunOnceAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record WeryfikacjaDto(
    Guid Id, string Rodzaj, string Identyfikator, string? Rachunek, DateOnly NaDzien, string Wynik, string? KodStatusu, string? IdentyfikatorZapytania, string? CzasZrodla, string Zrodlo,
    DateTimeOffset? PobranoO, bool Nieaktualna, string? Powod, DateTimeOffset WykonanoO)
{
    internal static WeryfikacjaDto Z(WeryfikacjaKontrahenta w) => new(
        w.Id.Value, w.Rodzaj.ToString(), w.Identyfikator, w.RachunekMaskowany, w.NaDzien, w.Wynik.ToString(), w.KodStatusu, w.IdentyfikatorZapytania, w.CzasZrodla, w.Zrodlo.ToString(),
        w.PobranoO, w.Nieaktualna, w.Powod, w.WykonanoO);
}

// ---------- Komendy ----------

/// <summary>Status kontrahenta w wykazie podatników VAT na dany dzień (domyślnie dziś).</summary>
[RequiresPermission("kontrahenci.weryfikuj")]
public sealed record ZweryfikujKontrahentaBialaLista(Guid KontrahentId, DateOnly? Data = null) : ICommand<WeryfikacjaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => KontrahentId.ToString();
}

[RequiresPermission("kontrahenci.weryfikuj")]
public sealed record ZweryfikujVies(Guid KontrahentId) : ICommand<WeryfikacjaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent";

    string Security.IAuditSubject.ResourceId => KontrahentId.ToString();
}

/// <summary>Czy rachunek jest przypisany do kontrahenta w wykazie na dany dzień (domyślnie dziś).</summary>
[RequiresPermission("kontrahenci.weryfikuj")]
public sealed record ZweryfikujRachunek(Guid KontrahentId, Guid RachunekId, DateOnly? Data = null) : ICommand<WeryfikacjaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "kontrahent-rachunek";

    string Security.IAuditSubject.ResourceId => RachunekId.ToString();
}

/// <summary>Wspólna część zleceń: kontrahent, dzień i zamiana dowodu na odpowiedź.</summary>
internal sealed class ZlecenieSprawdzenia(IKontrahentRepository kontrahenci, SprawdzanieKontrahentow sprawdzanie)
{
    public async Task<Result<WeryfikacjaDto>> WykonajAsync(
        Guid kontrahentId, DateOnly? data, Func<Kontrahent, DateOnly, Task<Result<WeryfikacjaKontrahenta>>> sprawdz, CancellationToken ct)
    {
        if (await kontrahenci.GetAsync(new KontrahentId(kontrahentId), ct).ConfigureAwait(false) is not { } k)
        {
            return KontrahenciSupport.NieIstnieje;
        }

        var dzien = sprawdzanie.Dzien(data);
        if (dzien.IsFailure)
        {
            return dzien.Error;
        }

        var wynik = await sprawdz(k, dzien.Value).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : WeryfikacjaDto.Z(wynik.Value);
    }
}

internal sealed class ZweryfikujKontrahentaBialaListaHandler(ZlecenieSprawdzenia zlecenie, SprawdzanieKontrahentow sprawdzanie)
    : IRequestHandler<ZweryfikujKontrahentaBialaLista, Result<WeryfikacjaDto>>
{
    public Task<Result<WeryfikacjaDto>> Handle(ZweryfikujKontrahentaBialaLista request, CancellationToken cancellationToken) =>
        zlecenie.WykonajAsync(request.KontrahentId, request.Data, (k, dzien) => sprawdzanie.StatusAsync(k, dzien, cancellationToken), cancellationToken);
}

internal sealed class ZweryfikujViesHandler(ZlecenieSprawdzenia zlecenie, SprawdzanieKontrahentow sprawdzanie) : IRequestHandler<ZweryfikujVies, Result<WeryfikacjaDto>>
{
    public Task<Result<WeryfikacjaDto>> Handle(ZweryfikujVies request, CancellationToken cancellationToken) =>
        zlecenie.WykonajAsync(request.KontrahentId, null, (k, _) => sprawdzanie.ViesAsync(k, cancellationToken), cancellationToken);
}

internal sealed class ZweryfikujRachunekHandler(ZlecenieSprawdzenia zlecenie, IRachunekKontrahentaRepository rachunki, SprawdzanieKontrahentow sprawdzanie)
    : IRequestHandler<ZweryfikujRachunek, Result<WeryfikacjaDto>>
{
    public Task<Result<WeryfikacjaDto>> Handle(ZweryfikujRachunek request, CancellationToken cancellationToken) =>
        zlecenie.WykonajAsync(
            request.KontrahentId, request.Data,
            async (k, dzien) => (await rachunki.ListAsync(k.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.Id.Value == request.RachunekId) is { } r
                ? await sprawdzanie.RachunekAsync(k, r, dzien, cancellationToken).ConfigureAwait(false)
                : Error.NotFound("kontrahent.rachunek_nie_istnieje", "Rachunek nie istnieje."),
            cancellationToken);
}

// ---------- Zapytania ----------

/// <summary>Dowody sprawdzeń kontrahenta, od najnowszych.</summary>
[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record HistoriaWeryfikacji(Guid KontrahentId, int? Limit = null) : IQuery<IReadOnlyList<WeryfikacjaDto>>, ITenantScoped;

internal sealed class HistoriaWeryfikacjiHandler(IKontrahentRepository kontrahenci, IWeryfikacjaKontrahentaRepository weryfikacje) : IRequestHandler<HistoriaWeryfikacji, Result<IReadOnlyList<WeryfikacjaDto>>>
{
    public async Task<Result<IReadOnlyList<WeryfikacjaDto>>> Handle(HistoriaWeryfikacji request, CancellationToken cancellationToken)
    {
        var id = new KontrahentId(request.KontrahentId);
        return await kontrahenci.GetAsync(id, cancellationToken).ConfigureAwait(false) is null
            ? KontrahenciSupport.NieIstnieje
            : Result<IReadOnlyList<WeryfikacjaDto>>.Success(
                [.. (await weryfikacje.ListAsync(id, Math.Clamp(request.Limit ?? 20, 1, 200), cancellationToken).ConfigureAwait(false)).Select(WeryfikacjaDto.Z)]);
    }
}

/// <summary>Dane do podpowiedzi przy zakładaniu kontrahenta. <see cref="Adres"/> jest jednym wierszem, tak jak podaje go wykaz.</summary>
public sealed record PodmiotDto(string Nip, bool Znaleziony, string? Nazwa, string? Status, string? Regon, string? Adres, DateOnly NaDzien, bool Nieaktualne, string? IdentyfikatorZapytania);

/// <summary>Dane podmiotu z wykazu podatników VAT; niczego nie zapisuje w firmie.</summary>
[RequiresPermission("kontrahenci.weryfikuj")]
[BezWspolnegoPolaczenia]
public sealed record SprawdzPodmiot(string? Nip) : IQuery<PodmiotDto>, ITenantScoped;

public sealed class SprawdzPodmiotValidator : AbstractValidator<SprawdzPodmiot>
{
    public SprawdzPodmiotValidator() => RuleFor(x => x.Nip).Must(n => Nip.Create(n).IsSuccess).WithMessage("Podaj poprawny NIP.");
}

internal sealed class SprawdzPodmiotHandler(SprawdzanieKontrahentow sprawdzanie) : IRequestHandler<SprawdzPodmiot, Result<PodmiotDto>>
{
    public async Task<Result<PodmiotDto>> Handle(SprawdzPodmiot request, CancellationToken cancellationToken)
    {
        var nip = Nip.Create(request.Nip).Value.Value;
        var wynik = await sprawdzanie.PodmiotAsync(nip, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var (p, o) = (wynik.Value.Dane, wynik.Value);
        return new PodmiotDto(nip, p.Znaleziony, p.Nazwa, p.Status, p.Regon, p.Adres, o.Dzien, o.Nieaktualna, p.IdentyfikatorZapytania);
    }
}
