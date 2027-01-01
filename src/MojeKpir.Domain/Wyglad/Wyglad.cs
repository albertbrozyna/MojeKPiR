using System.Text.RegularExpressions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Wyglad;

public readonly record struct WygladUzytkownikaId(Guid Value) : IStronglyTypedId;

public readonly record struct WygladFirmyId(Guid Value) : IStronglyTypedId;

/// <summary>Zasady kodów wyglądu (ADR-118). Palety są w arkuszach SPA, więc serwer sprawdza tylko postać kodu; nieznaną paletę SPA pomija.</summary>
public static partial class ReguliWygladu
{
    public const int MaksKod = 32;

    public static readonly IReadOnlyList<string> Tryby = ["systemowy", "jasny", "ciemny"];

    public static bool PoprawnaPaleta(string? kod) => kod is not null && PaletaRegex().IsMatch(kod);

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}\\z")]
    private static partial Regex PaletaRegex();
}

/// <summary>Wygląd wybrany przez użytkownika: dotyczy konta, a nie firmy, więc nie jest danymi tenanta. Puste pole = brak wyboru.</summary>
public sealed class WygladUzytkownika : AggregateRoot<WygladUzytkownikaId>
{
    private WygladUzytkownika()
        : base(new WygladUzytkownikaId(Guid.AllBitsSet))
    {
    }

    private WygladUzytkownika(WygladUzytkownikaId id)
        : base(id)
    {
    }

    public UserId UserId { get; private set; }

    public string? Tryb { get; private set; }

    public string? Paleta { get; private set; }

    public static Result<WygladUzytkownika> Utworz(WygladUzytkownikaId id, UserId userId, string? tryb, string? paleta)
    {
        var w = new WygladUzytkownika(id) { UserId = userId };
        var wynik = w.Zmien(tryb, paleta);
        return wynik.IsFailure ? wynik.Error : w;
    }

    public Result Zmien(string? tryb, string? paleta)
    {
        var bledy = new Dictionary<string, string[]>();
        if (tryb is not null && !ReguliWygladu.Tryby.Contains(tryb))
        {
            bledy["tryb"] = ["Tryb: systemowy, jasny albo ciemny."];
        }

        if (paleta is not null && !ReguliWygladu.PoprawnaPaleta(paleta))
        {
            bledy["paleta"] = ["Niepoprawny kod palety."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("wyglad.niepoprawny", "Ustawienia wyglądu są niepoprawne.", bledy);
        }

        (Tryb, Paleta) = (tryb, paleta);
        return Result.Success();
    }
}

/// <summary>Domyślna paleta firmy dla osób, które nie wybrały własnej.</summary>
public sealed class WygladFirmy : AggregateRoot<WygladFirmyId>, ITenantOwned
{
    private WygladFirmy()
        : base(new WygladFirmyId(Guid.AllBitsSet))
    {
    }

    private WygladFirmy(WygladFirmyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Paleta { get; private set; } = string.Empty;

    public static Result<WygladFirmy> Utworz(WygladFirmyId id, TenantId tenantId, string paleta)
    {
        var w = new WygladFirmy(id) { TenantId = tenantId };
        var wynik = w.Zmien(paleta);
        return wynik.IsFailure ? wynik.Error : w;
    }

    public Result Zmien(string paleta)
    {
        if (!ReguliWygladu.PoprawnaPaleta(paleta))
        {
            return Error.Validation("wyglad.niepoprawny", "Ustawienia wyglądu są niepoprawne.", new Dictionary<string, string[]> { ["paleta"] = ["Niepoprawny kod palety."] });
        }

        Paleta = paleta;
        return Result.Success();
    }
}
