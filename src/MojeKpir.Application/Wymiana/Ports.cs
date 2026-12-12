using MojeKpir.Application.Security;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

public interface IProfilWymianyRepository
{
    void Add(ProfilWymiany profil);

    void Remove(ProfilWymiany profil);

    Task<ProfilWymiany?> GetAsync(ProfilWymianyId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProfilWymiany>> ListAsync(string? encja, CancellationToken cancellationToken);
}

public interface IImportWymianyRepository
{
    void Add(ImportWymiany import);

    Task<ImportWymiany?> GetAsync(ImportWymianyId id, CancellationToken cancellationToken);

    /// <summary>Import o tym samym odcisku (plik + mapowanie + tryb) dla encji — idempotencja zatwierdzenia.</summary>
    Task<ImportWymiany?> FindByOdciskAsync(string encja, string odcisk, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImportWymiany>> ListAsync(int pominiecie, int limit, CancellationToken cancellationToken);
}

public interface IZadanieEksportuRepository
{
    void Add(ZadanieEksportu zadanie);

    void Remove(ZadanieEksportu zadanie);

    Task<ZadanieEksportu?> GetAsync(ZadanieEksportuId id, CancellationToken cancellationToken);

    /// <summary>Podsumowanie zadania bez pliku wyniku (lekkie odpytywanie statusu).</summary>
    Task<ZadanieEksportuDto?> GetSummaryAsync(ZadanieEksportuId id, CancellationToken cancellationToken);

    /// <summary>Podsumowania zadań (od najnowszych) bez plików wyników.</summary>
    Task<IReadOnlyList<ZadanieEksportuDto>> ListAsync(int pominiecie, int limit, CancellationToken cancellationToken);

    /// <summary>Liczba zadań oczekujących lub w toku (limit aktywnych zleceń na firmę).</summary>
    Task<int> CountActiveAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ZadanieEksportu>> PendingAsync(int take, CancellationToken cancellationToken);

    /// <summary>Usuwa zadania (wraz z plikiem wyniku), których termin ważności minął.</summary>
    Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record KolumnaWymianyDto(string Klucz, string Etykieta, string Typ, bool Wymagane, bool Tozsamosc, bool PoleWlasne, IReadOnlyList<string>? Opcje, string? Podpowiedz);

public sealed record FiltrWymianyDto(string Nazwa, string Etykieta, string Typ, IReadOnlyList<string>? Opcje);

public sealed record EncjaWymianyDto(
    string Kod, string Nazwa, bool Import, bool Eksport, IReadOnlyList<KolumnaWymianyDto> Pola, IReadOnlyList<FiltrWymianyDto> Filtry);

public sealed record FormatWymianyDto(string Kod, string Nazwa, bool Odczyt, bool Zapis, string TypTresci, string Rozszerzenie);

public sealed record LimityWymianyDto(
    long MaksRozmiarBajtow, int MaksWierszy, int MaksKolumn, int MaksWierszyEksportuSynchronicznego, int MaksWierszyEksportu, IReadOnlyList<string> Separatory, IReadOnlyList<string> Kodowania);

public sealed record KatalogWymianyDto(IReadOnlyList<EncjaWymianyDto> Encje, IReadOnlyList<FormatWymianyDto> Formaty, LimityWymianyDto Limity);

public sealed record ProfilWymianyDto(
    Guid Id, string Nazwa, string Encja, string Format, OpcjeFormatu Opcje, IReadOnlyDictionary<string, string> Mapowanie, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-wymiany";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ProfilWymianyDto Z(ProfilWymiany p) => new(p.Id.Value, p.Nazwa, p.Encja, p.Format, p.Opcje, p.Mapowanie, p.UtworzonoO);
}

public sealed record ProfilWymianyDane(string Nazwa, string Encja, string Format, OpcjeFormatu? Opcje, IReadOnlyDictionary<string, string> Mapowanie);

public sealed record ImportWymianyDto(
    Guid Id, string Encja, string Format, string NazwaPliku, string Odcisk, Guid? ProfilId, string Tryb, int Wiersze, int Utworzono, int Zaktualizowano, int Pominieto, int Bledne,
    DateTimeOffset ZaimportowanoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "import-wymiany";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ImportWymianyDto Z(ImportWymiany i) => new(
        i.Id.Value, i.Encja, i.Format, i.NazwaPliku, i.Odcisk, i.ProfilId, i.Tryb, i.Wiersze, i.Utworzono, i.Zaktualizowano, i.Pominieto, i.Bledne, i.ZaimportowanoO);
}

/// <summary>Wynik zatwierdzenia: import (nowy albo istniejący o tym samym odcisku) i flaga powtórzenia.</summary>
public sealed record ZatwierdzonyImportWymianyDto(ImportWymianyDto Import, bool Powtorzony) : IAuditSubject
{
    string IAuditSubject.ResourceType => "import-wymiany";

    string IAuditSubject.ResourceId => Import.Id.ToString();
}

public sealed record WierszBleduDto(int Wiersz, string? Pole, string Kod, string Komunikat);

public sealed record WierszPodgladuDto(int Wiersz, string Akcja, string? Uwaga, IReadOnlyDictionary<string, string?> Wartosci);

public sealed record RaportImportuDto(
    string Encja, string Format, string? Kodowanie, string Tryb, IReadOnlyList<string> Naglowki, IReadOnlyDictionary<string, string> Mapowanie, int LiczbaWierszy, int Nowe, int Aktualizacje,
    int DuplikatyWBazie, int DuplikatyWPliku, int Bledne, int Puste, IReadOnlyList<WierszBleduDto> Bledy, bool BledyObciete, IReadOnlyList<WierszPodgladuDto> Probka,
    IReadOnlyList<string> Ostrzezenia, Guid? PoprzedniImportId, bool MoznaZatwierdzic);

public sealed record RozpoznanyPlikDto(
    string Format, string? Kodowanie, IReadOnlyList<string> Naglowki, int LiczbaKolumn, int LiczbaWierszy, IReadOnlyList<IReadOnlyList<string?>> Probka,
    IReadOnlyDictionary<string, string> SugerowaneMapowanie, string? EncjaZPliku);

public sealed record PlikEksportuDto(string Nazwa, string TypTresci, byte[] Tresc, int Wiersze, string Encja) : IAuditSubject
{
    string IAuditSubject.ResourceType => "eksport-wymiany";

    string IAuditSubject.ResourceId => Encja;
}

public sealed record ZadanieEksportuDto(
    Guid Id, string Encja, string Format, string Status, string? Blad, int? Wiersze, long? Rozmiar, string? NazwaPliku, DateTimeOffset UtworzonoO, DateTimeOffset? ZakonczonoO, DateTimeOffset? WygasaO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "zadanie-eksportu";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ZadanieEksportuDto Z(ZadanieEksportu z) => new(
        z.Id.Value, z.Encja, z.Format, z.Status.ToString().ToLowerInvariant(), z.Blad, z.Wiersze, z.Rozmiar, z.NazwaPliku, z.UtworzonoO, z.ZakonczonoO, z.WygasaO);
}

/// <summary>Parametry zadania eksportu zapisywane przy zleceniu (wersjonowane).</summary>
public sealed record ZlecenieEksportu(int V, Dictionary<string, string?>? Filtry, List<string>? Kolumny);

/// <summary>Port serializacji parametrów zadania (JSON w Infrastructure; Application nie używa System.Text.Json).</summary>
public interface IZlecenieEksportuCodec
{
    string Serializuj(ZlecenieEksportu zlecenie);

    ZlecenieEksportu? Wczytaj(string json);
}
