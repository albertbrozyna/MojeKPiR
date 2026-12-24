using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct PolaczenieKsefId(Guid Value) : IStronglyTypedId;

/// <summary>Zdarzenie nie zawiera poświadczenia ani jego odcisku.</summary>
[EventContract("ksef.connection_configured", 1)]
public sealed record PolaczenieKsefSkonfigurowane(Guid TenantId, string Srodowisko, string Metoda) : IDomainEvent;

/// <summary>Środowiska KSeF 2.0 (<c>srodowiska.md</c>). Skutek prawny ma wyłącznie <see cref="Produkcja"/>.</summary>
public enum SrodowiskoKsef
{
    Test = 1,
    Demo = 2,
    Produkcja = 3,
}

public enum MetodaKsef
{
    Token = 1,
    Certyfikat = 2,
}

public enum StatusPolaczeniaKsef
{
    /// <summary>Zapisane, jeszcze niesprawdzone.</summary>
    Nowe = 1,
    Dziala = 2,
    Blad = 3,
}

/// <summary>To, co wolno pokazać o poświadczeniu: skrócony odcisk i — dla certyfikatu — podmiot oraz okres ważności.</summary>
public sealed record OpisPoswiadczeniaKsef(string Odcisk, string? Podmiot, DateTimeOffset? WazneOd, DateTimeOffset? WazneDo);

/// <summary>Połączenie firmy z KSeF: jedno środowisko, jedno poświadczenie. Poświadczenie jest w bazie wyłącznie zaszyfrowane.</summary>
public sealed class PolaczenieKsef : AggregateRoot<PolaczenieKsefId>, ITenantOwned
{
    public const int MaksOpisuBledu = 500;

    private PolaczenieKsef()
        : base(new PolaczenieKsefId(Guid.AllBitsSet))
    {
    }

    private PolaczenieKsef(PolaczenieKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    public MetodaKsef Metoda { get; private set; }

    /// <summary>NIP, w którego imieniu program działa w KSeF (kontekst uwierzytelnienia).</summary>
    public string Nip { get; private set; } = string.Empty;

    [Wrazliwe]
    public string PoswiadczenieZaszyfrowane { get; private set; } = string.Empty;

    public OpisPoswiadczeniaKsef Poswiadczenie { get; private set; } = new(string.Empty, null, null, null);

    public StatusPolaczeniaKsef Status { get; private set; }

    public DateTimeOffset? SprawdzonoO { get; private set; }

    public string? OpisBledu { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static PolaczenieKsef Utworz(PolaczenieKsefId id, TenantId tenantId) => new(id) { TenantId = tenantId };

    public Result Skonfiguruj(SrodowiskoKsef srodowisko, MetodaKsef metoda, string nip, string poswiadczenieZaszyfrowane, OpisPoswiadczeniaKsef opis, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poswiadczenieZaszyfrowane);
        ArgumentNullException.ThrowIfNull(opis);
        if (SharedKernel.Identyfikatory.Nip.Create(nip) is { IsFailure: true } blad)
        {
            return blad.Error;
        }

        if (opis.WazneDo is { } koniec && koniec <= teraz)
        {
            return Error.Validation("ksef.certyfikat_wygasl", "Certyfikat stracił ważność.", new Dictionary<string, string[]> { ["certyfikat"] = ["Certyfikat stracił ważność."] });
        }

        (Srodowisko, Metoda, Nip, PoswiadczenieZaszyfrowane, Poswiadczenie) = (srodowisko, metoda, nip.Trim(), poswiadczenieZaszyfrowane, opis);
        (Status, SprawdzonoO, OpisBledu, ZmienionoO) = (StatusPolaczeniaKsef.Nowe, null, null, teraz);
        Raise(new PolaczenieKsefSkonfigurowane(TenantId.Value, srodowisko.ToString(), metoda.ToString()));
        return Result.Success();
    }

    /// <summary>Wynik uwierzytelnienia; <paramref name="blad"/> — opis zwrócony przez KSeF albo kod błędu sieci.</summary>
    public void ZapiszSprawdzenie(string? blad, DateTimeOffset teraz)
    {
        Status = blad is null ? StatusPolaczeniaKsef.Dziala : StatusPolaczeniaKsef.Blad;
        OpisBledu = TekstKsef.Skroc(blad, MaksOpisuBledu);
        SprawdzonoO = teraz;
    }

    /// <summary>Re-szyfrowanie po rotacji klucza — treść poświadczenia się nie zmienia.</summary>
    public void PodmienSzyfrogram(string poswiadczenieZaszyfrowane)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poswiadczenieZaszyfrowane);
        PoswiadczenieZaszyfrowane = poswiadczenieZaszyfrowane;
    }
}

internal static class TekstKsef
{
    public static string? Skroc(string? tekst, int maks) =>
        string.IsNullOrWhiteSpace(tekst) ? null : tekst.Trim() is var t && t.Length <= maks ? t : t[..maks];
}
