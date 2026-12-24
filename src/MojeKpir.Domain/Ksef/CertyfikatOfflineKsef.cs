using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct CertyfikatOfflineKsefId(Guid Value) : IStronglyTypedId;

/// <summary>Zdarzenie nie zawiera certyfikatu ani klucza.</summary>
[EventContract("ksef.offline_certificate_set", 1)]
public sealed record CertyfikatOfflineUstawiony(Guid TenantId, string Srodowisko, string NumerSeryjny) : IDomainEvent;

/// <summary>
/// Certyfikat KSeF typu Offline — tylko do podpisu KODU II (art. 106nda ust. 7 ustawy o VAT). Jeden na środowisko; certyfikat z kluczem jest w bazie wyłącznie zaszyfrowany.
/// </summary>
public sealed class CertyfikatOfflineKsef : AggregateRoot<CertyfikatOfflineKsefId>, ITenantOwned
{
    private CertyfikatOfflineKsef()
        : base(new CertyfikatOfflineKsefId(Guid.AllBitsSet))
    {
    }

    private CertyfikatOfflineKsef(CertyfikatOfflineKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    /// <summary>Numer seryjny certyfikatu (szesnastkowo) — część adresu KODU II.</summary>
    public string NumerSeryjny { get; private set; } = string.Empty;

    [Wrazliwe]
    public string PoswiadczenieZaszyfrowane { get; private set; } = string.Empty;

    public OpisPoswiadczeniaKsef Opis { get; private set; } = new(string.Empty, null, null, null);

    public DateTimeOffset ZmienionoO { get; private set; }

    public static CertyfikatOfflineKsef Utworz(CertyfikatOfflineKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko) => new(id) { TenantId = tenantId, Srodowisko = srodowisko };

    public Result Ustaw(string numerSeryjny, string poswiadczenieZaszyfrowane, OpisPoswiadczeniaKsef opis, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(numerSeryjny);
        ArgumentException.ThrowIfNullOrWhiteSpace(poswiadczenieZaszyfrowane);
        ArgumentNullException.ThrowIfNull(opis);
        if (Waznosc(opis, teraz) is { IsFailure: true } blad)
        {
            return Error.Validation(blad.Error.Code, blad.Error.Message, new Dictionary<string, string[]> { ["certyfikat"] = [blad.Error.Message] });
        }

        (NumerSeryjny, PoswiadczenieZaszyfrowane, Opis, ZmienionoO) = (numerSeryjny, poswiadczenieZaszyfrowane, opis, teraz);
        Raise(new CertyfikatOfflineUstawiony(TenantId.Value, Srodowisko.ToString(), numerSeryjny));
        return Result.Success();
    }

    /// <summary>Czy certyfikatem wolno teraz podpisywać.</summary>
    public Result Wazny(DateTimeOffset teraz) => Waznosc(Opis, teraz);

    /// <summary>Re-szyfrowanie po rotacji klucza firmy.</summary>
    public void PodmienSzyfrogram(string poswiadczenieZaszyfrowane)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poswiadczenieZaszyfrowane);
        PoswiadczenieZaszyfrowane = poswiadczenieZaszyfrowane;
    }

    private static Result Waznosc(OpisPoswiadczeniaKsef opis, DateTimeOffset teraz) =>
        opis.WazneDo is not { } koniec || koniec <= teraz ? Error.BusinessRule("ksef.certyfikat_wygasl", "Certyfikat stracił ważność.")
        : opis.WazneOd is not { } poczatek || poczatek > teraz ? Error.BusinessRule("ksef.certyfikat_jeszcze_niewazny", "Certyfikat nie jest jeszcze ważny.")
        : Result.Success();
}
