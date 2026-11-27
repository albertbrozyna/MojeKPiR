using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Identity;

/// <summary>Jednorazowy token odświeżający; przechowywany wyłącznie jako hash SHA-256 (nieprzezroczysty sekret u klienta).</summary>
public sealed class RefreshToken : Entity<RefreshTokenId>
{
    private RefreshToken()
        : base(new RefreshTokenId(Guid.AllBitsSet))
    {
    }

    internal RefreshToken(RefreshTokenId id, string hash, DateTimeOffset wydano, DateTimeOffset wygasaO)
        : base(id)
    {
        Hash = hash;
        Wydano = wydano;
        WygasaO = wygasaO;
    }

    public string Hash { get; private set; } = string.Empty;

    public DateTimeOffset Wydano { get; private set; }

    public DateTimeOffset WygasaO { get; private set; }

    public DateTimeOffset? Wykorzystano { get; private set; }

    public RefreshTokenId? ZastapionyPrzez { get; private set; }

    internal void OznaczWykorzystany(DateTimeOffset teraz, RefreshTokenId nastepny)
    {
        Wykorzystano = teraz;
        ZastapionyPrzez = nastepny;
    }
}
