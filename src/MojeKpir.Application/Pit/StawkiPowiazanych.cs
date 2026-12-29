using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pit;

/// <summary>Stawki ryczałtu dla przychodów od podmiotów powiązanych (<c>pit.ryczalt_powiazani</c>, od 2027 r.); uzupełniają listę z <c>pit.ryczalt</c>.</summary>
public sealed record StawkiPowiazanychPit(IReadOnlyList<StawkaRyczaltu> Stawki);

public static class StawkiPowiazanychRuleKeys
{
    public static readonly RuleKey<StawkiPowiazanychPit> Stawki = new("pit.ryczalt_powiazani");

    /// <summary>Zasady ryczałtu z pełną listą stawek na dzień zestawu. Tak czyta je każde miejsce, które pokazuje albo liczy stawki.</summary>
    public static Result<RyczaltPit> Ryczalt(this IRuleSet zestaw)
    {
        ArgumentNullException.ThrowIfNull(zestaw);
        var zasady = zestaw.Get(PitRuleKeys.Ryczalt);
        return zasady.IsSuccess && zestaw.Get(Stawki) is { IsSuccess: true, Value: var dodatkowe }
            ? zasady.Value with { Stawki = [.. zasady.Value.Stawki, .. dodatkowe.Stawki] }
            : zasady;
    }
}

internal sealed class StawkiPowiazanychRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(StawkiPowiazanychRuleKeys.Stawki.Name, typeof(StawkiPowiazanychPit), "Ryczałt: stawki dla przychodów od podmiotów powiązanych", "zasady")];
}
