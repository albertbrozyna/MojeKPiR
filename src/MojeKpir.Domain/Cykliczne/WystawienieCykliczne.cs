using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Cykliczne;

public readonly record struct WystawienieCykliczneId(Guid Value) : IStronglyTypedId;

[EventContract("faktury_cykliczne.invoice_created", 1)]
public sealed record FakturaCyklicznaUtworzona(Guid TenantId, Guid HarmonogramId, Guid FakturaId, DateOnly Termin, string Wynik) : IDomainEvent;

public enum WynikTerminu
{
    /// <summary>Szkic do sprawdzenia w dniu terminu albo przygotowany wcześniej na życzenie.</summary>
    Szkic = 1,

    /// <summary>Faktura wystawiona przez automat.</summary>
    Wystawiona = 2,

    /// <summary>Szkic po czasie: program nie działał w dniu terminu, więc o wystawieniu decyduje człowiek.</summary>
    ZaleglySzkic = 3,
    Pominiety = 4,
}

/// <summary>
/// Rozliczony termin harmonogramu. Jeden na termin (unikalność w bazie), więc równoległe przebiegi i restart nie dadzą drugiej faktury; wpis jest niezmienny.
/// </summary>
public sealed class WystawienieCykliczne : AggregateRoot<WystawienieCykliczneId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUwagi = 100;

    private WystawienieCykliczne()
        : base(new WystawienieCykliczneId(Guid.AllBitsSet))
    {
    }

    private WystawienieCykliczne(WystawienieCykliczneId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public HarmonogramFakturId HarmonogramId { get; private set; }

    public DateOnly Termin { get; private set; }

    public DateOnly DataWystawienia { get; private set; }

    public DateOnly OkresOd { get; private set; }

    public DateOnly OkresDo { get; private set; }

    public WynikTerminu Wynik { get; private set; }

    /// <summary>Faktura powstała z terminu; szkic mógł zostać później usunięty.</summary>
    public Guid? FakturaId { get; private set; }

    public decimal? Brutto { get; private set; }

    public string? Waluta { get; private set; }

    /// <summary>Kod uwagi, np. dlaczego zamiast faktury powstał szkic albo dlaczego nie wysłano wiadomości.</summary>
    public string? Uwaga { get; private set; }

    /// <summary>Kto przygotował fakturę ręcznie albo pominął termin; <c>null</c> — automat.</summary>
    public Guid? UzytkownikId { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static WystawienieCykliczne Pominiety(WystawienieCykliczneId id, HarmonogramFaktur h, TerminFaktury t, Guid? uzytkownik, DateTimeOffset teraz) =>
        Nowe(id, h, t, WynikTerminu.Pominiety, uzytkownik, teraz);

    public static WystawienieCykliczne ZFaktura(
        WystawienieCykliczneId id, HarmonogramFaktur h, TerminFaktury t, WynikTerminu wynik, Guid fakturaId, decimal brutto, string? uwaga, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(t);
        var w = Nowe(id, h, t, wynik, uzytkownik, teraz);
        (w.FakturaId, w.Brutto, w.Waluta, w.Uwaga) = (fakturaId, brutto, h.Tresc.Waluta, uwaga);
        w.Raise(new FakturaCyklicznaUtworzona(h.TenantId.Value, h.Id.Value, fakturaId, t.Termin, wynik.ToString()));
        return w;
    }

    private static WystawienieCykliczne Nowe(WystawienieCykliczneId id, HarmonogramFaktur h, TerminFaktury t, WynikTerminu wynik, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(t);
        return new WystawienieCykliczne(id)
        {
            TenantId = h.TenantId, HarmonogramId = h.Id, Termin = t.Termin, DataWystawienia = t.DataWystawienia, OkresOd = t.OkresOd, OkresDo = t.OkresDo, Wynik = wynik,
            UzytkownikId = uzytkownik, UtworzonoO = teraz,
        };
    }
}
