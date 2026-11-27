using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Tenancy;

/// <summary>Zaproszenie do tenanta: jednorazowe, wygasające, związane z konkretnym e-mailem; token przechowywany jako hash.</summary>
public sealed class Zaproszenie : AggregateRoot<ZaproszenieId>, ITenantOwned
{
    private Zaproszenie()
        : base(new ZaproszenieId(Guid.AllBitsSet))
    {
    }

    private Zaproszenie(ZaproszenieId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Znormalizowany (wielkie litery) adres zaproszonego.</summary>
    public string Email { get; private set; } = string.Empty;

    public RolaId Rola { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset WygasaO { get; private set; }

    public StatusZaproszenia Status { get; private set; }

    public UserId ZaproszonoPrzez { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Zaproszenie Utworz(
        ZaproszenieId id, TenantId tenantId, string email, RolaId rola, string tokenHash, UserId zaproszonoPrzez, DateTimeOffset teraz, TimeSpan zycie) =>
        new(id)
        {
            TenantId = tenantId,
            Email = NormalizujEmail(email),
            Rola = rola,
            TokenHash = tokenHash,
            ZaproszonoPrzez = zaproszonoPrzez,
            UtworzonoO = teraz,
            WygasaO = teraz + zycie,
            Status = StatusZaproszenia.Oczekujace,
        };

    public static string NormalizujEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToUpperInvariant();
    }

    /// <summary>Akceptacja tylko przez zalogowanego użytkownika z potwierdzonym tym samym e-mailem; jednorazowa.</summary>
    public Result Akceptuj(string emailUzytkownika, bool emailPotwierdzony, DateTimeOffset teraz)
    {
        if (Status != StatusZaproszenia.Oczekujace || teraz >= WygasaO)
        {
            return Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");
        }

        if (!emailPotwierdzony || NormalizujEmail(emailUzytkownika) != Email)
        {
            // Nie ujawniamy, na jaki adres wystawiono zaproszenie.
            return Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");
        }

        Status = StatusZaproszenia.Zaakceptowane;
        return Result.Success();
    }

    public Result Odrzuc(string emailUzytkownika, DateTimeOffset teraz)
    {
        if (Status != StatusZaproszenia.Oczekujace || teraz >= WygasaO || NormalizujEmail(emailUzytkownika) != Email)
        {
            return Error.NotFound("zaproszenie.nie_znaleziono", "Nie znaleziono zaproszenia.");
        }

        Status = StatusZaproszenia.Odrzucone;
        return Result.Success();
    }

    public Result Anuluj()
    {
        if (Status != StatusZaproszenia.Oczekujace)
        {
            return Error.Conflict("zaproszenie.nieaktywne", "Zaproszenie nie jest już aktywne.");
        }

        Status = StatusZaproszenia.Anulowane;
        return Result.Success();
    }
}
