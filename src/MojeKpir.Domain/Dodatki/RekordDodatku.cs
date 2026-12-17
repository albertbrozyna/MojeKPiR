using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Dodatki;

public readonly record struct RekordDodatkuId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Dokument JSON dodatku (ADR-069): dane pluginu bez migracji bazy. Należy do firmy (filtr tenanta + RLS), jest rozdzielony identyfikatorem
/// dodatku i nazwą kolekcji, ma wersję do optymistycznej współbieżności. Treść waliduje dodatek; agregat pilnuje tylko limitów.
/// </summary>
public sealed class RekordDodatku : AggregateRoot<RekordDodatkuId>, ITenantOwned
{
    public const int MaksDodatek = 64;
    public const int MaksKolekcja = 64;

    private RekordDodatku()
        : base(new RekordDodatkuId(Guid.AllBitsSet))
    {
    }

    private RekordDodatku(RekordDodatkuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Dodatek { get; private set; } = string.Empty;

    public string Kolekcja { get; private set; } = string.Empty;

    /// <summary>Treść (obiekt JSON, kolumna jsonb).</summary>
    public string Dane { get; private set; } = "{}";

    public int Wersja { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static RekordDodatku Utworz(RekordDodatkuId id, TenantId tenantId, string dodatek, string kolekcja, string dane, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dodatek);
        ArgumentException.ThrowIfNullOrWhiteSpace(kolekcja);
        ArgumentException.ThrowIfNullOrWhiteSpace(dane);
        return new RekordDodatku(id)
        {
            TenantId = tenantId, Dodatek = dodatek, Kolekcja = kolekcja, Dane = dane, Wersja = 1, UtworzonoO = teraz, ZmienionoO = teraz,
        };
    }

    /// <summary>Zmienia treść, gdy <paramref name="oczekiwanaWersja"/> jest bieżąca; zwraca <c>false</c> przy konflikcie wersji.</summary>
    public bool Zmien(int oczekiwanaWersja, string dane, DateTimeOffset teraz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dane);
        if (oczekiwanaWersja != Wersja)
        {
            return false;
        }

        Dane = dane;
        Wersja++;
        ZmienionoO = teraz;
        return true;
    }
}
