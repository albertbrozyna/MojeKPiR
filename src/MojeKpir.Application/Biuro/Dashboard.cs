using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Wyciagi;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record MetrykiKlientaDto(
    int? TerminyWKrotce, DateOnly? NajblizszyTermin, string? NajblizszyTerminTytul, DateTimeOffset? OstatniImportO, int? NieprzeczytanePowiadomienia);

public sealed record KlientBiuraDto(Guid PowiazanieId, Guid TenantId, string? Nazwa, bool MaDostep, IReadOnlyList<string> Role, MetrykiKlientaDto? Metryki);

/// <summary>
/// Zbiera metryki klienta z istniejących modułów — OSOBNO per firma, w nowym zakresie DI z kontekstem tego tenanta (RLS i uprawnienia
/// wynikające z macierzy działają jak dla zwykłego żądania); żadnych zapytań łączących firmy.
/// </summary>
internal sealed class BiuroDashboardCollector(IServiceScopeFactory scopes, TimeProvider time)
{
    public const int OknoDni = 14;

    public async Task<MetrykiKlientaDto> ZbierzAsync(TenantId tenant, UserId user, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, user);
        sp.GetRequiredService<IOfficeAccessContext>().SuppressReadAudit();
        var dispatcher = sp.GetRequiredService<IDispatcher>();
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

        var terminy = await dispatcher.Send(new PodgladKalendarza(today, today.AddDays(OknoDni)), cancellationToken).ConfigureAwait(false);
        var importy = await dispatcher.Send(new ListaImportowWyciagow(null, 1, null), cancellationToken).ConfigureAwait(false);
        var powiadomienia = await dispatcher.Send(new LiczbaNieprzeczytanychPowiadomien(), cancellationToken).ConfigureAwait(false);

        var najblizszy = terminy.IsSuccess ? terminy.Value.OrderBy(t => t.Data).FirstOrDefault() : null;
        return new MetrykiKlientaDto(
            terminy.IsSuccess ? terminy.Value.Count : null,
            najblizszy?.Data,
            najblizszy?.Tytul,
            importy is { IsSuccess: true } ? importy.Value.Items.Count > 0 ? importy.Value.Items[0].ZaimportowanoO : null : null,
            powiadomienia.IsSuccess ? powiadomienia.Value : null);
    }
}

/// <summary>Widok zbiorczy biura: aktywni klienci z metrykami (tylko dla firm, do których operator ma dostęp z macierzy); metryki liczone per firma.</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciOdczyt)]
public sealed record KlienciBiura(Guid BiuroId) : IQuery<IReadOnlyList<KlientBiuraDto>>, IBiuroScoped;

internal sealed class KlienciBiuraHandler(
    IBiuroCaller caller, IPowiazanieRepository links, IDostepKlientaRepository grants, BiuroDashboardCollector collector, IAuditLog audit)
    : IRequestHandler<KlienciBiura, Result<IReadOnlyList<KlientBiuraDto>>>
{
    public const int MaksKlientow = 200;

    public async Task<Result<IReadOnlyList<KlientBiuraDto>>> Handle(KlienciBiura request, CancellationToken cancellationToken)
    {
        var member = caller.Member!;
        var biuro = new BiuroId(request.BiuroId);
        var active = (await links.ListByBiuroAsync(biuro, cancellationToken).ConfigureAwait(false)).Where(p => p.JestAktywne).Take(MaksKlientow).ToList();
        var all = await grants.ListByBiuroAsync(biuro, cancellationToken).ConfigureAwait(false);

        var result = new List<KlientBiuraDto>();
        foreach (var p in active)
        {
            var roleIds = MacierzDostepu.RoleOperatora(member, p, all);
            if (roleIds.Count == 0)
            {
                result.Add(new KlientBiuraDto(p.Id.Value, p.TenantId.Value, p.KlientNazwa, false, [], null));
                continue;
            }

            var metryki = await collector.ZbierzAsync(p.TenantId, member.UserId, cancellationToken).ConfigureAwait(false);
            await audit.AppendIndependentAsync(
                new AuditRecord(AuditActorType.OfficeOperator, member.UserId.Value, nameof(KlienciBiura), "firma", p.TenantId.Value.ToString(), AuditOutcome.Success, null, null, null, biuro.Value),
                p.TenantId, member.UserId.Value, cancellationToken).ConfigureAwait(false);
            result.Add(new KlientBiuraDto(
                p.Id.Value, p.TenantId.Value, p.KlientNazwa, true,
                [.. p.DozwoloneRole.Where(r => roleIds.Contains(r.RolaId)).Select(r => r.Nazwa)], metryki));
        }

        return Result<IReadOnlyList<KlientBiuraDto>>.Success(result);
    }
}

/// <summary>Audyt odczytów wykonanych przez operatora biura w firmie klienta (komendy audytuje <c>AuditBehavior</c>); wpis w łańcuchu firmy z aktorem OfficeOperator.</summary>
[PipelineOrder(790)]
public sealed class OfficeReadAuditBehavior<TRequest, TResponse>(IOfficeAccessContext office, IAuditLog audit, ITenantContext tenant)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Applies = !typeof(IBaseCommand).IsAssignableFrom(typeof(TRequest)) && typeof(ITenantScoped).IsAssignableFrom(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var response = await next().ConfigureAwait(false);
        if (Applies && office is { Active: true, ReadAuditSuppressed: false, OfficeId: { } officeId, OperatorId: { } operatorId } && response is IOperationResult { IsSuccess: true })
        {
            var (type, id) = AuditHelpersAccess.Subject(request!);
            await audit.AppendIndependentAsync(
                new AuditRecord(AuditActorType.OfficeOperator, operatorId, "Odczyt:" + typeof(TRequest).Name, type, id, AuditOutcome.Success, null, null, null, officeId),
                tenant.Current, operatorId, cancellationToken).ConfigureAwait(false);
        }

        return response;
    }
}

internal static class AuditHelpersAccess
{
    public static (string? Type, string? Id) Subject(object request) => request is IAuditSubject s ? (s.ResourceType, s.ResourceId) : (null, null);
}
