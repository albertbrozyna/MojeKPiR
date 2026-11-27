using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Identity.Emails;

/// <summary>Rejestr szablonów po nazwie; nieznany szablon to błąd konfiguracji (wyjątek → retry/dead-letter outboxa).</summary>
public sealed class EmailTemplateRegistry(IEnumerable<IEmailTemplate> templates)
{
    private readonly Dictionary<string, IEmailTemplate> _byName = templates.ToDictionary(t => t.Name, StringComparer.Ordinal);

    public IEmailTemplate Get(string name) =>
        _byName.TryGetValue(name, out var template)
            ? template
            : throw new InvalidOperationException($"Nieznany szablon e-mail '{name}'.");
}
