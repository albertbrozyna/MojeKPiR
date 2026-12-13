using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tenancy;

/// <summary>Tenant = firma. Tabela systemowa (rejestr bez RLS); profil firmy dochodzi w 03b.</summary>
public sealed class Tenant : AggregateRoot<TenantId>
{
    public const int MaksymalnaDlugoscNazwy = 200;

    private Tenant()
        : base(new TenantId(Guid.AllBitsSet))
    {
    }

    private Tenant(TenantId id)
        : base(id)
    {
    }

    public string Nazwa { get; private set; } = string.Empty;

    public StatusTenanta Status { get; private set; }

    public UserId UtworzonoPrzez { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<Tenant> Utworz(TenantId id, string? nazwa, UserId utworzonoPrzez, DateTimeOffset teraz)
    {
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("firma.nazwa_niepoprawna", $"Nazwa firmy jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        var tenant = new Tenant(id) { Nazwa = trimmed, Status = StatusTenanta.Aktywny, UtworzonoPrzez = utworzonoPrzez, UtworzonoO = teraz };
        tenant.Raise(new TenantUtworzony(id.Value, utworzonoPrzez.Value, trimmed));
        return tenant;
    }
}
