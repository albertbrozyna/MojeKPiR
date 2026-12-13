using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tenancy;

/// <summary>Rola tenanta: systemowa (z szablonu, niezmienialna przez użytkownika) lub własna. Uprawnienia jako zbiór kodów.</summary>
public sealed class Rola : AggregateRoot<RolaId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 100;

    private List<string> _uprawnienia = [];

    private Rola()
        : base(new RolaId(Guid.AllBitsSet))
    {
    }

    private Rola(RolaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string? Opis { get; private set; }

    /// <summary>Kod szablonu roli systemowej; <c>null</c> dla roli własnej.</summary>
    public string? KodSzablonu { get; private set; }

    public bool JestSystemowa => KodSzablonu is not null;

    public IReadOnlyCollection<string> Uprawnienia => _uprawnienia.AsReadOnly();

    public static Result<Rola> Utworz(RolaId id, TenantId tenantId, string? nazwa, string? opis, string? kodSzablonu, IEnumerable<string> uprawnienia)
    {
        ArgumentNullException.ThrowIfNull(uprawnienia);
        var walidacja = WalidujNazwe(nazwa);
        if (walidacja.IsFailure)
        {
            return walidacja.Error;
        }

        var rola = new Rola(id)
        {
            TenantId = tenantId,
            Nazwa = nazwa!.Trim(),
            Opis = opis?.Trim(),
            KodSzablonu = kodSzablonu,
            _uprawnienia = [.. uprawnienia.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
        };
        rola.Raise(new RolaZmieniona(tenantId.Value, id.Value));
        return rola;
    }

    public Result ZmienOpis(string? nazwa, string? opis)
    {
        if (JestSystemowa)
        {
            return Error.BusinessRule("rola.systemowa_niezmienialna", "Rola systemowa nie może być zmieniana.");
        }

        var walidacja = WalidujNazwe(nazwa);
        if (walidacja.IsFailure)
        {
            return walidacja;
        }

        Nazwa = nazwa!.Trim();
        Opis = opis?.Trim();
        Raise(new RolaZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result UstawUprawnienia(IEnumerable<string> uprawnienia)
    {
        ArgumentNullException.ThrowIfNull(uprawnienia);
        if (JestSystemowa)
        {
            return Error.BusinessRule("rola.systemowa_niezmienialna", "Rola systemowa nie może być zmieniana.");
        }

        _uprawnienia = [.. uprawnienia.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Raise(new RolaZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Synchronizacja roli systemowej z katalogiem (wołana wyłącznie przez mechanizm szablonów).</summary>
    public void SynchronizujSystemowa(IEnumerable<string> uprawnienia)
    {
        ArgumentNullException.ThrowIfNull(uprawnienia);
        if (!JestSystemowa)
        {
            throw new InvalidOperationException("Synchronizować można tylko rolę systemową.");
        }

        var nowe = uprawnienia.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (!nowe.SequenceEqual(_uprawnienia, StringComparer.Ordinal))
        {
            _uprawnienia = nowe;
            Raise(new RolaZmieniona(TenantId.Value, Id.Value));
        }
    }

    public Result MoznaUsunac() =>
        JestSystemowa
            ? Error.BusinessRule("rola.systemowa_niezmienialna", "Rola systemowa nie może być usunięta.").WithKey("rola.systemowa_niezmienialna.usuniecie")
            : Result.Success();

    private static Result WalidujNazwe(string? nazwa)
    {
        var trimmed = nazwa?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy
            ? Error.Validation("rola.nazwa_niepoprawna", $"Nazwa roli jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy))
            : Result.Success();
    }
}
