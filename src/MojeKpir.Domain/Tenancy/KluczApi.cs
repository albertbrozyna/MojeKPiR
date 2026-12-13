using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tenancy;

public readonly record struct KluczApiId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Klucz API tenanta: jawny prefiks, hash SHA-256 sekretu, zakres uprawnień (⊆ uprawnienia twórcy w chwili utworzenia),
/// obowiązkowe wygasanie. Sekret jest pokazywany jeden raz przy utworzeniu.
/// </summary>
public sealed class KluczApi : AggregateRoot<KluczApiId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 100;

    private List<string> _uprawnienia = [];

    private KluczApi()
        : base(new KluczApiId(Guid.AllBitsSet))
    {
    }

    private KluczApi(KluczApiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    /// <summary>Jawny prefiks (początek sekretu) do wyszukiwania klucza.</summary>
    public string Prefiks { get; private set; } = string.Empty;

    [Wrazliwe]
    public string SekretHash { get; private set; } = string.Empty;

    public UserId UtworzonyPrzez { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset WygasaO { get; private set; }

    public DateTimeOffset? OstatnioUzyto { get; private set; }

    public bool Odwolany { get; private set; }

    public IReadOnlyCollection<string> Uprawnienia => _uprawnienia.AsReadOnly();

    public static Result<KluczApi> Utworz(
        KluczApiId id, TenantId tenantId, string? nazwa, string prefiks, string sekretHash, IEnumerable<string> uprawnienia,
        UserId utworzonyPrzez, DateTimeOffset teraz, DateTimeOffset wygasaO, TimeSpan maksymalneZycie)
    {
        ArgumentNullException.ThrowIfNull(uprawnienia);
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("klucz_api.nazwa_niepoprawna", $"Nazwa klucza jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        if (wygasaO <= teraz || wygasaO - teraz > maksymalneZycie)
        {
            return Error.Validation("klucz_api.wygasanie_niepoprawne", "Klucz API musi wygasać w przyszłości, nie później niż dozwolony maksymalny okres.");
        }

        return new KluczApi(id)
        {
            TenantId = tenantId,
            Nazwa = trimmed,
            Prefiks = prefiks,
            SekretHash = sekretHash,
            UtworzonyPrzez = utworzonyPrzez,
            UtworzonoO = teraz,
            WygasaO = wygasaO,
            _uprawnienia = [.. uprawnienia.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
        };
    }

    public bool JestAktywny(DateTimeOffset teraz) => !Odwolany && teraz < WygasaO;

    public void Odwolaj() => Odwolany = true;

    public void OznaczUzycie(DateTimeOffset teraz) => OstatnioUzyto = teraz;
}
