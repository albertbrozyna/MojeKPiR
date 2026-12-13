using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Biuro;

/// <summary>
/// Biuro rachunkowe: organizacja NAD firmami (ADR-063). Nie jest tenantem danych biznesowych — nie ma <c>tenant_id</c>, a dostęp do niego
/// wynika wyłącznie z aktywnego członkostwa operatora (RLS po <c>app.current_biura</c>).
/// </summary>
public sealed class Biuro : AggregateRoot<BiuroId>
{
    public const int MaksymalnaDlugoscNazwy = 200;

    private Biuro()
        : base(new BiuroId(Guid.AllBitsSet))
    {
    }

    private Biuro(BiuroId id)
        : base(id)
    {
    }

    public string Nazwa { get; private set; } = string.Empty;

    public StatusBiura Status { get; private set; }

    public UserId UtworzonoPrzez { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<Biuro> Utworz(BiuroId id, string? nazwa, UserId utworzonoPrzez, DateTimeOffset teraz)
    {
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("biuro.nazwa_niepoprawna", $"Nazwa biura jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        return new Biuro(id) { Nazwa = trimmed, Status = StatusBiura.Aktywne, UtworzonoPrzez = utworzonoPrzez, UtworzonoO = teraz };
    }

    public Result ZmienNazwe(string? nazwa)
    {
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("biuro.nazwa_niepoprawna", $"Nazwa biura jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        Nazwa = trimmed;
        return Result.Success();
    }
}

/// <summary>Operator biura (konto użytkownika) z rolą biura i przynależnością do grup.</summary>
public sealed class CzlonekBiura : AggregateRoot<CzlonekBiuraId>
{
    private List<Guid> _grupy = [];

    private CzlonekBiura()
        : base(new CzlonekBiuraId(Guid.AllBitsSet))
    {
    }

    private CzlonekBiura(CzlonekBiuraId id)
        : base(id)
    {
    }

    public BiuroId BiuroId { get; private set; }

    public UserId UserId { get; private set; }

    public RolaBiura Rola { get; private set; }

    public StatusCzlonkaBiura Status { get; private set; }

    public DateTimeOffset DolaczonoO { get; private set; }

    public IReadOnlyCollection<Guid> Grupy => _grupy.AsReadOnly();

    public bool JestAktywny => Status == StatusCzlonkaBiura.Aktywny;

    public static CzlonekBiura Utworz(CzlonekBiuraId id, BiuroId biuro, UserId user, RolaBiura rola, IEnumerable<GrupaBiuraId> grupy, DateTimeOffset teraz) =>
        new(id)
        {
            BiuroId = biuro,
            UserId = user,
            Rola = rola,
            Status = StatusCzlonkaBiura.Aktywny,
            DolaczonoO = teraz,
            _grupy = [.. grupy.Select(g => g.Value).Distinct()],
        };

    public void UstawRole(RolaBiura rola) => Rola = rola;

    public void UstawGrupy(IEnumerable<GrupaBiuraId> grupy) => _grupy = [.. grupy.Select(g => g.Value).Distinct()];

    public void UsunZGrupy(GrupaBiuraId grupa) => _grupy.Remove(grupa.Value);

    public void Zawies() => Status = StatusCzlonkaBiura.Zawieszony;

    public void Przywroc() => Status = StatusCzlonkaBiura.Aktywny;
}

public sealed class GrupaBiura : AggregateRoot<GrupaBiuraId>
{
    public const int MaksymalnaDlugoscNazwy = 100;

    private GrupaBiura()
        : base(new GrupaBiuraId(Guid.AllBitsSet))
    {
    }

    private GrupaBiura(GrupaBiuraId id)
        : base(id)
    {
    }

    public BiuroId BiuroId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string? Opis { get; private set; }

    public static Result<GrupaBiura> Utworz(GrupaBiuraId id, BiuroId biuro, string? nazwa, string? opis)
    {
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("grupa.nazwa_niepoprawna", $"Nazwa grupy jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        return new GrupaBiura(id) { BiuroId = biuro, Nazwa = trimmed, Opis = opis?.Trim() };
    }

    public Result Zmien(string? nazwa, string? opis)
    {
        var trimmed = nazwa?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaksymalnaDlugoscNazwy)
        {
            return Error.Validation("grupa.nazwa_niepoprawna", $"Nazwa grupy jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.").WithArgs(("max", MaksymalnaDlugoscNazwy));
        }

        Nazwa = trimmed;
        Opis = opis?.Trim();
        return Result.Success();
    }
}

/// <summary>Zaproszenie operatora do biura (token jako hash; akceptacja przez konto z potwierdzonym tym samym e-mailem).</summary>
public sealed class ZaproszenieBiura : AggregateRoot<ZaproszenieBiuraId>
{
    private List<Guid> _grupy = [];

    private ZaproszenieBiura()
        : base(new ZaproszenieBiuraId(Guid.AllBitsSet))
    {
    }

    private ZaproszenieBiura(ZaproszenieBiuraId id)
        : base(id)
    {
    }

    public BiuroId BiuroId { get; private set; }

    public string Email { get; private set; } = string.Empty;

    public RolaBiura Rola { get; private set; }

    public IReadOnlyCollection<Guid> Grupy => _grupy.AsReadOnly();

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset WygasaO { get; private set; }

    public StatusZaproszeniaBiura Status { get; private set; }

    public UserId ZaproszonoPrzez { get; private set; }

    public Guid? ZaakceptowalUser { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static ZaproszenieBiura Utworz(
        ZaproszenieBiuraId id, BiuroId biuro, string email, RolaBiura rola, IEnumerable<GrupaBiuraId> grupy, string tokenHash, UserId zaproszonoPrzez, DateTimeOffset teraz, TimeSpan zycie) =>
        new(id)
        {
            BiuroId = biuro,
            Email = Tenancy.Zaproszenie.NormalizujEmail(email),
            Rola = rola,
            _grupy = [.. grupy.Select(g => g.Value).Distinct()],
            TokenHash = tokenHash,
            ZaproszonoPrzez = zaproszonoPrzez,
            UtworzonoO = teraz,
            WygasaO = teraz + zycie,
            Status = StatusZaproszeniaBiura.Oczekujace,
        };

    public Result Akceptuj(UserId user, string emailUzytkownika, bool emailPotwierdzony, DateTimeOffset teraz)
    {
        if (Status != StatusZaproszeniaBiura.Oczekujace || teraz >= WygasaO || !emailPotwierdzony || Tenancy.Zaproszenie.NormalizujEmail(emailUzytkownika) != Email)
        {
            return Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");
        }

        Status = StatusZaproszeniaBiura.Zaakceptowane;
        ZaakceptowalUser = user.Value;
        return Result.Success();
    }

    public Result Anuluj()
    {
        if (Status != StatusZaproszeniaBiura.Oczekujace)
        {
            return Error.Conflict("zaproszenie.nieaktywne", "Zaproszenie nie jest już aktywne.");
        }

        Status = StatusZaproszeniaBiura.Anulowane;
        return Result.Success();
    }
}
