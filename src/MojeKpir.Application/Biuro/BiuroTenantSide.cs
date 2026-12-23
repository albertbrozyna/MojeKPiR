using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

/// <summary>Uprawnienia po stronie FIRMY klienta (zgoda, odwołanie, dziennik dostępu biura, zaproszenia klientów). Wyłącznie dla właściciela — nigdy nie trafiają do dostępu pochodnego biura.</summary>
internal sealed class BiuroPermissionProvider : IPermissionProvider
{
    public string Modul => "Biuro";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("dostep-biura", "odczyt", "Podgląd powiązań z biurem rachunkowym i dziennika dostępu biura", PermissionTags.TylkoWlasciciel),
        new("dostep-biura", "zarzadzaj", "Zgoda na dostęp biura, ustalanie sufitu ról i odwoływanie dostępu biura", PermissionTags.TylkoWlasciciel),
        new("klienci-firmy", "zapros", "Zapraszanie użytkowników-klientów (rola Klient) do firmy", PermissionTags.TylkoWlasciciel),
    ];
}

/// <summary>Rola „Klient” (osoba zewnętrzna zaproszona do firmy): wyłącznie odczyt wybranych zasobów — dokumenty, kontrahenci, raporty, załączniki, kalendarz.</summary>
internal sealed class KlientTemplate : IRoleTemplate
{
    private static readonly HashSet<string> Zasoby = ["dokumenty", "faktury", "zakupy", "kontrahenci", "raporty", "zalaczniki", "kalendarz", "powiadomienia"];

    public string Kod => BiuroRoles.Klient;

    public string Nazwa => "Klient";

    public string Opis => "Ograniczony wgląd (tylko odczyt dokumentów, kontrahentów, raportów, załączników i kalendarza) dla osoby zewnętrznej.";

    public IReadOnlyCollection<string> Select(PermissionCatalog catalog) =>
        catalog.All.Where(d => d.IsRead && !d.Tags.HasFlag(PermissionTags.TylkoWlasciciel) && Zasoby.Contains(d.Zasob)).Select(d => d.Kod).ToList();
}

/// <summary>Szablon e-maila z zaproszeniem operatora do biura.</summary>
internal sealed class BiuroInvitationTemplate : IEmailTemplate
{
    public const string Name_ = "biuro-invitation";

    public string Name => Name_;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — zaproszenie do biura rachunkowego",
        $"Zaproszono Cię do biura {data}. Zaloguj się na konto z tym adresem e-mail (wymagane uwierzytelnianie dwuskładnikowe) i zaakceptuj zaproszenie:\n{publicBaseUrl.TrimEnd('/')}/biuro/accept-invitation?token={System.Net.WebUtility.UrlEncode(token ?? string.Empty)}\n\nJeśli to nie Ty, zignoruj tę wiadomość.");
}

/// <summary>Biuro: operator biura musi uwierzytelnić się z MFA, a rola biura jest rozstrzygana z członkostwa (RLS) — brak członkostwa to 404, nie 403.</summary>
[PipelineOrder(205)]
public sealed class BiuroAuthorizationBehavior<TRequest, TResponse>(
    ICurrentUser user, IServiceProvider services)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Scoped = typeof(IBiuroScoped).IsAssignableFrom(typeof(TRequest));

    private static readonly string? Required = typeof(TRequest).GetCustomAttributes(typeof(RequiresOfficePermissionAttribute), false)
        .Cast<RequiresOfficePermissionAttribute>().FirstOrDefault()?.Code;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!Scoped)
        {
            return await next().ConfigureAwait(false);
        }

        if (user.UserId is not { } userId)
        {
            return TResponse.Failure(Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie."));
        }

        var members = services.GetRequiredService<ICzlonekBiuraRepository>();
        var caller = services.GetRequiredService<IBiuroCaller>();
        var options = services.GetRequiredService<IOptions<SecurityOptions>>();
        var member = await members.GetAsync(new Domain.Biuro.BiuroId(((IBiuroScoped)request).BiuroId), userId, cancellationToken).ConfigureAwait(false);
        if (member is not { JestAktywny: true })
        {
            return TResponse.Failure(BiuroErrors.NieZnaleziono);
        }

        if (options.Value.RequireMfaForPrivilegedRoles && !user.IsApiKey && !user.AuthenticationMethods.Contains("mfa"))
        {
            return TResponse.Failure(Error.Forbidden("mfa_wymagane", "Operator biura musi uwierzytelnić się z uwierzytelnianiem dwuskładnikowym."));
        }

        if (Required is null || !BiuroUprawnienia.Dla(member.Rola).Contains(Required))
        {
            return TResponse.Failure(Error.Forbidden("auth.brak_uprawnienia", "Brak uprawnienia do wykonania operacji."));
        }

        caller.Set(member);
        return await next().ConfigureAwait(false);
    }
}

public static class BiuroErrors
{
    public static readonly Error NieZnaleziono = Error.NotFound("biuro.nie_znaleziono", "Nie znaleziono biura.");

    public static readonly Error KlientNieZnaleziony = Error.NotFound("biuro.klient_nie_znaleziony", "Nie znaleziono powiązania z klientem.");

    public static readonly Error GrupaNieZnaleziona = Error.NotFound("biuro.grupa_nie_znaleziona", "Nie znaleziono grupy.");

    public static readonly Error CzlonekNieZnaleziony = Error.NotFound("biuro.czlonek_nie_znaleziony", "Nie znaleziono operatora.");

    public static readonly Error Eskalacja = Error.Forbidden("biuro.eskalacja", "Nie możesz nadać ani zmienić roli równej lub wyższej niż własna.");

    public static readonly Error OstatniWlasciciel = Error.BusinessRule("biuro.ostatni_wlasciciel", "Biuro musi mieć co najmniej jednego aktywnego właściciela.");
}

public static class BiuroDependencyInjection
{
    /// <summary>Moduł Biuro (ADR-063): zachowania potoku, kontekst dostępu biura, szablon e-mail. Providery uprawnień i szablony ról są skanowane wspólnie z rdzeniem.</summary>
    public static IServiceCollection AddBiuroApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IBiuroCaller, BiuroCaller>();
        services.AddScoped<IOfficeAccessContext, OfficeAccessContext>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(BiuroAuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(OfficeReadAuditBehavior<,>));
        services.AddScoped<BiuroDashboardCollector>();
        return services;
    }
}
