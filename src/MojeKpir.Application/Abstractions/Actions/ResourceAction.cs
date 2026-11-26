namespace MojeKpir.Application.Abstractions.Actions;

/// <summary>Akcja dostępna na zasobie (HATEOAS-lite); niedostępna akcja niesie powód.</summary>
public sealed record ResourceAction(string Id, string Label, string Method, string Href, bool Enabled = true, string? DisabledReason = null)
{
    public ResourceAction Disabled(string reason) => this with { Enabled = false, DisabledReason = reason };
}
