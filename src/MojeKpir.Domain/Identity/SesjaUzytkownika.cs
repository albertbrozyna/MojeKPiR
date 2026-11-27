using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Identity;

/// <summary>
/// Sesja użytkownika = rodzina refresh tokenów (ADR-013). Refresh jest jednorazowy; ponowne użycie wykorzystanego
/// tokenu unieważnia całą sesję. Absolutny limit życia sesji (<see cref="WygasaO"/>) nie jest przedłużany rotacją.
/// </summary>
public sealed class SesjaUzytkownika : AggregateRoot<SesjaId>
{
    public const int MaksymalnaDlugoscNazwy = 100;

    private readonly List<RefreshToken> _tokeny = [];

    private SesjaUzytkownika()
        : base(new SesjaId(Guid.AllBitsSet))
    {
    }

    private SesjaUzytkownika(SesjaId id)
        : base(id)
    {
    }

    public UserId UserId { get; private set; }

    public KanalSesji Kanal { get; private set; }

    public string Urzadzenie { get; private set; } = string.Empty;

    public string? Nazwa { get; private set; }

    public string? IpUtworzenia { get; private set; }

    public string? IpOstatniegoUzycia { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset OstatnioUzyto { get; private set; }

    public DateTimeOffset WygasaO { get; private set; }

    /// <summary>Metody uwierzytelnienia sesji (<c>pwd</c>, <c>mfa</c>) rozdzielone przecinkiem — przenoszone do kolejnych access tokenów.</summary>
    public string Amr { get; private set; } = "pwd";

    /// <summary>Chwila ostatniego silnego uwierzytelnienia (logowanie lub step-up).</summary>
    public DateTimeOffset AuthTime { get; private set; }

    public bool Odwolana { get; private set; }

    public DateTimeOffset? OdwolanoO { get; private set; }

    public IReadOnlyCollection<RefreshToken> Tokeny => _tokeny.AsReadOnly();

    public static (SesjaUzytkownika Sesja, RefreshToken Token) Utworz(
        SesjaId id,
        UserId userId,
        KanalSesji kanal,
        string? urzadzenie,
        string? ip,
        DateTimeOffset teraz,
        TimeSpan zycieSesji,
        RefreshTokenId tokenId,
        string tokenHash,
        TimeSpan zycieTokenu,
        string amr = "pwd")
    {
        var sesja = new SesjaUzytkownika(id)
        {
            UserId = userId,
            Kanal = kanal,
            Urzadzenie = Skroc(urzadzenie, 200) ?? "nieznane",
            IpUtworzenia = Skroc(ip, 45),
            IpOstatniegoUzycia = Skroc(ip, 45),
            UtworzonoO = teraz,
            OstatnioUzyto = teraz,
            WygasaO = teraz + zycieSesji,
            Amr = amr,
            AuthTime = teraz,
        };
        var token = sesja.Wydaj(tokenId, tokenHash, teraz, zycieTokenu);
        return (sesja, token);
    }

    /// <summary>
    /// Rotuje refresh token. Ponowne użycie wykorzystanego tokenu odwołuje sesję i zwraca <c>auth.refresh_reuse_detected</c>
    /// (wołający musi zapisać zmianę mimo porażki).
    /// </summary>
    public Result<RefreshToken> Rotuj(string hashStary, RefreshTokenId nowyId, string hashNowy, DateTimeOffset teraz, TimeSpan zycieTokenu, string? ip)
    {
        var stary = _tokeny.Find(t => string.Equals(t.Hash, hashStary, StringComparison.Ordinal));
        if (stary is null || Odwolana || teraz >= WygasaO || teraz >= stary.WygasaO)
        {
            return Error.Unauthorized("auth.invalid_refresh_token", "Nieprawidłowy lub wygasły token odświeżający.");
        }

        if (stary.Wykorzystano is not null)
        {
            Odwolaj(teraz);
            Raise(new WykrytoPonowneUzycieTokenu(UserId.Value, Id.Value));
            return Error.Unauthorized("auth.refresh_reuse_detected", "Nieprawidłowy lub wygasły token odświeżający.");
        }

        var nowy = Wydaj(nowyId, hashNowy, teraz, zycieTokenu);
        stary.OznaczWykorzystany(teraz, nowyId);
        OstatnioUzyto = teraz;
        IpOstatniegoUzycia = Skroc(ip, 45) ?? IpOstatniegoUzycia;
        return nowy;
    }

    /// <summary>Step-up: odświeża chwilę silnego uwierzytelnienia sesji (i ewentualnie metody).</summary>
    public void PodniesPoziom(string amr, DateTimeOffset teraz)
    {
        Amr = amr;
        AuthTime = teraz;
    }

    public void Odwolaj(DateTimeOffset teraz)
    {
        if (Odwolana)
        {
            return;
        }

        Odwolana = true;
        OdwolanoO = teraz;
    }

    public Result Nazwij(string? nazwa)
    {
        var trimmed = nazwa?.Trim();
        if (trimmed is { Length: > MaksymalnaDlugoscNazwy })
        {
            return Error.Validation("sesja.nazwa_za_dluga", $"Nazwa może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków.");
        }

        Nazwa = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        return Result.Success();
    }

    public bool JestAktywna(DateTimeOffset teraz) => !Odwolana && teraz < WygasaO;

    private RefreshToken Wydaj(RefreshTokenId id, string hash, DateTimeOffset teraz, TimeSpan zycie)
    {
        var wygasa = teraz + zycie;
        var token = new RefreshToken(id, hash, teraz, wygasa < WygasaO ? wygasa : WygasaO);
        _tokeny.Add(token);
        return token;
    }

    private static string? Skroc(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : (value.Length <= max ? value : value[..max]);
}
