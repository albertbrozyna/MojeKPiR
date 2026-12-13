using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

/// <summary>Plik z żądania wczytany do pamięci (limit rozmiaru) razem z SHA-256 — treść nie jest serializowana (hash żądania idempotentnego liczy się z odcisku).</summary>
public sealed record PlikWymiany(string? Nazwa, string Sha256)
{
    /// <summary>Nazwa pliku bez ścieżki (obsługuje oba separatory — klient może przysłać ścieżkę Windows).</summary>
    private static string BezSciezki(string? nazwa)
    {
        var t = nazwa ?? string.Empty;
        return t[(t.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    /// <summary>Treść pliku — celowo <c>internal</c>: serializator JSON (klucz idempotencji) pomija składowe niepubliczne, więc plik nie trafia do skrótu żądania.</summary>
    internal byte[] Tresc { get; init; } = [];

    /// <summary>Wczytuje strumień z twardym limitem rozmiaru; pusty plik i brak pliku są błędami walidacji.</summary>
    public static async Task<Result<PlikWymiany>> CzytajAsync(Stream? strumien, string? nazwa, long limit, CancellationToken cancellationToken)
    {
        if (strumien is null)
        {
            return WymianaSupport.BrakPliku;
        }

        using var bufor = new MemoryStream();
        var blok = new byte[81920];
        int n;
        while ((n = await strumien.ReadAsync(blok, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (bufor.Length + n > limit)
            {
                return WymianaSupport.ZaDuzy(limit);
            }

            bufor.Write(blok, 0, n);
        }

        if (bufor.Length == 0)
        {
            return Error.Validation("wymiana.pusty_plik", "Plik jest pusty.");
        }

        var bajty = bufor.ToArray();
        return new PlikWymiany(ReguliWymiany.Przytnij(BezSciezki(nazwa), ReguliWymiany.MaksNazwaPliku), Convert.ToHexStringLower(SHA256.HashData(bajty))) { Tresc = bajty };
    }
}

/// <summary>Rejestr encji wymiany (skan assembly, w tym pluginy); zduplikowany albo niepoprawny kod = błąd startu.</summary>
public sealed class RejestrEncjiWymiany
{
    private readonly Dictionary<string, IExchangeEntity> _byCode;

    public RejestrEncjiWymiany(IEnumerable<IExchangeEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        _byCode = new Dictionary<string, IExchangeEntity>(StringComparer.Ordinal);
        foreach (var e in entities)
        {
            if (!ReguliWymiany.KodRegex.IsMatch(e.Code))
            {
                throw new InvalidOperationException($"Niepoprawny kod encji wymiany '{e.Code}'.");
            }

            if (!_byCode.TryAdd(e.Code, e))
            {
                throw new InvalidOperationException($"Zduplikowany kod encji wymiany '{e.Code}'.");
            }
        }
    }

    public IReadOnlyCollection<IExchangeEntity> All => _byCode.Values;

    public IExchangeEntity? Find(string code) => _byCode.GetValueOrDefault(code);
}

/// <summary>Rejestr formatów wymiany (skan assembly, w tym pluginy); zduplikowany albo niepoprawny kod = błąd startu.</summary>
public sealed class RejestrFormatowWymiany
{
    private readonly Dictionary<string, IDataExchangeFormat> _byCode;

    public RejestrFormatowWymiany(IEnumerable<IDataExchangeFormat> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        _byCode = new Dictionary<string, IDataExchangeFormat>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in formats)
        {
            if (!ReguliWymiany.KodRegex.IsMatch(f.Code))
            {
                throw new InvalidOperationException($"Niepoprawny kod formatu wymiany '{f.Code}'.");
            }

            if (!_byCode.TryAdd(f.Code, f))
            {
                throw new InvalidOperationException($"Zduplikowany kod formatu wymiany '{f.Code}'.");
            }
        }
    }

    public IReadOnlyCollection<IDataExchangeFormat> All => [.. _byCode.Values.OrderBy(f => f.Code, StringComparer.Ordinal)];

    public IDataExchangeFormat? Find(string code) => _byCode.GetValueOrDefault(code);

    /// <summary>Format rozpoznany po nazwie pliku i sygnaturze (tylko formaty z odczytem); najpierw rozszerzenie, potem treść.</summary>
    public IDataExchangeFormat? Detect(string? fileName, ReadOnlySpan<byte> content)
    {
        var readable = _byCode.Values.Where(f => f.CanRead).OrderBy(f => f.Code, StringComparer.Ordinal).ToList();
        foreach (var f in readable)
        {
            if (fileName is not null && f.Recognizes(fileName, []) )
            {
                return f;
            }
        }

        foreach (var f in readable)
        {
            if (f.Recognizes(null, content))
            {
                return f;
            }
        }

        return null;
    }
}

public static class WymianaSupport
{
    public static readonly Error BrakPliku = Error.Validation("wymiana.brak_pliku", "Brak pliku w żądaniu.");
    public static readonly Error EncjaNieIstnieje = Error.NotFound("wymiana.encja_nie_istnieje", "Encja wymiany nie istnieje albo brak do niej uprawnień.");
    public static readonly Error FormatNieIstnieje = Error.Validation("wymiana.format_nieznany", "Nieznany format wymiany.");
    public static readonly Error ProfilNieIstnieje = Error.NotFound("wymiana.profil_nie_istnieje", "Profil wymiany nie istnieje.");
    public static readonly Error ImportNieIstnieje = Error.NotFound("wymiana.import_nie_istnieje", "Import nie istnieje.");
    public static readonly Error ZadanieNieIstnieje = Error.NotFound("wymiana.zadanie_nie_istnieje", "Zadanie eksportu nie istnieje.");

    public static Error ZaDuzy(long limit) => Error.Validation("wymiana.za_duzy", $"Plik przekracza maksymalny rozmiar {limit} bajtów.");

    /// <summary>
    /// Encja jest dla użytkownika widoczna, gdy ma uprawnienie odczytu albo zapisu; w przeciwnym razie „nie istnieje” (katalog nie ujawnia się ponad uprawnienia).
    /// </summary>
    public static Result<IExchangeEntity> Znajdz(RejestrEncjiWymiany encje, string kod, EffectivePermissions? permissions, bool wymagajZapisu)
    {
        var entity = encje.Find(kod);
        if (entity is null || permissions is null || !(permissions.Has(entity.ReadPermission) || permissions.Has(entity.WritePermission)))
        {
            return EncjaNieIstnieje;
        }

        if (wymagajZapisu && !permissions.Has(entity.WritePermission))
        {
            return Error.Forbidden("wymiana.brak_uprawnienia_encji", $"Brak uprawnienia {entity.WritePermission} do importu tej encji.");
        }

        return Result<IExchangeEntity>.Success(entity);
    }

    public static Result<IExchangeEntity> ZnajdzDoEksportu(RejestrEncjiWymiany encje, string kod, EffectivePermissions? permissions)
    {
        var entity = encje.Find(kod);
        if (entity is null || permissions is null || !(permissions.Has(entity.ReadPermission) || permissions.Has(entity.WritePermission)))
        {
            return EncjaNieIstnieje;
        }

        return permissions.Has(entity.ReadPermission)
            ? Result<IExchangeEntity>.Success(entity)
            : Error.Forbidden("wymiana.brak_uprawnienia_encji", $"Brak uprawnienia {entity.ReadPermission} do eksportu tej encji.");
    }

    /// <summary>Znormalizowana postać nagłówka do dopasowania aliasów: małe litery bez znaków diakrytycznych i bez znaków niealfanumerycznych.</summary>
    public static string NormalizeHeader(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (c == 'ł' || c == 'Ł')
            {
                sb.Append('l');
            }
            else if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return sb.ToString();
    }

    /// <summary>Propozycja mapowania: nagłówek ↔ klucz, etykieta lub alias pola (po normalizacji); każde pole i kolumna wykorzystane najwyżej raz.</summary>
    public static IReadOnlyDictionary<string, string> Suggest(IReadOnlyList<string> headers, IReadOnlyList<ExchangeField> fields)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            var n = NormalizeHeader(header);
            if (n.Length == 0 || result.ContainsKey(header))
            {
                continue;
            }

            var field = fields.FirstOrDefault(f => !used.Contains(f.Key)
                && (NormalizeHeader(f.Key) == n || NormalizeHeader(f.Label) == n || (f.Aliases?.Any(a => NormalizeHeader(a) == n) ?? false)));
            if (field is not null)
            {
                used.Add(field.Key);
                result[header] = field.Key;
            }
        }

        return result;
    }

    /// <summary>Odcisk importu: SHA-256 pliku + kanoniczne mapowanie + tryb + opcje (ten sam plik z innym mapowaniem to inny import).</summary>
    public static string Odcisk(string fileSha256, string entity, string format, IReadOnlyDictionary<string, string> mapping, string mode, OpcjeFormatu options)
    {
        var sb = new StringBuilder();
        sb.Append(fileSha256).Append('|').Append(entity).Append('|').Append(format).Append('|').Append(mode).Append('|');
        sb.Append(options.Separator).Append('|').Append(options.Kodowanie).Append('|').Append(options.PominWierszy).Append('|').Append(options.MaNaglowek).Append('|')
            .Append(options.FormatDaty).Append('|').Append(options.SeparatorDziesietny).Append('|').Append(options.Arkusz);
        foreach (var (column, field) in mapping.OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append('|').Append(column.ToUpperInvariant()).Append('=').Append(field);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}

/// <summary>Parsowanie wartości komórek (wspólne dla encji): bool, data wg profilu (z awaryjnym ISO), liczba wg profilu.</summary>
public static class ExchangeValues
{
    public static readonly string[] TrueTokens = ["tak", "t", "true", "1", "yes", "y", "x", "prawda"];
    public static readonly string[] FalseTokens = ["nie", "n", "false", "0", "no", "fałsz", "falsz"];

    public static bool? ParseBool(string? text)
    {
        var t = text?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        return TrueTokens.Contains(t) ? true : FalseTokens.Contains(t) ? false : null;
    }

    public static DateOnly? ParseDate(string? text, OpcjeFormatu options)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        if (DateOnly.TryParseExact(t, options.FormatDaty, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            || DateOnly.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
        {
            return d;
        }

        return null;
    }

    public static decimal? ParseDecimal(string? text, OpcjeFormatu options)
    {
        var t = text?.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        var dec = options.SeparatorDziesietny == "," ? ',' : '.';
        var thousands = dec == ',' ? '.' : ',';
        // Tysiące są dopuszczalne tylko, gdy występuje też separator dziesiętny albo grupy po 3 cyfry — inaczej „1.234” w profilu z przecinkiem byłoby błędem.
        t = t.Replace(thousands.ToString(), string.Empty, StringComparison.Ordinal).Replace(dec, '.');
        return decimal.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
