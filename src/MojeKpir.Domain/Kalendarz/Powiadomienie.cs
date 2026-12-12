using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kalendarz;

public readonly record struct PowiadomienieId(Guid Value) : IStronglyTypedId;

public readonly record struct PreferencjePowiadomienId(Guid Value) : IStronglyTypedId;

[EventContract("powiadomienia.created", 1)]
public sealed record PowiadomienieUtworzone(Guid TenantId, Guid PowiadomienieId, Guid UserId, string Typ) : IDomainEvent;

public enum PoziomPowiadomienia
{
    Info = 0,
    Ostrzezenie = 1,
    Pilne = 2,
}

public enum TrybPowiadomienPocztowych
{
    /// <summary>Każde powiadomienie osobnym e-mailem.</summary>
    Natychmiast = 0,

    /// <summary>Jedno zbiorcze zestawienie e-mailem (job dzienny).</summary>
    Zestawienie = 1,
}

public static partial class ReguliPowiadomien
{
    public const int MaksTyp = 60;
    public const int MaksTytul = 150;
    public const int MaksTresc = 1000;
    public const int MaksLink = 200;
    public const int MaksKlucz = 200;
    public const int MaksKanalow = 10;
    public const int MaksWyciszonych = 30;

    public const string KanalInApp = "in-app";
    public const string KanalEmail = "email";

    public static bool PoprawnyKod(string? s) => s is not null && s.Length <= MaksTyp && KodRegex().IsMatch(s);

    /// <summary>Link w powiadomieniu to wyłącznie ścieżka względna SPA (bez schematu i hosta — ochrona przed open redirect).</summary>
    public static bool PoprawnyLink(string? s) =>
        s is null || (s.Length <= MaksLink && s.StartsWith('/') && !s.StartsWith("//", StringComparison.Ordinal) && !s.Contains('\\', StringComparison.Ordinal) && s.All(c => !char.IsControl(c)));

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex KodRegex();
}

/// <summary>Powiadomienie w skrzynce użytkownika (w obrębie firmy). Klucz deduplikacji czyni materializację przypomnień idempotentną.</summary>
public sealed class Powiadomienie : AggregateRoot<PowiadomienieId>, ITenantOwned
{
    private Powiadomienie()
        : base(new PowiadomienieId(Guid.AllBitsSet))
    {
    }

    private Powiadomienie(PowiadomienieId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string Typ { get; private set; } = string.Empty;

    public string Tytul { get; private set; } = string.Empty;

    public string Tresc { get; private set; } = string.Empty;

    public PoziomPowiadomienia Poziom { get; private set; }

    public string? Link { get; private set; }

    public string KluczDedup { get; private set; } = string.Empty;

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? PrzeczytanoO { get; private set; }

    public DateTimeOffset? WyslanoEmailO { get; private set; }

    public bool Przeczytane => PrzeczytanoO is not null;

    public static Result<Powiadomienie> Utworz(
        PowiadomienieId id, TenantId tenantId, Guid userId, string typ, string tytul, string tresc, PoziomPowiadomienia poziom, string? link, string kluczDedup, DateTimeOffset teraz)
    {
        if (!ReguliPowiadomien.PoprawnyKod(typ))
        {
            return Error.Validation("powiadomienia.typ", "Typ powiadomienia: małe litery, cyfry, kropka, myślnik (do 60 znaków).");
        }

        if (string.IsNullOrWhiteSpace(tytul) || tytul.Length > ReguliPowiadomien.MaksTytul)
        {
            return Error.Validation("powiadomienia.tytul", $"Tytuł: 1–{ReguliPowiadomien.MaksTytul} znaków.");
        }

        if (tresc is null || tresc.Length > ReguliPowiadomien.MaksTresc)
        {
            return Error.Validation("powiadomienia.tresc", $"Treść: do {ReguliPowiadomien.MaksTresc} znaków.");
        }

        if (!Enum.IsDefined(poziom) || !ReguliPowiadomien.PoprawnyLink(link))
        {
            return Error.Validation("powiadomienia.link", "Niepoprawny poziom lub link (dozwolona tylko ścieżka względna).");
        }

        if (string.IsNullOrWhiteSpace(kluczDedup) || kluczDedup.Length > ReguliPowiadomien.MaksKlucz)
        {
            return Error.Validation("powiadomienia.klucz", $"Klucz deduplikacji: 1–{ReguliPowiadomien.MaksKlucz} znaków.");
        }

        var p = new Powiadomienie(id)
        {
            TenantId = tenantId, UserId = userId, Typ = typ, Tytul = tytul.Trim(), Tresc = tresc, Poziom = poziom, Link = link, KluczDedup = kluczDedup, UtworzonoO = teraz,
        };
        p.Raise(new PowiadomienieUtworzone(tenantId.Value, id.Value, userId, typ));
        return p;
    }

    public void OznaczPrzeczytane(DateTimeOffset teraz) => PrzeczytanoO ??= teraz;

    public void OznaczWyslanoEmail(DateTimeOffset teraz) => WyslanoEmailO ??= teraz;
}

/// <summary>Preferencje powiadomień użytkownika w firmie; brak wiersza = domyślne (kanał in-app włączony, e-mail wyłączony, natychmiast).</summary>
public sealed class PreferencjePowiadomien : AggregateRoot<PreferencjePowiadomienId>, ITenantOwned
{
    private PreferencjePowiadomien()
        : base(new PreferencjePowiadomienId(Guid.AllBitsSet))
    {
    }

    private PreferencjePowiadomien(PreferencjePowiadomienId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public IReadOnlyList<string> Kanaly { get; private set; } = [ReguliPowiadomien.KanalInApp];

    public TrybPowiadomienPocztowych Tryb { get; private set; }

    public IReadOnlyList<string> WyciszoneTypy { get; private set; } = [];

    public static IReadOnlyList<string> DomyslneKanaly { get; } = [ReguliPowiadomien.KanalInApp];

    public static Result<PreferencjePowiadomien> Utworz(
        PreferencjePowiadomienId id, TenantId tenantId, Guid userId, IReadOnlyCollection<string> kanaly, TrybPowiadomienPocztowych tryb, IReadOnlyCollection<string> wyciszone)
    {
        var p = new PreferencjePowiadomien(id) { TenantId = tenantId, UserId = userId };
        var wynik = p.Ustaw(kanaly, tryb, wyciszone);
        return wynik.IsFailure ? wynik.Error : p;
    }

    public Result Ustaw(IReadOnlyCollection<string> kanaly, TrybPowiadomienPocztowych tryb, IReadOnlyCollection<string> wyciszone)
    {
        var k = kanaly?.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() ?? [];
        var w = wyciszone?.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() ?? [];
        if (k.Count > ReguliPowiadomien.MaksKanalow || k.Any(c => !ReguliPowiadomien.PoprawnyKod(c)))
        {
            return Error.Validation("powiadomienia.kanaly", $"Kanały: do {ReguliPowiadomien.MaksKanalow} poprawnych kodów.");
        }

        if (w.Count > ReguliPowiadomien.MaksWyciszonych || w.Any(c => !ReguliPowiadomien.PoprawnyKod(c)))
        {
            return Error.Validation("powiadomienia.wyciszone", $"Wyciszone typy: do {ReguliPowiadomien.MaksWyciszonych} poprawnych kodów.");
        }

        if (!Enum.IsDefined(tryb))
        {
            return Error.Validation("powiadomienia.tryb", "Nieznany tryb powiadomień e-mail.");
        }

        Kanaly = k;
        Tryb = tryb;
        WyciszoneTypy = w;
        return Result.Success();
    }
}
