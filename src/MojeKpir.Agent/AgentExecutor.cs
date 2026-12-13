using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;

namespace MojeKpir.Agent;

/// <summary>
/// Wykonanie zatwierdzonych kroków (jako zalogowany użytkownik, przez publiczne REST API) oraz kompensacja po odrzuceniu (ADR-058).
/// Każdy krok: ponowna walidacja względem katalogu, zapamiętanie obrazu sprzed zmiany, wywołanie z Idempotency-Key, zapis postępu;
/// pierwszy błąd zatrzymuje wykonanie. Postęp jest zapisywany po każdym kroku w osobnej, krótkiej transakcji.
/// </summary>
internal sealed class AgentExecutor(
    IAgentToolbox toolbox, AgentPlanValidator validator, IDispatcher dispatcher, TimeProvider time, IOptions<AgentOptions> options)
{
    private const int MaxStoredResultChars = 16_000;

    public async Task<PlanAgenta> ExecuteAsync(Guid sessionId, PlanAgenta plan, string planHash, CancellationToken cancellationToken)
    {
        using var cts = Budget(cancellationToken);
        var failed = false;
        foreach (var krok in plan.Kroki.OrderBy(k => k.N))
        {
            if (krok.Reczny)
            {
                krok.Status = KrokStatus.Reczny;
                continue;
            }

            if (!krok.Zatwierdzony)
            {
                krok.Status = KrokStatus.Pominiety;
                continue;
            }

            if (failed)
            {
                krok.Status = KrokStatus.NieWykonano;
                continue;
            }

            failed = !await RunStepAsync(sessionId, plan, planHash, krok, cts.Token).ConfigureAwait(false);
            await SaveAsync(sessionId, plan).ConfigureAwait(false);
        }

        return plan;
    }

    private async Task<bool> RunStepAsync(Guid sessionId, PlanAgenta plan, string planHash, KrokPlanu krok, CancellationToken cancellationToken)
    {
        var revalidated = validator.Revalidate(krok, plan.Kroki.Where(k => k.N < krok.N).ToList());
        if (revalidated.IsFailure || toolbox.Find(krok.Narzedzie!) is not { Kind: AgentToolKind.Write } tool)
        {
            return Fail(krok, "Krok nie przeszedł ponownej walidacji względem katalogu narzędzi: " + (revalidated.IsFailure ? revalidated.Error.Message : "narzędzie niedostępne."));
        }

        var resolved = AgentPlaceholders.Resolve(krok.Argumenty ?? [], plan.Kroki);
        if (resolved.IsFailure)
        {
            return Fail(krok, resolved.Error.Message);
        }

        var compensator = validator.CompensatorFor(tool);
        krok.Status = KrokStatus.Wykonywany;
        krok.KluczIdempotencji = $"agent-{sessionId:N}-{planHash[..12]}-{krok.N.ToString(CultureInfo.InvariantCulture)}";
        if (compensator is not null)
        {
            try
            {
                krok.ObrazPrzed = await compensator.CaptureAsync(resolved.Value, toolbox, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException)
            {
                return Fail(krok, "Nie udało się zapamiętać stanu sprzed zmiany (krok nie został wykonany).");
            }

            if (krok.ObrazPrzed is null && compensator.WymagaObrazuPrzed)
            {
                return Fail(krok, "Nie udało się zapamiętać stanu sprzed zmiany (krok nie został wykonany).");
            }
        }

        await SaveAsync(sessionId, plan).ConfigureAwait(false);
        var result = await toolbox.InvokeAsync(tool.Name, resolved.Value, krok.KluczIdempotencji, cancellationToken).ConfigureAwait(false);
        krok.Http = result.Status;
        krok.ZakonczonoO = time.GetUtcNow();
        if (!result.IsSuccess)
        {
            return Fail(krok, $"HTTP {result.Status}: {Truncate(result.Text, 600)}");
        }

        krok.Status = KrokStatus.Wykonany;
        krok.Wynik = Truncate(result.Text, MaxStoredResultChars);
        JsonNode? response = null;
        try
        {
            response = string.IsNullOrWhiteSpace(result.Text) ? null : JsonNode.Parse(result.Text);
        }
        catch (JsonException)
        {
        }

        krok.Kompensacja = compensator?.Plan(resolved.Value, krok.ObrazPrzed, response);
        krok.Odwracalny = krok.Kompensacja is not null;
        return true;
    }

    public async Task<PlanAgenta> CompensateAsync(Guid sessionId, PlanAgenta plan, CancellationToken cancellationToken)
    {
        using var cts = Budget(cancellationToken);
        var raport = new StringBuilder();
        foreach (var krok in plan.Kroki.Where(k => k.Status is KrokStatus.Wykonany or KrokStatus.Wykonywany).OrderByDescending(k => k.N))
        {
            if (krok.Status == KrokStatus.Wykonywany)
            {
                krok.Status = KrokStatus.NieCofniety;
                krok.WynikCofniecia = "Wykonanie kroku zostało przerwane — stan niepewny, sprawdź ręcznie.";
                raport.AppendLine(CultureInfo.InvariantCulture, $"- Krok {krok.N} ({krok.Opis}): NIE cofnięto — {krok.WynikCofniecia}");
            }
            else if (krok.Kompensacja is not { } k)
            {
                krok.Status = KrokStatus.NieCofniety;
                krok.WynikCofniecia = "Brak automatycznego cofnięcia dla tego kroku — cofnij ręcznie.";
                raport.AppendLine(CultureInfo.InvariantCulture, $"- Krok {krok.N} ({krok.Opis}): NIE cofnięto — {krok.WynikCofniecia}");
            }
            else
            {
                var result = await toolbox.SendAsync(k.Metoda, k.Sciezka, k.Body?.DeepClone(), null, cts.Token).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    krok.Status = KrokStatus.Cofniety;
                    krok.WynikCofniecia = k.Opis;
                    raport.AppendLine(CultureInfo.InvariantCulture, $"- Krok {krok.N} ({krok.Opis}): cofnięto — {k.Opis}");
                }
                else
                {
                    krok.Status = KrokStatus.NieCofniety;
                    krok.WynikCofniecia = $"Kompensacja nie powiodła się (HTTP {result.Status}): {Truncate(result.Text, 300)}";
                    raport.AppendLine(CultureInfo.InvariantCulture, $"- Krok {krok.N} ({krok.Opis}): NIE cofnięto — {krok.WynikCofniecia}");
                }
            }

            await SaveAsync(sessionId, plan).ConfigureAwait(false);
        }

        plan.RaportCofniecia = raport.Length == 0 ? "Żaden krok nie wymagał cofnięcia." : raport.ToString().TrimEnd();
        return plan;
    }

    private CancellationTokenSource Budget(CancellationToken cancellationToken)
    {
        // Wykonanie nie jest przerywane zerwaniem połączenia klienta w pół kroku (zostawiłoby niespójny stan); ogranicza je tylko budżet czasu.
        _ = cancellationToken;
        return new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(60, options.Value.MaxWallTimeSeconds * 2)));
    }

    private async Task SaveAsync(Guid sessionId, PlanAgenta plan)
    {
        var saved = await dispatcher.Send(new ZapiszPostepAgenta(sessionId, plan), CancellationToken.None).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            throw new InvalidOperationException("Nie udało się zapisać postępu sesji agenta.");
        }
    }

    private bool Fail(KrokPlanu krok, string message)
    {
        krok.Status = KrokStatus.Blad;
        krok.Blad = message;
        krok.ZakonczonoO ??= time.GetUtcNow();
        return false;
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
