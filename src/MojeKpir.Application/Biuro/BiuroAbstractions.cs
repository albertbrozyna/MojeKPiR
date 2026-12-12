using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Biuro;

/// <summary>Żądanie działające w kontekście biura (ADR-063): wymaga aktywnego członkostwa operatora w <see cref="BiuroId"/> i <see cref="RequiresOfficePermissionAttribute"/>.</summary>
public interface IBiuroScoped
{
    Guid BiuroId { get; }
}

/// <summary>Uprawnienie biura (kod z <see cref="BiuroUprawnienia"/>) wymagane od operatora. Deny by default; brak członkostwa → 404 (bez wnioskowania o istnieniu biura).</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RequiresOfficePermissionAttribute(string code) : Attribute
{
    public string Code { get; } = code;
}

/// <summary>Katalog uprawnień BIURA (osobny od katalogu uprawnień firmy) i macierz rola biura → uprawnienia.</summary>
public static class BiuroUprawnienia
{
    public const string Odczyt = "biuro.odczyt";
    public const string Zarzadzaj = "biuro.zarzadzaj";
    public const string CzlonkowieOdczyt = "czlonkowie-biura.odczyt";
    public const string CzlonkowieZarzadzaj = "czlonkowie-biura.zarzadzaj";
    public const string GrupyOdczyt = "grupy-biura.odczyt";
    public const string GrupyZarzadzaj = "grupy-biura.zarzadzaj";
    public const string KlienciOdczyt = "klienci-biura.odczyt";
    public const string KlienciPowiazania = "klienci-biura.powiazania";
    public const string KlienciDostep = "klienci-biura.dostep";
    public const string KlienciPrzelacz = "klienci-biura.przelacz";

    public static IReadOnlyList<(string Kod, string Opis)> Wszystkie { get; } =
    [
        (Odczyt, "Podgląd biura"),
        (Zarzadzaj, "Zmiana nazwy i ustawień biura"),
        (CzlonkowieOdczyt, "Podgląd operatorów biura i zaproszeń"),
        (CzlonkowieZarzadzaj, "Zapraszanie operatorów, zmiana ról i grup, zawieszanie"),
        (GrupyOdczyt, "Podgląd grup użytkowników biura"),
        (GrupyZarzadzaj, "Tworzenie, zmiana i usuwanie grup biura"),
        (KlienciOdczyt, "Lista klientów, powiązań i widok zbiorczy"),
        (KlienciPowiazania, "Prośby o dostęp, akceptacja zaproszeń i odwoływanie powiązań z klientami (step-up)"),
        (KlienciDostep, "Macierz dostępu: grupy i osoby biura → role w firmach klientów"),
        (KlienciPrzelacz, "Przełączenie na firmę klienta"),
    ];

    private static readonly HashSet<string> Operator = [Odczyt, CzlonkowieOdczyt, CzlonkowieZarzadzaj, GrupyOdczyt, GrupyZarzadzaj, KlienciOdczyt, KlienciPowiazania, KlienciDostep, KlienciPrzelacz];

    private static readonly HashSet<string> Asystent = [Odczyt, CzlonkowieOdczyt, GrupyOdczyt, KlienciOdczyt, KlienciPrzelacz];

    public static IReadOnlySet<string> Dla(RolaBiura rola) => rola switch
    {
        RolaBiura.Wlasciciel => Wszystkie.Select(w => w.Kod).ToHashSet(StringComparer.Ordinal),
        RolaBiura.Operator => Operator,
        _ => Asystent,
    };

    /// <summary>Pozycja w hierarchii (mniejsza = silniejsza): operator nie nadaje ani nie rusza ról równych/wyższych od własnej poza dozwolonymi.</summary>
    public static int Ranga(RolaBiura rola) => (int)rola;
}

/// <summary>Operator rozstrzygnięty dla bieżącego żądania <see cref="IBiuroScoped"/> (wypełnia <c>BiuroAuthorizationBehavior</c>).</summary>
public interface IBiuroCaller
{
    CzlonekBiura? Member { get; }

    void Set(CzlonekBiura member);
}

/// <summary>
/// Dostęp biura w bieżącym żądaniu: wypełniany, gdy uprawnienia w firmie klienta wynikają z powiązania biura (nie z własnego członkostwa).
/// Źródło prawdy dla audytu (aktor <c>OfficeOperator</c> + id biura + id operatora).
/// </summary>
public interface IOfficeAccessContext
{
    bool Active { get; }

    Guid? OfficeId { get; }

    Guid? OperatorId { get; }

    void Mark(Guid officeId, Guid operatorId);

    /// <summary>Wyłącza audyt pojedynczych odczytów w tym zakresie (widok zbiorczy zapisuje jeden wpis zbiorczy na klienta).</summary>
    bool ReadAuditSuppressed { get; }

    void SuppressReadAudit();
}

public sealed class OfficeAccessContext : IOfficeAccessContext
{
    public bool Active { get; private set; }

    public Guid? OfficeId { get; private set; }

    public Guid? OperatorId { get; private set; }

    public bool ReadAuditSuppressed { get; private set; }

    public void SuppressReadAudit() => ReadAuditSuppressed = true;

    public void Mark(Guid officeId, Guid operatorId)
    {
        Active = true;
        OfficeId = officeId;
        OperatorId = operatorId;
    }
}

internal sealed class BiuroCaller : IBiuroCaller
{
    public CzlonekBiura? Member { get; private set; }

    public void Set(CzlonekBiura member) => Member = member;
}

/// <summary>Uprawnienia wyprowadzone z powiązania biuro–klient (źródło „dostępu pochodnego” — bez członkostwa w firmie).</summary>
public sealed record DerivedAccess(EffectivePermissions Permissions, Guid OfficeId, Guid OperatorId);

/// <summary>Rozstrzyga uprawnienia operatora biura w bieżącym tenancie (przy KAŻDYM żądaniu, bez cache — odwołanie zgody działa natychmiast).</summary>
public interface IDerivedAccessSource
{
    Task<DerivedAccess?> ResolveAsync(TenantId tenant, UserId user, CancellationToken cancellationToken);
}

/// <summary>Ustawia zmienną sesji RLS z hashem zaproszenia do biura (jedyna droga odczytu zaproszenia przez niebędącego jeszcze członkiem).</summary>
public interface IBiuroRlsContext
{
    Task PresentInvitationHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Zapowiada (tylko do końca bieżącej transakcji) świeżo tworzone biuro, aby jego twórca mógł je zapisać i odczytać przed wpisaniem się na listę członków.</summary>
    Task AnnounceNewOfficeAsync(BiuroId biuro, CancellationToken cancellationToken);
}

public interface IBiuroRepository
{
    void Add(Domain.Biuro.Biuro biuro);

    Task<Domain.Biuro.Biuro?> GetAsync(BiuroId id, CancellationToken cancellationToken);

    /// <summary>Biura, w których użytkownik ma członkostwo (RLS po członkostwie).</summary>
    Task<IReadOnlyList<Domain.Biuro.Biuro>> ListAsync(CancellationToken cancellationToken);

    Task<int> CountCreatedByAsync(UserId user, CancellationToken cancellationToken);
}

public interface ICzlonekBiuraRepository
{
    void Add(CzlonekBiura member);

    void Remove(CzlonekBiura member);

    Task<CzlonekBiura?> GetAsync(BiuroId biuro, UserId user, CancellationToken cancellationToken);

    Task<IReadOnlyList<CzlonekBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken);

    /// <summary>Członkostwa danego użytkownika we wszystkich biurach (RLS: tylko własne wiersze).</summary>
    Task<IReadOnlyList<CzlonekBiura>> ListForUserAsync(UserId user, CancellationToken cancellationToken);

    Task<int> CountActiveOwnersAsync(BiuroId biuro, CancellationToken cancellationToken);
}

public interface IGrupaBiuraRepository
{
    void Add(GrupaBiura grupa);

    void Remove(GrupaBiura grupa);

    Task<GrupaBiura?> GetAsync(BiuroId biuro, GrupaBiuraId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<GrupaBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken);
}

public interface IPowiazanieRepository
{
    void Add(PowiazanieBiuroKlient powiazanie);

    Task<PowiazanieBiuroKlient?> GetAsync(PowiazanieId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PowiazanieBiuroKlient>> ListByBiuroAsync(BiuroId biuro, CancellationToken cancellationToken);

    /// <summary>Powiązania bieżącego tenanta (RLS po tenancie).</summary>
    Task<IReadOnlyList<PowiazanieBiuroKlient>> ListByTenantAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<PowiazanieBiuroKlient?> FindOpenAsync(BiuroId biuro, TenantId tenant, CancellationToken cancellationToken);
}

public interface IDostepKlientaRepository
{
    void Add(DostepKlienta dostep);

    void Remove(DostepKlienta dostep);

    Task<IReadOnlyList<DostepKlienta>> ListByPowiazanieAsync(PowiazanieId powiazanie, CancellationToken cancellationToken);

    Task<IReadOnlyList<DostepKlienta>> ListByBiuroAsync(BiuroId biuro, CancellationToken cancellationToken);

    Task<IReadOnlyList<DostepKlienta>> ListByTenantAsync(TenantId tenant, CancellationToken cancellationToken);
}

public interface IZaproszenieBiuraRepository
{
    void Add(ZaproszenieBiura zaproszenie);

    Task<ZaproszenieBiura?> GetByTokenHashAsync(string hash, CancellationToken cancellationToken);

    Task<ZaproszenieBiura?> GetAsync(BiuroId biuro, ZaproszenieBiuraId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ZaproszenieBiura>> ListAsync(BiuroId biuro, CancellationToken cancellationToken);
}

/// <summary>Czysta funkcja macierzy dostępu: które role firmy ma operator (osobiście lub przez grupy) w ramach aktywnego powiązania i jego sufitu.</summary>
public static class MacierzDostepu
{
    public static IReadOnlySet<Guid> RoleOperatora(CzlonekBiura member, PowiazanieBiuroKlient powiazanie, IEnumerable<DostepKlienta> dostepy)
    {
        if (!member.JestAktywny || !powiazanie.JestAktywne || powiazanie.BiuroId != member.BiuroId)
        {
            return new HashSet<Guid>();
        }

        var sufit = powiazanie.DozwoloneRole.Select(r => r.RolaId).ToHashSet();
        return dostepy
            .Where(d => d.PowiazanieId == powiazanie.Id && d.BiuroId == member.BiuroId && d.TenantId == powiazanie.TenantId)
            .Where(d => (d.PodmiotTyp == TypPodmiotuDostepu.Osoba && d.PodmiotId == member.UserId.Value)
                || (d.PodmiotTyp == TypPodmiotuDostepu.Grupa && member.Grupy.Contains(d.PodmiotId)))
            .Select(d => d.RolaId)
            .Where(sufit.Contains)
            .ToHashSet();
    }
}

/// <summary>Kod szablonu roli „Klient” (rola systemowa firmy dla zaproszonej osoby zewnętrznej).</summary>
public static class BiuroRoles
{
    public const string Klient = "Klient";
}
