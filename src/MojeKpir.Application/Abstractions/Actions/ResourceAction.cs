namespace MojeKpir.Application.Abstractions.Actions;

/// <summary>
/// Akcja dostępna na zasobie (HATEOAS-lite); niedostępna akcja niesie powód. Pola prezentacyjne (kolejność, grupa, ikona, potwierdzenie, skrót,
/// styl) są opcjonalne i ustawiane przez dostosowania akcji (ADR-047); <c>null</c> = domyślny wygląd.
/// </summary>
public sealed record ResourceAction(
    string Id, string Label, string Method, string Href, bool Enabled = true, string? DisabledReason = null,
    int? Order = null, string? Group = null, string? Icon = null, string? Confirm = null, string? Shortcut = null, string? Style = null)
{
    public ResourceAction Disabled(string reason) => this with { Enabled = false, DisabledReason = reason };
}
