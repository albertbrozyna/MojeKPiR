using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Demo;

public enum DemoSeedStatus
{
    Created,
    AlreadySeeded,
    Refused,
    Failed,
}

/// <summary>Wynik wgrania demo; <see cref="OwnerPassword"/> jest ustawione tylko przy <see cref="DemoSeedStatus.Created"/> (jednorazowo).</summary>
public sealed record DemoSeedResult(DemoSeedStatus Status, string Message, string? OwnerEmail = null, string? OwnerPassword = null, Guid? TenantId = null);

/// <summary>
/// Orkiestrator trybu demo (ADR-054): odmawia w produkcji (bez jawnej zgody) i przy istnieniu danych rzeczywistych, jest idempotentny
/// (znacznik po udanym wgraniu), tworzy fikcyjną firmę przez publiczne API i woła dostawców <see cref="IDemoDataContributor"/>.
/// </summary>
public sealed class DemoSeeder(
    IOptions<DemoOptions> options,
    IDemoEnvironment environment,
    IDemoStateStore state,
    IIdentityGateway identity,
    IDemoApiFactory apiFactory,
    IEnumerable<IDemoDataContributor> contributors)
{
    /// <summary>Wgrywa dane demo; <paramref name="clientFactory"/> daje klienta HTTP do tej instancji API (adres bazowy lub host testowy).</summary>
    public async Task<DemoSeedResult> RunAsync(Func<HttpClient> clientFactory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clientFactory);
        var o = options.Value;
        if (environment.IsProduction && !o.AllowInProduction)
        {
            return new(DemoSeedStatus.Refused, "Tryb demo jest zablokowany w środowisku Production (wymaga jawnego Demo:AllowInProduction=true).");
        }

        var inspection = await state.InspectAsync(o.OwnerEmail, cancellationToken).ConfigureAwait(false);
        if (inspection.DemoMarked)
        {
            return new(DemoSeedStatus.AlreadySeeded, "Dane demo już istnieją — nic nie zmieniono.", o.OwnerEmail);
        }

        if (inspection.ForeignUsers > 0)
        {
            return new(DemoSeedStatus.Refused, $"W bazie są konta użytkowników spoza demo ({inspection.ForeignUsers}) — odmowa, aby nie mieszać danych demo z rzeczywistymi.");
        }

        if (inspection.DemoUserExists)
        {
            return new(DemoSeedStatus.Refused, "Poprzednie wgranie demo nie zostało dokończone — wyczyść bazę (docker compose down -v) i uruchom ponownie.");
        }

        var password = string.IsNullOrWhiteSpace(o.OwnerPassword) ? NewPassword() : o.OwnerPassword;
        try
        {
            var registration = await identity.RegisterAsync(o.OwnerEmail, password, cancellationToken).ConfigureAwait(false);
            if (registration.Outcome != RegisterOutcome.Created || registration.ConfirmationToken is null)
            {
                return new(DemoSeedStatus.Failed, "Nie udało się utworzyć konta właściciela demo.");
            }

            var confirmed = await identity.ConfirmEmailAsync(o.OwnerEmail, registration.ConfirmationToken, cancellationToken).ConfigureAwait(false);
            if (confirmed.IsFailure)
            {
                return new(DemoSeedStatus.Failed, "Nie udało się potwierdzić konta właściciela demo.");
            }

            using var client = clientFactory();
            var (api, tenantId) = await apiFactory.OpenAsync(client, o.OwnerEmail, password, o.TenantName, cancellationToken).ConfigureAwait(false);
            var context = new DemoContext(api, tenantId, o.Seed);
            foreach (var contributor in contributors.OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal))
            {
                await contributor.ContributeAsync(context, cancellationToken).ConfigureAwait(false);
            }

            await state.MarkSeededAsync(o.OwnerEmail, cancellationToken).ConfigureAwait(false);
            return new(DemoSeedStatus.Created, "Dane demo utworzone.", o.OwnerEmail, password, context.TenantId);
        }
        catch (DemoSeedException ex)
        {
            return new(DemoSeedStatus.Failed, ex.Message);
        }
    }

    private static string NewPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', 'x').Replace('/', 'y') + "-Aa1";
}
