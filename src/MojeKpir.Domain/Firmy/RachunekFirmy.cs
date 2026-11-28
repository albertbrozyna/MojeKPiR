using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

public readonly record struct RachunekFirmyId(Guid Value) : IStronglyTypedId;

public readonly record struct UlgaFirmyId(Guid Value) : IStronglyTypedId;

public readonly record struct StanPoczatkowyId(Guid Value) : IStronglyTypedId;

[EventContract("firmy.ulga-added", 1)]
public sealed record UlgaDodana(Guid TenantId, Guid UlgaId, string Rodzaj) : IDomainEvent;

[EventContract("firmy.ulga-ended", 1)]
public sealed record UlgaZakonczona(Guid TenantId, Guid UlgaId) : IDomainEvent;

[EventContract("firmy.stan-poczatkowy-approved", 1)]
public sealed record StanPoczatkowyZatwierdzony(Guid TenantId, int Rok) : IDomainEvent;

/// <summary>
/// Rachunek bankowy firmy. IBAN przechowywany wyłącznie zaszyfrowany (envelope) z indeksem ślepym do unikalności;
/// domena nie szyfruje — dostaje gotowe wartości z warstwy aplikacji.
/// </summary>
public sealed class RachunekFirmy : AggregateRoot<RachunekFirmyId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwyBanku = 100;

    private RachunekFirmy()
        : base(new RachunekFirmyId(Guid.AllBitsSet))
    {
    }

    private RachunekFirmy(RachunekFirmyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string IbanZaszyfrowany { get; private set; } = string.Empty;

    public string IbanIndeks { get; private set; } = string.Empty;

    /// <summary>Postać do wyświetlania (np. <c>PL**…1234</c>) — bez możliwości odtworzenia numeru.</summary>
    public string IbanMaskowany { get; private set; } = string.Empty;

    public string? NazwaBanku { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    public bool Domyslny { get; private set; }

    /// <summary>Rachunek VAT (split payment).</summary>
    public bool RachunekVat { get; private set; }

    public static Result<RachunekFirmy> Utworz(
        RachunekFirmyId id, TenantId tenantId, string ibanZaszyfrowany, string ibanIndeks, string ibanMaskowany,
        string? nazwaBanku, string waluta, bool domyslny, bool rachunekVat)
    {
        var walidacja = WalidujBank(nazwaBanku);
        return walidacja.IsFailure
            ? walidacja.Error
            : new RachunekFirmy(id)
            {
                TenantId = tenantId,
                IbanZaszyfrowany = ibanZaszyfrowany,
                IbanIndeks = ibanIndeks,
                IbanMaskowany = ibanMaskowany,
                NazwaBanku = nazwaBanku?.Trim(),
                Waluta = waluta,
                Domyslny = domyslny,
                RachunekVat = rachunekVat,
            };
    }

    public Result Zmien(string? nazwaBanku, bool rachunekVat)
    {
        var walidacja = WalidujBank(nazwaBanku);
        if (walidacja.IsFailure)
        {
            return walidacja;
        }

        NazwaBanku = nazwaBanku?.Trim();
        RachunekVat = rachunekVat;
        return Result.Success();
    }

    public void UstawDomyslny(bool domyslny) => Domyslny = domyslny;

    /// <summary>Podmiana szyfrogramu po rotacji DEK (ta sama treść jawna).</summary>
    public void PodmienSzyfrogram(string ibanZaszyfrowany) => IbanZaszyfrowany = ibanZaszyfrowany;

    private static Result WalidujBank(string? nazwa) =>
        nazwa is { Length: > MaksymalnaDlugoscNazwyBanku }
            ? Error.Validation("firma.rachunek_bank", $"Nazwa banku może mieć najwyżej {MaksymalnaDlugoscNazwyBanku} znaków.")
            : Result.Success();
}
