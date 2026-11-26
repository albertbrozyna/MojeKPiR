namespace MojeKpir.Application.Abstractions.Actions;

/// <summary>Dostawca akcji dla zasobu <typeparamref name="TResource"/>. Zwraca też akcje niedostępne (z powodem).</summary>
public interface IActionProvider<in TResource>
{
    /// <summary>Uprawnienie wymagane do akcji o danym Id; brak wpisu = bez uprawnienia.</summary>
    IEnumerable<ActionDefinition> GetActions(TResource resource);
}

/// <summary>Definicja akcji z wymaganym uprawnieniem i opcjonalnym powodem blokady wynikającym ze stanu zasobu.</summary>
public sealed record ActionDefinition(ResourceAction Action, string? RequiredPermission = null, string? StateBlockReason = null);
