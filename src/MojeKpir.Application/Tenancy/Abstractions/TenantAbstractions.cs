using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Tenancy.Abstractions;

/// <summary>Znacznik żądania działającego w kontekście firmy (tenant z tokenu + aktywne członkostwo; obowiązkowe <see cref="RequiresPermissionAttribute"/>).</summary>
public interface ITenantScoped;

/// <summary>Żądanie dozwolone także dla uwierzytelnienia kluczem API (domyślnie klucz API ma dostęp tylko do jawnie oznaczonych żądań).</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class AllowApiKeyAttribute : Attribute;

/// <summary>Wymagane uprawnienie (kod <c>zasob.akcja</c>) do wykonania komendy/zapytania. Deny by default.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RequiresPermissionAttribute(string code) : Attribute
{
    public string Code { get; } = code;
}

/// <summary>Kontekst tenanta bieżącego żądania/zadania (źródło dla filtra EF, interceptorów i RLS).</summary>
public interface ITenantContext
{
    TenantId? Current { get; }

    UserId? User { get; }

    bool FilterIgnored { get; }

    /// <summary>Ustawia kontekst (middleware, joby, konsumenci outboxa).</summary>
    void Set(TenantId? tenant, UserId? user);

    /// <summary>Zmienia tenanta w trakcie żądania (utworzenie firmy, akceptacja zaproszenia) — także na otwartym połączeniu z bazą.</summary>
    Task SwitchAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>Wyłącza wyłącznie filtr EF (RLS nadal obowiązuje) — tylko w jobach systemowych; użycie jest logowane.</summary>
    IDisposable IgnoreFilter(string reason);
}

/// <summary>Efektywne uprawnienia użytkownika w bieżącym tenancie.</summary>
public sealed record EffectivePermissions(IReadOnlySet<string> Codes, IReadOnlyCollection<Guid> RoleIds, bool Privileged = false)
{
    public bool Has(string code) => Codes.Contains(code);
}

public interface ICurrentPermissions
{
    /// <summary>Uprawnienia bieżącego użytkownika; <c>null</c> gdy brak tenanta, użytkownika lub aktywnego członkostwa.</summary>
    Task<EffectivePermissions?> GetAsync(CancellationToken cancellationToken);
}
