using MojeKpir.Application.Security;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi;

/// <summary>Opcje importu wyciągów (<c>Wyciagi</c>).</summary>
public sealed class WyciagiOptions
{
    public const string Section = "Wyciagi";

    /// <summary>Maksymalny rozmiar pliku wyciągu w bajtach (domyślnie 5 MiB).</summary>
    public long MaksRozmiarBajtow { get; set; } = 5L * 1024 * 1024;

    /// <summary>Maksymalna liczba transakcji w jednym pliku.</summary>
    public int MaksTransakcji { get; set; } = 20_000;

    /// <summary>Liczba profili CSV na firmę.</summary>
    public int MaksProfili { get; set; } = 30;
}

public interface IImportWyciaguRepository
{
    void Add(ImportWyciagu import);

    void Remove(ImportWyciagu import);

    Task<ImportWyciagu?> GetAsync(ImportWyciaguId id, CancellationToken cancellationToken);

    Task<bool> IstniejeDlaRachunkuAsync(RachunekFirmyId rachunek, CancellationToken cancellationToken);

    /// <summary>Import tego samego pliku (SHA-256) na ten rachunek.</summary>
    Task<ImportWyciagu?> FindBySha256Async(RachunekFirmyId rachunek, string sha256, CancellationToken cancellationToken);

    /// <summary>Ostatni import rachunku z saldem końcowym, którego okres kończy się przed podaną datą (kontrola ciągłości sald).</summary>
    Task<ImportWyciagu?> FindPrecedingAsync(RachunekFirmyId rachunek, DateOnly przed, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImportWyciagu>> ListAsync(RachunekFirmyId? rachunek, int pominiecie, int limit, CancellationToken cancellationToken);
}

/// <summary>Kryteria wyszukiwania transakcji bankowych (wszystkie opcjonalne, łączone koniunkcją).</summary>
public sealed record KryteriaTransakcji(
    ImportWyciaguId? ImportId, RachunekFirmyId? RachunekId, DateOnly? Od, DateOnly? Do, decimal? KwotaOd, decimal? KwotaDo, string? Kierunek, string? Fraza, string? IbanIndeks,
    int Pominiecie, int Limit, StanTransakcji? Stan = null);

public interface ITransakcjaBankowaRepository
{
    void AddRange(IEnumerable<TransakcjaBankowa> transakcje);

    /// <summary>Spośród podanych hashy zwraca te, które już istnieją dla rachunku (deduplikacja między plikami).</summary>
    Task<HashSet<string>> ExistingHashesAsync(RachunekFirmyId rachunek, IReadOnlyCollection<string> hashe, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy, by wykryć kolejną stronę): data malejąco, potem numer w pliku.</summary>
    Task<IReadOnlyList<TransakcjaBankowa>> SearchAsync(KryteriaTransakcji kryteria, CancellationToken cancellationToken);

    /// <summary>Usuwa transakcje importu; <c>false</c>, gdy została choć jedna dopasowana (wtedy operację trzeba wycofać).</summary>
    Task<bool> RemoveForImportAsync(ImportWyciaguId import, CancellationToken cancellationToken);
}

public interface IProfilCsvRepository
{
    void Add(ProfilCsv profil);

    void Remove(ProfilCsv profil);

    Task<ProfilCsv?> GetAsync(ProfilCsvId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProfilCsv>> ListAsync(CancellationToken cancellationToken);
}

internal static class WyciagiSupport
{
    public const string TypWlasciciela = "wyciag";
    public const string PurposeIban = "wyciagi-iban";
    public const string PurposeIbanIndeks = "wyciagi-iban-kontrahenta";

    public static readonly Error ImportNieIstnieje = Error.NotFound("wyciagi.nie_istnieje", "Import wyciągu nie istnieje.");
    public static readonly Error RachunekNieIstnieje = Error.NotFound("wyciagi.rachunek_nie_istnieje", "Rachunek firmy nie istnieje.");
    public static readonly Error ProfilNieIstnieje = Error.NotFound("wyciagi.profil_nie_istnieje", "Profil CSV nie istnieje.");
    public static readonly Error BrakPliku = Error.Validation("wyciagi.brak_pliku", "Brak pliku w żądaniu.");

    public static Error ZaDuzy(long limit) => Error.Validation("wyciagi.za_duzy", $"Plik przekracza maksymalny rozmiar {limit} bajtów.");

    public static EncryptionContext Kontekst(TenantId tenant, Guid transakcjaId) => new(tenant, PurposeIban, transakcjaId.ToString());

    /// <summary>Wczytuje strumień do pamięci z limitem rozmiaru (plik wyciągu jest małym plikiem tekstowym; nigdy nie trafia na dysk w postaci jawnej).</summary>
    public static async Task<Result<byte[]>> CzytajAsync(Stream? strumien, long limit, CancellationToken cancellationToken)
    {
        if (strumien is null)
        {
            return BrakPliku;
        }

        using var bufor = new MemoryStream();
        var blok = new byte[81920];
        int n;
        while ((n = await strumien.ReadAsync(blok, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (bufor.Length + n > limit)
            {
                return ZaDuzy(limit);
            }

            bufor.Write(blok, 0, n);
        }

        return bufor.Length == 0 ? Error.Validation("wyciagi.pusty_plik", "Plik jest pusty.") : bufor.ToArray();
    }
}
