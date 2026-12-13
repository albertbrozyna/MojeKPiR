using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Agent;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Agent;

/// <summary>Fasada przepływu agenta wołana przez endpointy: pilnuje flagi, limitów i kolejności faz (tura bez transakcji → krótkie komendy stanu).</summary>
public interface IAgentService
{
    Task<Result<AgentStatusDto>> StatusAsync(CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> UtworzAsync(string? tytul, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<SesjaAgentaPodsumowanieDto>>> ListaAsync(int limit, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> PobierzAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> WyslijAsync(Guid id, string tekst, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> EdytujKrokAsync(Guid id, string planHash, int n, JsonElement argumenty, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> ZatwierdzAsync(Guid id, string planHash, IReadOnlyList<int> kroki, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> WykonajAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> PotwierdzAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> OdrzucAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<SesjaAgentaDto>> AnulujAsync(Guid id, CancellationToken cancellationToken);

    Task<Result> UsunAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Limit wiadomości do agenta na użytkownika (okno przesuwne, w pamięci procesu).</summary>
internal sealed class AgentRateLimiter(TimeProvider time, IOptions<AgentOptions> options)
{
    private readonly ConcurrentDictionary<Guid, Queue<DateTimeOffset>> _hits = new();

    public bool TryAcquire(Guid user, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        var limit = options.Value.RateLimitPerMinute;
        if (limit <= 0)
        {
            return true;
        }

        var now = time.GetUtcNow();
        var queue = _hits.GetOrAdd(user, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= TimeSpan.FromMinutes(1))
            {
                queue.Dequeue();
            }

            if (queue.Count >= limit)
            {
                retryAfter = TimeSpan.FromMinutes(1) - (now - queue.Peek());
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}

internal sealed partial class AgentService(
    IDispatcher dispatcher, IOptions<AgentOptions> options, ICurrentUser user, AgentSessionAccess access, AgentSessionCodec codec, AgentTurnRunner runner,
    AgentExecutor executor, AgentRateLimiter limiter, IBusinessCalendar calendar, AgentCallContext callContext, ILogger<AgentService> logger) : IAgentService
{
    public Task<Result<AgentStatusDto>> StatusAsync(CancellationToken cancellationToken) => dispatcher.Send(new PobierzStatusAgenta(), cancellationToken);

    internal static AgentStatusDto BuildStatus(AgentOptions o)
    {
        var anthropic = string.Equals(o.Provider, "Anthropic", StringComparison.OrdinalIgnoreCase);
        return new AgentStatusDto(
            o.Enabled, o.Enabled ? o.Provider : null, o.Enabled ? (anthropic ? o.Anthropic.Model : o.Ollama.Model) : null, o.Enabled && anthropic, o.MaxPlanSteps, o.MaxMessageChars);
    }

    private Error? Gate() => options.Value.Enabled ? null : AgentSupport.Wylaczony;

    public async Task<Result<SesjaAgentaDto>> UtworzAsync(string? tytul, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new UtworzSesjeAgenta(tytul), cancellationToken).ConfigureAwait(false);

    public async Task<Result<IReadOnlyList<SesjaAgentaPodsumowanieDto>>> ListaAsync(int limit, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new ListaSesjiAgenta(limit), cancellationToken).ConfigureAwait(false);

    public async Task<Result<SesjaAgentaDto>> PobierzAsync(Guid id, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new PobierzSesjeAgenta(id), cancellationToken).ConfigureAwait(false);

    public async Task<Result<SesjaAgentaDto>> WyslijAsync(Guid id, string tekst, CancellationToken cancellationToken)
    {
        if (Gate() is { } g)
        {
            return g;
        }

        if (string.IsNullOrWhiteSpace(tekst) || tekst.Length > options.Value.MaxMessageChars)
        {
            return Error.Validation("agent.wiadomosc", $"Wiadomość: 1–{options.Value.MaxMessageChars} znaków.");
        }

        var widok = await dispatcher.Send(new PobierzSesjeAgenta(id), cancellationToken).ConfigureAwait(false);
        if (widok.IsFailure)
        {
            return widok.Error;
        }

        if (widok.Value.Status is not (nameof(StatusSesjiAgenta.Rozmowa) or nameof(StatusSesjiAgenta.PlanGotowy) or nameof(StatusSesjiAgenta.Zatwierdzona)))
        {
            return Error.Conflict("agent.zly_stan", "W tym stanie sesji nie można pisać do agenta (potwierdź lub odrzuć zmiany albo zacznij nową sesję).");
        }

        if (user.UserId is not { } u)
        {
            return AgentSupport.BrakUzytkownika;
        }

        if (!limiter.TryAcquire(u.Value, out var retry))
        {
            return Error.BusinessRule("agent.limit_zapytan", $"Zbyt wiele wiadomości do agenta. Spróbuj za {Math.Ceiling(retry.TotalSeconds):0} s.");
        }

        var sesja = (await access.GetAsync(id, cancellationToken).ConfigureAwait(false)).Value;
        var transkrypt = await codec.ReadTranscriptAsync(sesja, cancellationToken).ConfigureAwait(false);
        var plan = await codec.ReadPlanAsync(sesja, cancellationToken).ConfigureAwait(false);
        callContext.SessionId = id;

        // Tura modelu NIE trzyma transakcji bazy: czytamy stan, wołamy model i narzędzia odczytu, potem zapisujemy jedną krótką komendą.
        var tura = await runner.RunAsync(transkrypt, tekst.Trim(), plan, calendar.Today(), cancellationToken).ConfigureAwait(false);
        return await dispatcher.Send(new ZapiszTureAgenta(id, sesja.ZmienionoO, tekst.Trim(), tura.Odpowiedz, tura.Narzedzia, tura.Plan), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SesjaAgentaDto>> EdytujKrokAsync(Guid id, string planHash, int n, JsonElement argumenty, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new EdytujKrokPlanuAgenta(id, planHash, n, argumenty), cancellationToken).ConfigureAwait(false);

    public async Task<Result<SesjaAgentaDto>> ZatwierdzAsync(Guid id, string planHash, IReadOnlyList<int> kroki, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new ZatwierdzPlanAgenta(id, planHash, kroki), cancellationToken).ConfigureAwait(false);

    public async Task<Result<SesjaAgentaDto>> WykonajAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Gate() is { } g)
        {
            return g;
        }

        var widok = await dispatcher.Send(new PobierzSesjeAgenta(id), cancellationToken).ConfigureAwait(false);
        if (widok.IsFailure)
        {
            return widok.Error;
        }

        if (widok.Value.Status != nameof(StatusSesjiAgenta.Zatwierdzona))
        {
            return Error.Conflict("agent.zly_stan", "Wykonanie wymaga zatwierdzonego planu.");
        }

        var sesja = (await access.GetAsync(id, cancellationToken).ConfigureAwait(false)).Value;
        var zaufany = await access.TrustedPlanAsync(sesja, cancellationToken).ConfigureAwait(false);
        if (zaufany.IsFailure)
        {
            return zaufany.Error;
        }

        var start = await dispatcher.Send(new RozpocznijWykonanieAgenta(id), cancellationToken).ConfigureAwait(false);
        if (start.IsFailure)
        {
            return start.Error;
        }

        callContext.SessionId = id;
        var plan = zaufany.Value;
        try
        {
            plan = await executor.ExecuteAsync(id, plan, sesja.PlanHash!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogExecutionFailure(exception.GetType().Name, id);
        }

        return await dispatcher.Send(new ZakonczWykonanieAgenta(id, plan), CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<Result<SesjaAgentaDto>> PotwierdzAsync(Guid id, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new PotwierdzSesjeAgenta(id), cancellationToken).ConfigureAwait(false);

    public async Task<Result<SesjaAgentaDto>> OdrzucAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Gate() is { } g)
        {
            return g;
        }

        var widok = await dispatcher.Send(new PobierzSesjeAgenta(id), cancellationToken).ConfigureAwait(false);
        if (widok.IsFailure)
        {
            return widok.Error;
        }

        if (widok.Value.Status != nameof(StatusSesjiAgenta.OczekujePotwierdzenia))
        {
            return Error.Conflict("agent.zly_stan", "Odrzucić można tylko wykonane, niepotwierdzone zmiany.");
        }

        var sesja = (await access.GetAsync(id, cancellationToken).ConfigureAwait(false)).Value;
        var zaufany = await access.TrustedPlanAsync(sesja, cancellationToken).ConfigureAwait(false);
        if (zaufany.IsFailure)
        {
            return zaufany.Error;
        }

        var start = await dispatcher.Send(new RozpocznijCofanieAgenta(id), cancellationToken).ConfigureAwait(false);
        if (start.IsFailure)
        {
            return start.Error;
        }

        callContext.SessionId = id;
        var plan = zaufany.Value;
        try
        {
            plan = await executor.CompensateAsync(id, plan, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogExecutionFailure(exception.GetType().Name, id);
            plan.RaportCofniecia = (plan.RaportCofniecia is null ? string.Empty : plan.RaportCofniecia + "\n") + "Cofanie przerwane błędem — sprawdź stan ręcznie.";
        }

        return await dispatcher.Send(new ZakonczCofanieAgenta(id, plan), CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<Result<SesjaAgentaDto>> AnulujAsync(Guid id, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new AnulujSesjeAgenta(id), cancellationToken).ConfigureAwait(false);

    public async Task<Result> UsunAsync(Guid id, CancellationToken cancellationToken) =>
        Gate() is { } g ? g : await dispatcher.Send(new UsunSesjeAgenta(id), cancellationToken).ConfigureAwait(false);

    [LoggerMessage(Level = LogLevel.Error, Message = "Agent: wykonanie/cofanie przerwane wyjątkiem {ExceptionType} (sesja {SessionId}).")]
    private partial void LogExecutionFailure(string exceptionType, Guid sessionId);
}
