using MojeKpir.Application.Agent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Agent;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Agent;

internal static class AgentSupport
{
    public const string Uprawnienie = "agent.uzywaj";
    public const int MaksWiadomosciWTranskrypcie = 200;

    public static readonly Error NieIstnieje = Error.NotFound("agent.sesja_nie_istnieje", "Sesja agenta nie istnieje.");

    public static readonly Error BrakUzytkownika = Error.Forbidden("agent.brak_uzytkownika", "Agent jest dostępny tylko dla zalogowanego użytkownika (nie dla klucza API).");

    public static readonly Error Wylaczony = Error.NotFound("agent.wylaczony", "Agent jest wyłączony (Agent:Enabled=false).");

    public static readonly Error PlanNaruszony = Error.Conflict("agent.plan_naruszony", "Plan nie przeszedł kontroli integralności — nie zostanie wykonany.");

    public static AgentTranscript Dopisz(this AgentTranscript t, string rola, string tekst, DateTimeOffset kiedy, IReadOnlyList<string>? narzedzia = null)
    {
        t.Wiadomosci.Add(new AgentMessage(rola, tekst, kiedy, narzedzia is { Count: > 0 } ? [.. narzedzia.Distinct()] : null));
        if (t.Wiadomosci.Count > MaksWiadomosciWTranskrypcie)
        {
            t.Wiadomosci.RemoveRange(0, t.Wiadomosci.Count - MaksWiadomosciWTranskrypcie);
        }

        return t;
    }

    /// <summary>Podsumowanie wykonania budowane deterministycznie przez serwer (nie przez model): dokładnie to, co zapisano, z pytaniem o potwierdzenie.</summary>
    public static string PodsumowanieWykonania(PlanAgenta plan)
    {
        var sb = new StringBuilder();
        var wykonane = plan.Kroki.Where(k => k.Status == KrokStatus.Wykonany).ToList();
        sb.Append(wykonane.Count == 0 ? "Nic nie zostało zapisane.\n" : "Zrobiłem:\n");
        foreach (var k in plan.Kroki)
        {
            var etykieta = k.Status switch
            {
                KrokStatus.Wykonany => "zrobione",
                KrokStatus.Blad => $"BŁĄD — {k.Blad}",
                KrokStatus.NieWykonano => "nie wykonano (wcześniejszy błąd)",
                KrokStatus.Pominiety => "pominięto (niezatwierdzone)",
                KrokStatus.Reczny => "do wykonania ręcznie",
                _ => k.Status.ToString(),
            };
            sb.AppendLine(CultureInfo.InvariantCulture, $"{k.N}. {k.Opis} — {etykieta}");
        }

        sb.Append(wykonane.Count == 0 ? "Plan można poprawić i zatwierdzić ponownie." : "Zmiany są zapisane dopiero po Twoim potwierdzeniu. Potwierdzasz? Jeśli odrzucisz, cofnę to, co się da.");
        return sb.ToString();
    }
}

/// <summary>Dostęp do sesji bieżącego użytkownika (cudza sesja = 404; izolację firm zapewnia dodatkowo RLS).</summary>
internal sealed class AgentSessionAccess(ISesjaAgentaRepository repo, ICurrentUser user, AgentSessionCodec codec)
{
    public async Task<Result<SesjaAgenta>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return AgentSupport.BrakUzytkownika;
        }

        return await repo.GetAsync(new SesjaAgentaId(id), u.Value, cancellationToken).ConfigureAwait(false) is { } s ? s : AgentSupport.NieIstnieje;
    }

    public async Task<SesjaAgentaDto> ViewAsync(SesjaAgenta s, CancellationToken cancellationToken) =>
        AgentMapping.Dto(s, await codec.ReadTranscriptAsync(s, cancellationToken).ConfigureAwait(false), await codec.ReadPlanAsync(s, cancellationToken).ConfigureAwait(false));

    /// <summary>Odczyt planu z kontrolą integralności: hash zawartości musi zgadzać się z zapisanym w wierszu.</summary>
    public async Task<Result<PlanAgenta>> TrustedPlanAsync(SesjaAgenta s, CancellationToken cancellationToken)
    {
        var plan = await codec.ReadPlanAsync(s, cancellationToken).ConfigureAwait(false);
        return plan is null || !string.Equals(plan.Hash(), s.PlanHash, StringComparison.Ordinal) ? AgentSupport.PlanNaruszony : plan;
    }
}

// ---------- Zapytania ----------

/// <summary>Stan funkcji dla UI (także przy wyłączonym agencie — wtedy <c>wlaczony=false</c>). Wymaga uprawnienia, jak reszta modułu.</summary>
[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record PobierzStatusAgenta : IQuery<AgentStatusDto>, ITenantScoped;

internal sealed class PobierzStatusAgentaHandler(IOptions<AgentOptions> options) : IRequestHandler<PobierzStatusAgenta, Result<AgentStatusDto>>
{
    public Task<Result<AgentStatusDto>> Handle(PobierzStatusAgenta request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<AgentStatusDto>>(AgentService.BuildStatus(options.Value));
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record ListaSesjiAgenta(int Limit = 50) : IQuery<IReadOnlyList<SesjaAgentaPodsumowanieDto>>, ITenantScoped;

public sealed class ListaSesjiAgentaValidator : AbstractValidator<ListaSesjiAgenta>
{
    public ListaSesjiAgentaValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 200);
}

internal sealed class ListaSesjiAgentaHandler(ISesjaAgentaRepository repo, ICurrentUser user) : IRequestHandler<ListaSesjiAgenta, Result<IReadOnlyList<SesjaAgentaPodsumowanieDto>>>
{
    public async Task<Result<IReadOnlyList<SesjaAgentaPodsumowanieDto>>> Handle(ListaSesjiAgenta request, CancellationToken cancellationToken) =>
        user.UserId is not { } u
            ? AgentSupport.BrakUzytkownika
            : (await repo.ListAsync(u.Value, request.Limit, cancellationToken).ConfigureAwait(false)).Select(AgentMapping.Podsumowanie).ToList();
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record PobierzSesjeAgenta(Guid Id) : IQuery<SesjaAgentaDto>, ITenantScoped;

internal sealed class PobierzSesjeAgentaHandler(AgentSessionAccess access) : IRequestHandler<PobierzSesjeAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(PobierzSesjeAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return s.IsFailure ? s.Error : await access.ViewAsync(s.Value, cancellationToken).ConfigureAwait(false);
    }
}

// ---------- Komendy ----------

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record UtworzSesjeAgenta(string? Tytul = null) : ICommand<SesjaAgentaDto>, ITenantScoped;

internal sealed class UtworzSesjeAgentaHandler(
    ISesjaAgentaRepository repo, ICurrentUser user, ITenantContext tenant, AgentSessionCodec codec, AgentSessionAccess access, IIdGenerator ids, TimeProvider time, IOptions<AgentOptions> options)
    : IRequestHandler<UtworzSesjeAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(UtworzSesjeAgenta request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return AgentSupport.BrakUzytkownika;
        }

        if (tenant.Current is not { } tenantId)
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        if (await repo.CountAsync(u.Value, cancellationToken).ConfigureAwait(false) >= options.Value.MaxSessionsPerUser)
        {
            return Error.BusinessRule("agent.limit_sesji", $"Najwyżej {options.Value.MaxSessionsPerUser} sesji agenta; usuń stare.");
        }

        var id = new SesjaAgentaId(ids.NewId());
        var teraz = time.GetUtcNow();
        var tytul = string.IsNullOrWhiteSpace(request.Tytul) ? $"Rozmowa {teraz:yyyy-MM-dd HH:mm}" : request.Tytul.Trim();
        var sesja = SesjaAgenta.Utworz(
            id, tenantId, u.Value, tytul.Length > ReguliSesjiAgenta.MaksTytul ? tytul[..ReguliSesjiAgenta.MaksTytul] : tytul,
            await codec.ProtectTranscriptAsync(new AgentTranscript(), tenantId, id.Value, cancellationToken).ConfigureAwait(false), teraz);
        if (sesja.IsFailure)
        {
            return sesja.Error;
        }

        repo.Add(sesja.Value);
        return await access.ViewAsync(sesja.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zapis tury rozmowy: dopisuje wiadomość użytkownika i odpowiedź agenta; ewentualny plan (nic nie jest jeszcze zapisane w danych firmy).</summary>
[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record ZapiszTureAgenta(Guid Id, DateTimeOffset OczekiwanaZmiana, string TekstUzytkownika, string OdpowiedzAgenta, IReadOnlyList<string> Narzedzia, PlanAgenta? Plan)
    : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZapiszTureAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, TimeProvider time)
    : IRequestHandler<ZapiszTureAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(ZapiszTureAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        if (sesja.ZmienionoO != request.OczekiwanaZmiana)
        {
            return Error.Conflict("agent.rownolegla_zmiana", "Sesja zmieniła się w międzyczasie (druga karta lub żądanie). Odśwież i spróbuj ponownie.");
        }

        var teraz = time.GetUtcNow();
        var transkrypt = (await codec.ReadTranscriptAsync(sesja, cancellationToken).ConfigureAwait(false))
            .Dopisz("user", request.TekstUzytkownika, teraz)
            .Dopisz("assistant", request.OdpowiedzAgenta, teraz, request.Narzedzia);
        string? plan = null;
        string? hash = null;
        if (request.Plan is { } nowy)
        {
            hash = nowy.Hash();
            plan = await codec.ProtectPlanAsync(nowy, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false);
        }

        var wynik = sesja.ZapiszTure(
            await codec.ProtectTranscriptAsync(transkrypt, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), plan, hash, teraz);
        return wynik.IsFailure ? wynik.Error : await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record EdytujKrokPlanuAgenta(Guid Id, string PlanHash, int N, JsonElement Argumenty) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class EdytujKrokPlanuAgentaValidator : AbstractValidator<EdytujKrokPlanuAgenta>
{
    public EdytujKrokPlanuAgentaValidator()
    {
        RuleFor(x => x.PlanHash).NotEmpty().MaximumLength(64);
        RuleFor(x => x.N).InclusiveBetween(1, 1000);
        RuleFor(x => x.Argumenty).Must(a => a.ValueKind == JsonValueKind.Object).WithMessage("Argumenty muszą być obiektem JSON.");
    }
}

internal sealed class EdytujKrokPlanuAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, AgentPlanValidator validator, TimeProvider time)
    : IRequestHandler<EdytujKrokPlanuAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(EdytujKrokPlanuAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        var zaufany = await access.TrustedPlanAsync(sesja, cancellationToken).ConfigureAwait(false);
        if (zaufany.IsFailure)
        {
            return zaufany.Error;
        }

        var plan = zaufany.Value;
        if (!string.Equals(sesja.PlanHash, request.PlanHash, StringComparison.Ordinal))
        {
            return Error.Conflict("agent.plan_zmieniony", "Plan zmienił się od chwili, gdy go widziałeś. Odśwież.");
        }

        if (plan.Kroki.FirstOrDefault(k => k.N == request.N) is not { Reczny: false } krok)
        {
            return Error.NotFound("agent.krok_nie_istnieje", "Krok nie istnieje albo jest do ręcznego wykonania.");
        }

        krok.Argumenty = JsonNode.Parse(request.Argumenty.GetRawText()) as JsonObject ?? [];
        var poprzednie = plan.Kroki.Where(k => k.N < krok.N).ToList();
        var ponownie = validator.Revalidate(krok, poprzednie);
        if (ponownie.IsFailure)
        {
            return ponownie.Error;
        }

        plan.Kroki[plan.Kroki.IndexOf(krok)] = ponownie.Value;
        foreach (var k in plan.Kroki.Where(k => !k.Reczny))
        {
            k.Zatwierdzony = false;
            k.Status = KrokStatus.Zaplanowany;
        }

        var wynik = sesja.PodmienPlan(await codec.ProtectPlanAsync(plan, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), plan.Hash(), time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zatwierdzenie wybranych kroków (nic się jeszcze nie wykonuje). Niezatwierdzone kroki nigdy nie zostaną wykonane.</summary>
[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record ZatwierdzPlanAgenta(Guid Id, string PlanHash, IReadOnlyList<int> Kroki) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZatwierdzPlanAgentaValidator : AbstractValidator<ZatwierdzPlanAgenta>
{
    public ZatwierdzPlanAgentaValidator()
    {
        RuleFor(x => x.PlanHash).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Kroki).NotNull().Must(k => k.Count is >= 1 and <= 100).WithMessage("Zatwierdź od 1 do 100 kroków.");
    }
}

internal sealed class ZatwierdzPlanAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, AgentPlanValidator validator, TimeProvider time)
    : IRequestHandler<ZatwierdzPlanAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(ZatwierdzPlanAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        var zaufany = await access.TrustedPlanAsync(sesja, cancellationToken).ConfigureAwait(false);
        if (zaufany.IsFailure)
        {
            return zaufany.Error;
        }

        var plan = zaufany.Value;
        var wybrane = request.Kroki.ToHashSet();
        foreach (var n in wybrane)
        {
            if (plan.Kroki.FirstOrDefault(k => k.N == n) is not { } krok)
            {
                return Error.Validation("agent.krok_nie_istnieje", $"Krok {n} nie istnieje w planie.");
            }

            if (krok.Reczny)
            {
                return Error.Validation("agent.krok_reczny", $"Krok {n} jest do ręcznego wykonania — agent go nie wykona.");
            }

            var ponownie = validator.Revalidate(krok, plan.Kroki.Where(k => k.N < krok.N).ToList());
            if (ponownie.IsFailure)
            {
                return Error.Validation("agent.plan_krok", $"Krok {n}: {ponownie.Error.Message}");
            }

            foreach (var zaleznosc in AgentPlaceholders.Dependencies(krok.Argumenty))
            {
                if (!wybrane.Contains(zaleznosc))
                {
                    return Error.Validation("agent.zaleznosc", $"Krok {n} korzysta z wyniku kroku {zaleznosc} — zatwierdź też krok {zaleznosc}.");
                }
            }
        }

        foreach (var k in plan.Kroki.Where(k => !k.Reczny))
        {
            k.Zatwierdzony = wybrane.Contains(k.N);
            k.Status = k.Zatwierdzony ? KrokStatus.Zatwierdzony : KrokStatus.Pominiety;
        }

        var hash = plan.Hash();
        var wynik = sesja.Zatwierdz(request.PlanHash, await codec.ProtectPlanAsync(plan, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), hash, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record RozpocznijWykonanieAgenta(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class RozpocznijWykonanieAgentaHandler(AgentSessionAccess access, TimeProvider time) : IRequestHandler<RozpocznijWykonanieAgenta, Result>
{
    public async Task<Result> Handle(RozpocznijWykonanieAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return s.IsFailure ? s.Error : s.Value.RozpocznijWykonanie(time.GetUtcNow());
    }
}

/// <summary>Postęp po każdym kroku (osobna, krótka transakcja). Bez wpisu audytu — same wywołania REST kroków są audytowane z identyfikatorem sesji.</summary>
[RequiresPermission(AgentSupport.Uprawnienie)]
[NieAudytowane("Zapis postępu wykonania; skutki biznesowe audytuje każde wywołanie REST kroku (User-Agent z identyfikatorem sesji), a start/koniec wykonania mają własne wpisy.")]
public sealed record ZapiszPostepAgenta(Guid Id, PlanAgenta Plan) : ICommand, ITenantScoped;

internal sealed class ZapiszPostepAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, TimeProvider time) : IRequestHandler<ZapiszPostepAgenta, Result>
{
    public async Task<Result> Handle(ZapiszPostepAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return s.IsFailure
            ? s.Error
            : s.Value.ZapiszPostep(await codec.ProtectPlanAsync(request.Plan, s.Value.TenantId, s.Value.Id.Value, cancellationToken).ConfigureAwait(false), time.GetUtcNow());
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record ZakonczWykonanieAgenta(Guid Id, PlanAgenta Plan) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZakonczWykonanieAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, TimeProvider time) : IRequestHandler<ZakonczWykonanieAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(ZakonczWykonanieAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        var teraz = time.GetUtcNow();
        var cos = request.Plan.Kroki.Any(k => k.Status is KrokStatus.Wykonany or KrokStatus.Wykonywany);
        var wynik = sesja.ZakonczWykonanie(await codec.ProtectPlanAsync(request.Plan, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), cos, teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var transkrypt = (await codec.ReadTranscriptAsync(sesja, cancellationToken).ConfigureAwait(false)).Dopisz("assistant", AgentSupport.PodsumowanieWykonania(request.Plan), teraz);
        sesja.ZapiszTranskrypt(await codec.ProtectTranscriptAsync(transkrypt, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), teraz);
        return await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record PotwierdzSesjeAgenta(Guid Id) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PotwierdzSesjeAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, TimeProvider time) : IRequestHandler<PotwierdzSesjeAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(PotwierdzSesjeAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        var teraz = time.GetUtcNow();
        var wynik = sesja.Potwierdz(teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var transkrypt = (await codec.ReadTranscriptAsync(sesja, cancellationToken).ConfigureAwait(false)).Dopisz("assistant", "Potwierdzono — zmiany są zapisane.", teraz);
        sesja.ZapiszTranskrypt(await codec.ProtectTranscriptAsync(transkrypt, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), teraz);
        return await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record RozpocznijCofanieAgenta(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class RozpocznijCofanieAgentaHandler(AgentSessionAccess access, TimeProvider time) : IRequestHandler<RozpocznijCofanieAgenta, Result>
{
    public async Task<Result> Handle(RozpocznijCofanieAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return s.IsFailure ? s.Error : s.Value.RozpocznijCofanie(time.GetUtcNow());
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record ZakonczCofanieAgenta(Guid Id, PlanAgenta Plan) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZakonczCofanieAgentaHandler(AgentSessionAccess access, AgentSessionCodec codec, TimeProvider time) : IRequestHandler<ZakonczCofanieAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(ZakonczCofanieAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var sesja = s.Value;
        var teraz = time.GetUtcNow();
        var wynik = sesja.ZakonczCofanie(await codec.ProtectPlanAsync(request.Plan, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var transkrypt = (await codec.ReadTranscriptAsync(sesja, cancellationToken).ConfigureAwait(false))
            .Dopisz("assistant", "Odrzucono. Raport cofnięcia:\n" + request.Plan.RaportCofniecia, teraz);
        sesja.ZapiszTranskrypt(await codec.ProtectTranscriptAsync(transkrypt, sesja.TenantId, sesja.Id.Value, cancellationToken).ConfigureAwait(false), teraz);
        return await access.ViewAsync(sesja, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record AnulujSesjeAgenta(Guid Id) : ICommand<SesjaAgentaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AnulujSesjeAgentaHandler(AgentSessionAccess access, TimeProvider time) : IRequestHandler<AnulujSesjeAgenta, Result<SesjaAgentaDto>>
{
    public async Task<Result<SesjaAgentaDto>> Handle(AnulujSesjeAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var wynik = s.Value.Anuluj(time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await access.ViewAsync(s.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Usunięcie sesji (prywatność). Niedozwolone, gdy trwa wykonanie lub czeka decyzja o niepotwierdzonych zmianach.</summary>
[RequiresPermission(AgentSupport.Uprawnienie)]
public sealed record UsunSesjeAgenta(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSesjeAgentaHandler(AgentSessionAccess access, ISesjaAgentaRepository repo) : IRequestHandler<UsunSesjeAgenta, Result>
{
    public async Task<Result> Handle(UsunSesjeAgenta request, CancellationToken cancellationToken)
    {
        var s = await access.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (s.IsFailure)
        {
            return s.Error;
        }

        if (s.Value.Status is StatusSesjiAgenta.Wykonywanie or StatusSesjiAgenta.OczekujePotwierdzenia or StatusSesjiAgenta.Cofanie)
        {
            return Error.Conflict("agent.zly_stan", "Najpierw potwierdź lub odrzuć niepotwierdzone zmiany.");
        }

        repo.Remove(s.Value);
        return Result.Success();
    }
}
