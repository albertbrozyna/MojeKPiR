using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Domain.Raporty;

public readonly record struct RaportWlasnyId(Guid Value) : IStronglyTypedId;

public readonly record struct RaportWlasnyWersjaId(Guid Value) : IStronglyTypedId;

/// <summary>Treść zapisywana w wersji: nazwa i opis (teksty wielojęzyczne) oraz definicja jako JSON sprawdzony w Application.</summary>
public sealed record TrescRaportu(LocalizedText Nazwa, LocalizedText Opis, string Definicja);

/// <summary>
/// Raport zdefiniowany przez użytkownika (ADR-102): firmowy (<see cref="UzytkownikId"/> = <c>null</c>) albo osobisty. Agregat pilnuje nazwy, rozmiaru i wersjonowania;
/// definicja nie nadaje uprawnień — źródło i pola są sprawdzane przy każdym uruchomieniu.
/// </summary>
public sealed class RaportWlasny : AggregateRoot<RaportWlasnyId>, ITenantOwned
{
    public const int MaksNazwa = 100;
    public const int MaksOpis = 500;
    public const int MaksRozmiarDefinicji = 64 * 1024;
    public const int MaksWersjiHistorii = 100;
    public const int MaksRaportowWZakresie = 100;

    private RaportWlasny()
        : base(new RaportWlasnyId(Guid.AllBitsSet))
    {
    }

    private RaportWlasny(RaportWlasnyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Właściciel raportu osobistego; <c>null</c> = raport całej firmy.</summary>
    public Guid? UzytkownikId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string Opis { get; private set; } = string.Empty;

    public string Definicja { get; private set; } = "{}";

    public int Wersja { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset ZmienionoO { get; private set; }

    public static Result<(RaportWlasny Raport, RaportWlasnyWersja Migawka)> Utworz(
        RaportWlasnyId id, RaportWlasnyWersjaId wersjaId, TenantId tenantId, Guid? uzytkownikId, TrescRaportu tresc, Guid? autor, DateTimeOffset teraz)
    {
        var r = new RaportWlasny(id) { TenantId = tenantId, UzytkownikId = uzytkownikId, UtworzonoO = teraz };
        var migawka = r.Ustaw(wersjaId, tresc, autor, teraz);
        return migawka.IsFailure ? migawka.Error : (r, migawka.Value);
    }

    /// <summary>Zapisuje nową treść; wymaga zgodnej oczekiwanej wersji. Zwraca migawkę do historii.</summary>
    public Result<RaportWlasnyWersja> Zmien(RaportWlasnyWersjaId wersjaId, int oczekiwanaWersja, TrescRaportu tresc, Guid? autor, DateTimeOffset teraz) =>
        oczekiwanaWersja != Wersja
            ? Error.Conflict("raporty.konflikt_wersji", $"Raport ma już wersję {Wersja} (oczekiwano {oczekiwanaWersja}) — odśwież i spróbuj ponownie.")
                .WithArgs(("wersja", Wersja), ("oczekiwana", oczekiwanaWersja))
            : Ustaw(wersjaId, tresc, autor, teraz);

    /// <summary>Przywraca treść z historii jako nową wersję.</summary>
    public Result<RaportWlasnyWersja> Przywroc(RaportWlasnyWersjaId wersjaId, RaportWlasnyWersja zrodlo, Guid? autor, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(zrodlo);
        return zrodlo.RaportId != Id
            ? Error.NotFound("raporty.wersja_nie_istnieje", "Wersja raportu nie istnieje.")
            : Ustaw(wersjaId, new TrescRaportu(LocalizedText.Parse(zrodlo.Nazwa), LocalizedText.Parse(zrodlo.Opis), zrodlo.Definicja), autor, teraz, zrodlo.Numer);
    }

    private Result<RaportWlasnyWersja> Ustaw(RaportWlasnyWersjaId wersjaId, TrescRaportu tresc, Guid? autor, DateTimeOffset teraz, int? przywroconaWersja = null)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (tresc.Nazwa.Values.Values.All(string.IsNullOrWhiteSpace) || !Poprawny(tresc.Nazwa, MaksNazwa))
        {
            bledy["nazwa"] = [$"Nazwa raportu: 1–{MaksNazwa} znaków, bez znaków sterujących i < >."];
        }

        if (!Poprawny(tresc.Opis, MaksOpis))
        {
            bledy["opis"] = [$"Opis raportu: do {MaksOpis} znaków, bez znaków sterujących i < >."];
        }

        if (string.IsNullOrWhiteSpace(tresc.Definicja) || tresc.Definicja.Length > MaksRozmiarDefinicji)
        {
            bledy["definicja"] = [$"Definicja raportu: do {MaksRozmiarDefinicji / 1024} KB."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("raporty.raport_niepoprawny", "Dane raportu są niepoprawne.", bledy);
        }

        Nazwa = tresc.Nazwa.ToStorage();
        Opis = tresc.Opis.ToStorage();
        Definicja = tresc.Definicja;
        Wersja++;
        ZmienionoO = teraz;
        return RaportWlasnyWersja.Z(wersjaId, this, autor, teraz, przywroconaWersja);
    }

    private static bool Poprawny(LocalizedText tekst, int maks) => tekst.Values.Count <= 20 && tekst.Values.All(p =>
        (p.Key == LocalizedText.NeutralKey || Tlumaczenia.ReguliTlumaczen.PoprawnyKodJezyka(p.Key))
        && p.Value.Length <= maks && !p.Value.Any(char.IsControl) && !p.Value.AsSpan().ContainsAny('<', '>'));
}

/// <summary>Niezmienna migawka raportu (historia i przywracanie).</summary>
public sealed class RaportWlasnyWersja : Entity<RaportWlasnyWersjaId>, ITenantOwned
{
    private RaportWlasnyWersja()
        : base(new RaportWlasnyWersjaId(Guid.AllBitsSet))
    {
    }

    private RaportWlasnyWersja(RaportWlasnyWersjaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RaportWlasnyId RaportId { get; private set; }

    /// <summary>Właściciel raportu (kopia) — kopia zapasowa odtwarza tylko raporty firmowe.</summary>
    public Guid? UzytkownikId { get; private set; }

    public int Numer { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string Opis { get; private set; } = string.Empty;

    public string Definicja { get; private set; } = "{}";

    public Guid? Autor { get; private set; }

    /// <summary>Numer wersji, z której przywrócono treść; <c>null</c> — zwykły zapis.</summary>
    public int? PrzywroconaWersja { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    internal static RaportWlasnyWersja Z(RaportWlasnyWersjaId id, RaportWlasny r, Guid? autor, DateTimeOffset teraz, int? przywroconaWersja) => new(id)
    {
        TenantId = r.TenantId,
        RaportId = r.Id,
        UzytkownikId = r.UzytkownikId,
        Numer = r.Wersja,
        Nazwa = r.Nazwa,
        Opis = r.Opis,
        Definicja = r.Definicja,
        Autor = autor,
        PrzywroconaWersja = przywroconaWersja,
        UtworzonoO = teraz,
    };
}
