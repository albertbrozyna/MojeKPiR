namespace MojeKpir.Application.Abstractions.Actions;

/// <summary>Kontekst budowania akcji: uprawnienia bieżącego użytkownika.</summary>
public sealed record ActionContext(IReadOnlySet<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);
}

/// <summary>Produkcyjna implementacja w 02b; w 01b istnieje tylko w projektach testowych.</summary>
public interface IActionContextFactory
{
    ActionContext Create();
}
