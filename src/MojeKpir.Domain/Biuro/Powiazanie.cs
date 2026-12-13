using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Biuro;

/// <summary>Rola firmy klienta, którą właściciel firmy dopuścił dla biura (sufit uprawnień powiązania; migawka nazwy do UI biura).</summary>
public sealed record DozwolonaRola(Guid RolaId, string Nazwa);

/// <summary>
/// Powiązanie biuro–klient (ADR-063). Dostęp jest aktywny wyłącznie przy zgodzie OBU stron (<see cref="ZgodaKlientaO"/> i <see cref="ZgodaBiuraO"/>)
/// bez odwołania. Zgodę klienta zapisuje wyłącznie żądanie w kontekście tenanta klienta (wymusza to wyzwalacz w bazie), a zgodę biura — żądanie biura.
/// To NIE jest encja <see cref="ITenantOwned"/>: widoczna jest dla obu stron (RLS: tenant ALBO biuro), a filtr EF tenanta nie dotyczy tej tabeli.
/// </summary>
public sealed class PowiazanieBiuroKlient : AggregateRoot<PowiazanieId>
{
    public const int MaksymalnaLiczbaRol = 20;

    private List<DozwolonaRola> _dozwoloneRole = [];

    private PowiazanieBiuroKlient()
        : base(new PowiazanieId(Guid.AllBitsSet))
    {
    }

    private PowiazanieBiuroKlient(PowiazanieId id)
        : base(id)
    {
    }

    public BiuroId BiuroId { get; private set; }

    public TenantId TenantId { get; private set; }

    public string BiuroNazwa { get; private set; } = string.Empty;

    public string? KlientNazwa { get; private set; }

    public StatusPowiazania Status { get; private set; }

    public StronaPowiazania ZainicjowalStrona { get; private set; }

    public UserId ZainicjowalUser { get; private set; }

    public DateTimeOffset? ZgodaKlientaO { get; private set; }

    public DateTimeOffset? ZgodaBiuraO { get; private set; }

    public DateTimeOffset? OdwolanoO { get; private set; }

    public StronaPowiazania? OdwolalStrona { get; private set; }

    public Guid? OdwolalUser { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public IReadOnlyList<DozwolonaRola> DozwoloneRole => _dozwoloneRole.AsReadOnly();

    public bool JestAktywne => Status == StatusPowiazania.Aktywne && ZgodaKlientaO is not null && ZgodaBiuraO is not null && OdwolanoO is null;

    /// <summary>Biuro prosi o dostęp do firmy (zgoda biura od razu; czeka na właściciela firmy).</summary>
    public static PowiazanieBiuroKlient Zadaj(PowiazanieId id, BiuroId biuro, string biuroNazwa, TenantId tenant, UserId user, DateTimeOffset teraz) =>
        new(id)
        {
            BiuroId = biuro,
            BiuroNazwa = biuroNazwa,
            TenantId = tenant,
            Status = StatusPowiazania.Zadane,
            ZainicjowalStrona = StronaPowiazania.Biuro,
            ZainicjowalUser = user,
            ZgodaBiuraO = teraz,
            UtworzonoO = teraz,
        };

    /// <summary>Właściciel firmy zaprasza biuro (zgoda klienta od razu, z sufitem ról; czeka na akceptację biura).</summary>
    public static Result<PowiazanieBiuroKlient> Zapros(
        PowiazanieId id, BiuroId biuro, TenantId tenant, string klientNazwa, UserId user, IEnumerable<DozwolonaRola> role, DateTimeOffset teraz)
    {
        var lista = Normalizuj(role);
        if (lista.IsFailure)
        {
            return lista.Error;
        }

        return new PowiazanieBiuroKlient(id)
        {
            BiuroId = biuro,
            TenantId = tenant,
            KlientNazwa = klientNazwa,
            Status = StatusPowiazania.ZaproszoneBiuro,
            ZainicjowalStrona = StronaPowiazania.Klient,
            ZainicjowalUser = user,
            ZgodaKlientaO = teraz,
            UtworzonoO = teraz,
            _dozwoloneRole = lista.Value,
        };
    }

    /// <summary>Właściciel firmy zatwierdza prośbę biura i ustala sufit ról (zgoda klienta).</summary>
    public Result ZatwierdzPrzezKlienta(string klientNazwa, IEnumerable<DozwolonaRola> role, DateTimeOffset teraz)
    {
        if (Status != StatusPowiazania.Zadane)
        {
            return Error.Conflict("powiazanie.nieoczekuje_na_klienta", "Powiązanie nie oczekuje na zgodę firmy.");
        }

        var lista = Normalizuj(role);
        if (lista.IsFailure)
        {
            return lista.Error;
        }

        _dozwoloneRole = lista.Value;
        KlientNazwa = klientNazwa;
        ZgodaKlientaO = teraz;
        Status = StatusPowiazania.Aktywne;
        return Result.Success();
    }

    /// <summary>Biuro akceptuje zaproszenie od właściciela firmy (zgoda biura).</summary>
    public Result AkceptujPrzezBiuro(string biuroNazwa, DateTimeOffset teraz)
    {
        if (Status != StatusPowiazania.ZaproszoneBiuro)
        {
            return Error.Conflict("powiazanie.nieoczekuje_na_biuro", "Powiązanie nie oczekuje na akceptację biura.");
        }

        BiuroNazwa = biuroNazwa;
        ZgodaBiuraO = teraz;
        Status = StatusPowiazania.Aktywne;
        return Result.Success();
    }

    /// <summary>Zmiana sufitu ról po stronie klienta (wymaga kontekstu tenanta klienta).</summary>
    public Result UstawDozwoloneRole(IEnumerable<DozwolonaRola> role)
    {
        if (Status == StatusPowiazania.Odwolane)
        {
            return Error.Conflict("powiazanie.odwolane", "Powiązanie zostało odwołane.");
        }

        var lista = Normalizuj(role);
        if (lista.IsFailure)
        {
            return lista.Error;
        }

        _dozwoloneRole = lista.Value;
        return Result.Success();
    }

    /// <summary>Odwołanie przez dowolną stronę — natychmiast kończy dostęp (rozstrzygane przy każdym żądaniu).</summary>
    public Result Odwolaj(StronaPowiazania strona, UserId user, DateTimeOffset teraz)
    {
        if (Status == StatusPowiazania.Odwolane)
        {
            return Error.Conflict("powiazanie.odwolane", "Powiązanie zostało już odwołane.");
        }

        Status = StatusPowiazania.Odwolane;
        OdwolanoO = teraz;
        OdwolalStrona = strona;
        OdwolalUser = user.Value;
        return Result.Success();
    }

    private static Result<List<DozwolonaRola>> Normalizuj(IEnumerable<DozwolonaRola> role)
    {
        var lista = role.GroupBy(r => r.RolaId).Select(g => g.First()).ToList();
        return lista.Count is 0 or > MaksymalnaLiczbaRol
            ? Error.Validation("powiazanie.role_niepoprawne", $"Wskaż od 1 do {MaksymalnaLiczbaRol} dozwolonych ról.").WithArgs(("max", MaksymalnaLiczbaRol))
            : lista;
    }
}

/// <summary>Wpis macierzy dostępu: grupa albo osoba z biura ma w firmie klienta daną rolę (rola z tenanta klienta, w sufitie powiązania).</summary>
public sealed class DostepKlienta : AggregateRoot<DostepKlientaId>
{
    private DostepKlienta()
        : base(new DostepKlientaId(Guid.AllBitsSet))
    {
    }

    private DostepKlienta(DostepKlientaId id)
        : base(id)
    {
    }

    public BiuroId BiuroId { get; private set; }

    public TenantId TenantId { get; private set; }

    public PowiazanieId PowiazanieId { get; private set; }

    public TypPodmiotuDostepu PodmiotTyp { get; private set; }

    public Guid PodmiotId { get; private set; }

    public Guid RolaId { get; private set; }

    public UserId PrzyznalUser { get; private set; }

    public DateTimeOffset PrzyznanoO { get; private set; }

    public static DostepKlienta Utworz(
        DostepKlientaId id, PowiazanieBiuroKlient powiazanie, TypPodmiotuDostepu typ, Guid podmiot, Guid rola, UserId przyznal, DateTimeOffset teraz) =>
        new(id)
        {
            BiuroId = powiazanie.BiuroId,
            TenantId = powiazanie.TenantId,
            PowiazanieId = powiazanie.Id,
            PodmiotTyp = typ,
            PodmiotId = podmiot,
            RolaId = rola,
            PrzyznalUser = przyznal,
            PrzyznanoO = teraz,
        };
}
