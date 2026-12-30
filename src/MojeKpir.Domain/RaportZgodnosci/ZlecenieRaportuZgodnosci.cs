using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.RaportZgodnosci;

public readonly record struct ZlecenieRaportuZgodnosciId(Guid Value) : IStronglyTypedId;

public enum StatusRaportuZgodnosci
{
    Oczekuje = 0,
    WToku = 1,
    Gotowy = 2,
    Blad = 3,

    /// <summary>Plik usunięty po upływie ważności; zostaje zapis ze skrótami i kluczem podpisu, więc kopia pakietu nadal da się zweryfikować.</summary>
    Wygasl = 4,
}

/// <summary>Reguły pól raportu zgodności (ADR-108).</summary>
public static class ReguliRaportuZgodnosci
{
    public const int MaksSekcji = 64;
    public const int MaksNazwaPliku = 120;

    public static readonly Regex KodSekcji = new("^[a-z][a-z0-9-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}

/// <summary>
/// Zlecenie pakietu dowodowego dla kontroli za okres (ADR-108). Wykonuje je job w tle w kontekście tenanta; gotowy plik ZIP (z manifestem SHA-256 i podpisem HMAC)
/// jest przechowywany w tabeli do upływu <see cref="WygasaO"/>. Klucz podpisu jest owinięty kluczem tenanta i nigdy nie opuszcza serwera.
/// </summary>
public sealed class ZlecenieRaportuZgodnosci : AggregateRoot<ZlecenieRaportuZgodnosciId>, ITenantOwned
{
    private ZlecenieRaportuZgodnosci()
        : base(new ZlecenieRaportuZgodnosciId(Guid.AllBitsSet))
    {
    }

    private ZlecenieRaportuZgodnosci(ZlecenieRaportuZgodnosciId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly DataOd { get; private set; }

    public DateOnly DataDo { get; private set; }

    /// <summary>Kody sekcji do wygenerowania (przecięcie żądania z uprawnieniami zlecającego).</summary>
    public IReadOnlyList<string> Sekcje { get; private set; } = [];

    public StatusRaportuZgodnosci Status { get; private set; }

    public string? Blad { get; private set; }

    /// <summary><c>false</c>, gdy któraś sekcja zakończyła się błędem — pakiet jest wtedy wyraźnie oznaczony jako niekompletny.</summary>
    public bool Kompletny { get; private set; }

    public string? NazwaPliku { get; private set; }

    public long? Rozmiar { get; private set; }

    /// <summary>SHA-256 całego pliku ZIP (hex).</summary>
    public string? Sha256 { get; private set; }

    /// <summary>SHA-256 manifestu (hex) — to, co obejmuje podpis HMAC.</summary>
    public string? ManifestSha256 { get; private set; }

    /// <summary>Hash głowy łańcucha audytu w chwili generowania (hex).</summary>
    public string? HashGlowyAudytu { get; private set; }

    public bool LancuchAudytuPoprawny { get; private set; }

    public int LiczbaPlikow { get; private set; }

    /// <summary>Klucz podpisu zaszyfrowany kluczem tenanta (koperta); bez niego manifestu nie da się zweryfikować.</summary>
    public string? KluczPodpisuZaszyfrowany { get; private set; }

    public byte[]? Tresc { get; private set; }

    public Guid? UtworzylId { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    public DateTimeOffset? WygasaO { get; private set; }

    public static Result<ZlecenieRaportuZgodnosci> Utworz(
        ZlecenieRaportuZgodnosciId id, TenantId tenantId, DateOnly dataOd, DateOnly dataDo, IReadOnlyList<string> sekcje, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(sekcje);
        if (dataOd > dataDo)
        {
            return Error.Validation("raport_zgodnosci.okres", "Data początkowa nie może być późniejsza niż końcowa.");
        }

        if (sekcje.Count == 0 || sekcje.Count > ReguliRaportuZgodnosci.MaksSekcji || sekcje.Any(s => !ReguliRaportuZgodnosci.KodSekcji.IsMatch(s)) || sekcje.Distinct(StringComparer.Ordinal).Count() != sekcje.Count)
        {
            return Error.Validation("raport_zgodnosci.sekcje", "Lista sekcji jest pusta albo niepoprawna.");
        }

        return new ZlecenieRaportuZgodnosci(id)
        {
            TenantId = tenantId, DataOd = dataOd, DataDo = dataDo, Sekcje = [.. sekcje], UtworzylId = uzytkownik, UtworzonoO = teraz, Status = StatusRaportuZgodnosci.Oczekuje,
        };
    }

    /// <summary>Podmiana klucza podpisu po rotacji klucza tenanta (ta sama wartość, nowy szyfrogram).</summary>
    public void PodmienKlucz(string kluczZaszyfrowany) => KluczPodpisuZaszyfrowany = kluczZaszyfrowany;

    public void RozpocznijWToku() => Status = StatusRaportuZgodnosci.WToku;

    public void Zakoncz(WynikRaportuZgodnosci wynik, DateTimeOffset teraz, DateTimeOffset wygasa)
    {
        ArgumentNullException.ThrowIfNull(wynik);
        Status = StatusRaportuZgodnosci.Gotowy;
        NazwaPliku = wynik.NazwaPliku;
        Tresc = wynik.Tresc;
        Rozmiar = wynik.Tresc.LongLength;
        Sha256 = wynik.Sha256;
        ManifestSha256 = wynik.ManifestSha256;
        HashGlowyAudytu = wynik.HashGlowyAudytu;
        LancuchAudytuPoprawny = wynik.LancuchAudytuPoprawny;
        LiczbaPlikow = wynik.LiczbaPlikow;
        Kompletny = wynik.Kompletny;
        KluczPodpisuZaszyfrowany = wynik.KluczPodpisuZaszyfrowany;
        ZakonczonoO = teraz;
        WygasaO = wygasa;
        Blad = null;
    }

    public void Niepowodzenie(string kod, DateTimeOffset teraz, DateTimeOffset wygasa)
    {
        Status = StatusRaportuZgodnosci.Blad;
        Blad = kod.Length <= 200 ? kod : kod[..200];
        ZakonczonoO = teraz;
        WygasaO = wygasa;
        Tresc = null;
        KluczPodpisuZaszyfrowany = null;
    }
}

/// <summary>Wynik udanego generowania zapisywany w agregacie.</summary>
public sealed record WynikRaportuZgodnosci(
    string NazwaPliku, byte[] Tresc, string Sha256, string ManifestSha256, string? HashGlowyAudytu, bool LancuchAudytuPoprawny, int LiczbaPlikow, bool Kompletny,
    string KluczPodpisuZaszyfrowany);
