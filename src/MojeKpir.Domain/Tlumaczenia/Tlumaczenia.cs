using System.Text.RegularExpressions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tlumaczenia;

public readonly record struct NadpisanieTlumaczeniaId(Guid Value) : IStronglyTypedId;

public readonly record struct JezykFirmyId(Guid Value) : IStronglyTypedId;

public readonly record struct JezykUzytkownikaId(Guid Value) : IStronglyTypedId;

/// <summary>Reguły danych tłumaczeń (ADR-064).</summary>
public static partial class ReguliTlumaczen
{
    public const int MaksKodJezyka = 16;
    public const int MaksKlucz = 200;
    public const int MaksTekst = 4000;
    public const int MaksNadpisanWFirmie = 5000;

    public static bool PoprawnyKodJezyka(string? kod) => kod is not null && kod.Length <= MaksKodJezyka && KodJezykaRegex().IsMatch(kod);

    public static bool PoprawnyKlucz(string? klucz) => klucz is not null && klucz.Length <= MaksKlucz && KluczRegex().IsMatch(klucz);

    /// <summary>Kod języka w formie kanonicznej: język małymi literami, region wielkimi (<c>en</c>, <c>pt-BR</c>).</summary>
    public static string Normalizuj(string kod)
    {
        var czesci = kod.Trim().Replace('_', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('-', czesci.Select((c, i) => i == 0 ? c.ToLowerInvariant() : c.Length == 2 ? c.ToUpperInvariant() : c));
    }

    [GeneratedRegex("^[A-Za-z]{2,3}([-_][A-Za-z0-9]{2,8})*$")]
    private static partial Regex KodJezykaRegex();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]*(\\.[A-Za-z0-9_-]+)*$")]
    private static partial Regex KluczRegex();
}

/// <summary>Własne brzmienie komunikatu firmy (nadpisanie klucza katalogu w danym języku); wygrywa z katalogiem modułów i pluginów.</summary>
public sealed class NadpisanieTlumaczenia : AggregateRoot<NadpisanieTlumaczeniaId>, ITenantOwned
{
    private NadpisanieTlumaczenia()
        : base(new NadpisanieTlumaczeniaId(Guid.AllBitsSet))
    {
    }

    private NadpisanieTlumaczenia(NadpisanieTlumaczeniaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Jezyk { get; private set; } = string.Empty;

    public string Klucz { get; private set; } = string.Empty;

    public string Tekst { get; private set; } = string.Empty;

    public DateTimeOffset ZmienionoO { get; private set; }

    public static Result<NadpisanieTlumaczenia> Utworz(NadpisanieTlumaczeniaId id, TenantId tenantId, string jezyk, string klucz, string tekst, DateTimeOffset teraz)
    {
        var n = new NadpisanieTlumaczenia(id) { TenantId = tenantId };
        var wynik = n.Ustaw(jezyk, klucz, tekst, teraz);
        return wynik.IsFailure ? wynik.Error : n;
    }

    public Result ZmienTekst(string tekst, DateTimeOffset teraz) => Ustaw(Jezyk, Klucz, tekst, teraz);

    private Result Ustaw(string jezyk, string klucz, string tekst, DateTimeOffset teraz)
    {
        if (!ReguliTlumaczen.PoprawnyKodJezyka(jezyk))
        {
            return Error.Validation("tlumaczenia.jezyk", "Niepoprawny kod języka (np. pl, en, pt-BR).");
        }

        if (!ReguliTlumaczen.PoprawnyKlucz(klucz))
        {
            return Error.Validation("tlumaczenia.klucz", "Niepoprawny klucz tłumaczenia (litery, cyfry, kropki, myślniki i podkreślenia).");
        }

        if (string.IsNullOrWhiteSpace(tekst) || tekst.Length > ReguliTlumaczen.MaksTekst)
        {
            return Error.Validation("tlumaczenia.tekst", $"Tekst tłumaczenia: 1–{ReguliTlumaczen.MaksTekst} znaków.").WithArgs(("max", ReguliTlumaczen.MaksTekst));
        }

        Jezyk = ReguliTlumaczen.Normalizuj(jezyk);
        Klucz = klucz;
        Tekst = tekst;
        ZmienionoO = teraz;
        return Result.Success();
    }
}

/// <summary>Język firmy: domyślny dla użytkowników bez własnego wyboru i dla dokumentów/e-maili bez jawnego języka odbiorcy.</summary>
public sealed class JezykFirmy : AggregateRoot<JezykFirmyId>, ITenantOwned
{
    private JezykFirmy()
        : base(new JezykFirmyId(Guid.AllBitsSet))
    {
    }

    private JezykFirmy(JezykFirmyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Jezyk { get; private set; } = string.Empty;

    public static Result<JezykFirmy> Utworz(JezykFirmyId id, TenantId tenantId, string jezyk)
    {
        var j = new JezykFirmy(id) { TenantId = tenantId };
        var wynik = j.Zmien(jezyk);
        return wynik.IsFailure ? wynik.Error : j;
    }

    public Result Zmien(string jezyk)
    {
        if (!ReguliTlumaczen.PoprawnyKodJezyka(jezyk))
        {
            return Error.Validation("tlumaczenia.jezyk", "Niepoprawny kod języka (np. pl, en, pt-BR).");
        }

        Jezyk = ReguliTlumaczen.Normalizuj(jezyk);
        return Result.Success();
    }
}

/// <summary>Preferencja języka użytkownika (konto, niezależna od firmy — nie jest danymi tenanta).</summary>
public sealed class JezykUzytkownika : AggregateRoot<JezykUzytkownikaId>
{
    private JezykUzytkownika()
        : base(new JezykUzytkownikaId(Guid.AllBitsSet))
    {
    }

    private JezykUzytkownika(JezykUzytkownikaId id)
        : base(id)
    {
    }

    public UserId UserId { get; private set; }

    public string Jezyk { get; private set; } = string.Empty;

    public static Result<JezykUzytkownika> Utworz(JezykUzytkownikaId id, UserId userId, string jezyk)
    {
        var j = new JezykUzytkownika(id) { UserId = userId };
        var wynik = j.Zmien(jezyk);
        return wynik.IsFailure ? wynik.Error : j;
    }

    public Result Zmien(string jezyk)
    {
        if (!ReguliTlumaczen.PoprawnyKodJezyka(jezyk))
        {
            return Error.Validation("tlumaczenia.jezyk", "Niepoprawny kod języka (np. pl, en, pt-BR).");
        }

        Jezyk = ReguliTlumaczen.Normalizuj(jezyk);
        return Result.Success();
    }
}
