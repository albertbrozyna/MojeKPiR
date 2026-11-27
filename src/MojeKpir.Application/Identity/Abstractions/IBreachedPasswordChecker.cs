namespace MojeKpir.Application.Identity.Abstractions;

public interface IBreachedPasswordChecker
{
    /// <summary>Czy hasło występuje w znanych wyciekach (k-anonymity; awaria usługi → konfigurowalnie fail-open).</summary>
    Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken);
}
