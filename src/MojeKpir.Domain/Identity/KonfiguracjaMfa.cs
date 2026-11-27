using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Identity;

public readonly record struct MfaId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Drugi składnik TOTP użytkownika: zaszyfrowany sekret, ochrona przed ponownym użyciem kodu z tego samego kroku czasowego,
/// kody odzyskiwania (hashe, jednorazowe) i blokada po serii błędnych kodów.
/// </summary>
public sealed class KonfiguracjaMfa : AggregateRoot<MfaId>
{
    public const int MaksymalnaLiczbaBledow = 5;
    public static readonly TimeSpan CzasBlokady = TimeSpan.FromMinutes(15);

    private List<string> _kodyOdzyskiwania = [];

    private KonfiguracjaMfa()
        : base(new MfaId(Guid.AllBitsSet))
    {
    }

    private KonfiguracjaMfa(MfaId id)
        : base(id)
    {
    }

    public UserId UserId { get; private set; }

    /// <summary>Sekret TOTP zaszyfrowany (format ADR-018; AAD: cel <c>mfa-totp</c>, rekord = UserId).</summary>
    [Wrazliwe]
    public string SekretZaszyfrowany { get; private set; } = string.Empty;

    public bool Potwierdzona { get; private set; }

    /// <summary>Ostatni zaakceptowany krok czasowy TOTP; kod z tego lub wcześniejszego kroku jest odrzucany.</summary>
    public long OstatniKrok { get; private set; }

    public int BledneProby { get; private set; }

    public DateTimeOffset? BlokadaDo { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public int PozostaleKodyOdzyskiwania => _kodyOdzyskiwania.Count;

    public static KonfiguracjaMfa Rozpocznij(MfaId id, UserId userId, string sekretZaszyfrowany, DateTimeOffset teraz) =>
        new(id) { UserId = userId, SekretZaszyfrowany = sekretZaszyfrowany, UtworzonoO = teraz };

    /// <summary>Ponowne rozpoczęcie konfiguracji (niepotwierdzonej) z nowym sekretem.</summary>
    public Result PodmienSekret(string sekretZaszyfrowany)
    {
        if (Potwierdzona)
        {
            return Error.Conflict("mfa.juz_wlaczone", "Uwierzytelnianie dwuskładnikowe jest już włączone.");
        }

        SekretZaszyfrowany = sekretZaszyfrowany;
        OstatniKrok = 0;
        return Result.Success();
    }

    public bool JestZablokowana(DateTimeOffset teraz) => BlokadaDo is { } until && teraz < until;

    /// <summary>Rejestruje poprawny kod TOTP z danego kroku; kod z już użytego kroku jest odrzucany.</summary>
    public Result UzyjKodu(long krok, DateTimeOffset teraz)
    {
        if (JestZablokowana(teraz))
        {
            return Error.Unauthorized("mfa.kod_niepoprawny", "Nieprawidłowy kod.");
        }

        if (krok <= OstatniKrok)
        {
            return ZarejestrujBlad(teraz);
        }

        OstatniKrok = krok;
        BledneProby = 0;
        BlokadaDo = null;
        return Result.Success();
    }

    /// <summary>Błędny kod (lub zablokowane konto): licznik i blokada po <see cref="MaksymalnaLiczbaBledow"/> próbach; odpowiedź zawsze taka sama.</summary>
    public Result ZarejestrujBlad(DateTimeOffset teraz)
    {
        if (!JestZablokowana(teraz))
        {
            BledneProby++;
            if (BledneProby >= MaksymalnaLiczbaBledow)
            {
                BlokadaDo = teraz + CzasBlokady;
                BledneProby = 0;
            }
        }

        return Error.Unauthorized("mfa.kod_niepoprawny", "Nieprawidłowy kod.");
    }

    public Result Potwierdz(long krok, IEnumerable<string> hasheKodowOdzyskiwania, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(hasheKodowOdzyskiwania);
        if (Potwierdzona)
        {
            return Error.Conflict("mfa.juz_wlaczone", "Uwierzytelnianie dwuskładnikowe jest już włączone.");
        }

        var uzycie = UzyjKodu(krok, teraz);
        if (uzycie.IsFailure)
        {
            return uzycie;
        }

        Potwierdzona = true;
        _kodyOdzyskiwania = [.. hasheKodowOdzyskiwania];
        return Result.Success();
    }

    public void UstawKodyOdzyskiwania(IEnumerable<string> hashe)
    {
        ArgumentNullException.ThrowIfNull(hashe);
        _kodyOdzyskiwania = [.. hashe];
    }

    /// <summary>Zużywa kod odzyskiwania (jednorazowy); zły kod zwiększa licznik błędów.</summary>
    public Result UzyjKoduOdzyskiwania(string hash, DateTimeOffset teraz)
    {
        if (JestZablokowana(teraz) || !_kodyOdzyskiwania.Remove(hash))
        {
            return ZarejestrujBlad(teraz);
        }

        BledneProby = 0;
        BlokadaDo = null;
        return Result.Success();
    }

    public void ZmienSekret(string sekretZaszyfrowany) => SekretZaszyfrowany = sekretZaszyfrowany;
}
