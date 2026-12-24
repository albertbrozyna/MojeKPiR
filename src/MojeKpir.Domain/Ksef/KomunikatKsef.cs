using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct KomunikatKsefId(Guid Value) : IStronglyTypedId;

[EventContract("ksef.outage_recorded", 1)]
public sealed record KomunikatKsefWprowadzony(Guid TenantId, Guid KomunikatId, string Rodzaj, DateOnly Od) : IDomainEvent;

[EventContract("ksef.outage_ended", 1)]
public sealed record KomunikatKsefZakonczony(Guid TenantId, Guid KomunikatId, string Rodzaj, DateOnly Do) : IDomainEvent;

[EventContract("ksef.outage_cancelled", 1)]
public sealed record KomunikatKsefUniewazniony(Guid TenantId, Guid KomunikatId, string Rodzaj) : IDomainEvent;

/// <summary>Zdarzenia ogłaszane przez ministra (art. 106ne ustawy o VAT).</summary>
public enum RodzajKomunikatuKsef
{
    /// <summary>Informacja o okresie niedostępności (ust. 4).</summary>
    Niedostepnosc = 1,

    /// <summary>Awaria ogłoszona w BIP (ust. 1) — tryb awaryjny.</summary>
    Awaria = 2,

    /// <summary>Awaria ogłoszona w środkach społecznego przekazu (ust. 3) — faktur nie przesyła się do KSeF.</summary>
    AwariaCalkowita = 3,
}

/// <summary>
/// Komunikat ministerstwa zapisany przez firmę: podstawa trybu awaryjnego i terminów dosłania. Program sam nie sprawdza komunikatów — odpowiada za nie osoba, która je wpisała,
/// dlatego komunikat ma opis źródła i zostaje w historii także po unieważnieniu.
/// </summary>
public sealed class KomunikatKsef : AggregateRoot<KomunikatKsefId>, ITenantOwned
{
    public const int MaksPodstawy = 500;

    private KomunikatKsef()
        : base(new KomunikatKsefId(Guid.AllBitsSet))
    {
    }

    private KomunikatKsef(KomunikatKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RodzajKomunikatuKsef Rodzaj { get; private set; }

    public DateOnly Od { get; private set; }

    /// <summary>Dzień zakończenia z komunikatu; <c>null</c> — zdarzenie trwa.</summary>
    public DateOnly? Do { get; private set; }

    /// <summary>Numer, adres albo opis komunikatu.</summary>
    public string Podstawa { get; private set; } = string.Empty;

    public bool Uniewazniony { get; private set; }

    public Guid? WprowadzilKto { get; private set; }

    public DateTimeOffset WprowadzonoO { get; private set; }

    public static Result<KomunikatKsef> Wprowadz(
        KomunikatKsefId id, TenantId tenantId, RodzajKomunikatuKsef rodzaj, DateOnly od, DateOnly? doDnia, string podstawa, DateOnly dzis, Guid? kto, DateTimeOffset teraz)
    {
        if (string.IsNullOrWhiteSpace(podstawa))
        {
            return Pole("ksef.komunikat_podstawa", "Podaj numer, adres albo opis komunikatu ministerstwa.", "podstawa");
        }

        if (od > dzis)
        {
            return Pole("ksef.komunikat_przyszly", "Początek nie może być w przyszłości.", "od");
        }

        var k = new KomunikatKsef(id) { TenantId = tenantId, Rodzaj = rodzaj, Od = od, Podstawa = podstawa.Trim(), WprowadzilKto = kto, WprowadzonoO = teraz };
        k.Raise(new KomunikatKsefWprowadzony(tenantId.Value, id.Value, rodzaj.ToString(), od));
        if (doDnia is { } koniec && k.Zakoncz(koniec, dzis) is { IsFailure: true } blad)
        {
            return blad.Error;
        }

        return k;
    }

    /// <summary>Czy dzień mieści się w okresie zdarzenia.</summary>
    public bool Obejmuje(DateOnly dzien) => !Uniewazniony && Od <= dzien && (Do is not { } koniec || koniec >= dzien);

    /// <summary>Zapisuje albo poprawia dzień zakończenia.</summary>
    public Result Zakoncz(DateOnly dzien, DateOnly dzis)
    {
        if (Uniewazniony)
        {
            return Error.BusinessRule("ksef.komunikat_uniewazniony", "Komunikat jest unieważniony.");
        }

        if (dzien < Od || dzien > dzis)
        {
            return Pole("ksef.komunikat_koniec", "Koniec musi przypadać między początkiem a dniem dzisiejszym.", "do");
        }

        if (Do != dzien)
        {
            Do = dzien;
            Raise(new KomunikatKsefZakonczony(TenantId.Value, Id.Value, Rodzaj.ToString(), dzien));
        }

        return Result.Success();
    }

    public Result Uniewaznij()
    {
        if (Uniewazniony)
        {
            return Error.BusinessRule("ksef.komunikat_uniewazniony", "Komunikat jest unieważniony.");
        }

        Uniewazniony = true;
        Raise(new KomunikatKsefUniewazniony(TenantId.Value, Id.Value, Rodzaj.ToString()));
        return Result.Success();
    }

    private static Error Pole(string kod, string opis, string pole) => Error.Validation(kod, opis, new Dictionary<string, string[]> { [pole] = [opis] });
}
