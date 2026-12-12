using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parsing;

/// <summary>Jedna transakcja odczytana z pliku (kwota ze znakiem; waluta <c>null</c> = waluta rachunku).</summary>
public sealed record ParsedTransaction(
    DateOnly DataKsiegowania, DateOnly? DataOperacji, decimal Kwota, string? Waluta, string? KontrahentNazwa, string? KontrahentIban, string? Tytul, string? Referencja, decimal? SaldoPo);

/// <summary>Wyciąg odczytany z pliku: opcjonalny numer rachunku, waluta, salda i transakcje w kolejności z pliku. Ostrzeżenia parsera wymagają potwierdzenia przy zatwierdzeniu.</summary>
public sealed record ParsedStatement(
    string? NumerRachunku, string? Waluta, DateOnly? OkresOd, DateOnly? OkresDo, decimal? SaldoPoczatkowe, decimal? SaldoKoncowe,
    IReadOnlyList<ParsedTransaction> Transakcje, IReadOnlyList<string> Ostrzezenia);

/// <summary>Opcje parsowania: profil mapowania dla CSV (inne parsery go ignorują).</summary>
public sealed record ParserOptions(MapowanieCsv? Profil);

/// <summary>
/// Parser formatu wyciągu bankowego. Nowy bank/format = nowa klasa implementująca ten interfejs (także w pluginie — wykrywana skanowaniem assembly,
/// bez edycji rdzenia). Parser jest czystą funkcją bajtów: nie zna bazy, tenanta ani sieci, nie wykonuje formuł i nie rozwija encji XML.
/// </summary>
public interface IStatementParser
{
    /// <summary>Stabilny kod (np. <c>mt940</c>); unikalny w rejestrze.</summary>
    string Kod { get; }

    string Nazwa { get; }

    /// <summary>Czy parser wymaga profilu mapowania (CSV).</summary>
    bool WymagaProfilu { get; }

    /// <summary>Heurystyka autodetekcji po początku pliku; parsery wymagające profilu zwracają <c>false</c>.</summary>
    bool CzyObsluguje(ReadOnlySpan<byte> poczatek);

    /// <summary>Parsuje plik; niepoprawny format to <see cref="Error"/> z kodem <c>wyciagi.parsowanie</c> (wiersze z numerem linii, bez treści danych).</summary>
    Result<ParsedStatement> Parsuj(ReadOnlyMemory<byte> tresc, ParserOptions options);
}

/// <summary>Rejestr parserów zbudowany z wszystkich <see cref="IStatementParser"/> (kody unikalne).</summary>
public sealed class RejestrParserowWyciagow
{
    private readonly Dictionary<string, IStatementParser> _parsery;

    public RejestrParserowWyciagow(IEnumerable<IStatementParser> parsery)
    {
        ArgumentNullException.ThrowIfNull(parsery);
        _parsery = new Dictionary<string, IStatementParser>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in parsery)
        {
            if (!_parsery.TryAdd(p.Kod, p))
            {
                throw new InvalidOperationException($"Parser wyciągów '{p.Kod}' jest zarejestrowany więcej niż raz.");
            }
        }
    }

    public IReadOnlyCollection<IStatementParser> Wszystkie => _parsery.Values;

    public IStatementParser? Znajdz(string? kod) => kod is not null && _parsery.TryGetValue(kod.Trim(), out var p) ? p : null;

    /// <summary>Pierwszy parser, który rozpoznaje plik (bez parserów wymagających profilu); <c>null</c>, gdy żaden.</summary>
    public IStatementParser? Wykryj(ReadOnlySpan<byte> poczatek)
    {
        foreach (var p in _parsery.Values.Where(p => !p.WymagaProfilu).OrderBy(p => p.Kod, StringComparer.Ordinal))
        {
            if (p.CzyObsluguje(poczatek))
            {
                return p;
            }
        }

        return null;
    }
}

/// <summary>Narzędzia wspólne parserów: kwoty, daty, numery rachunków, limity.</summary>
public static class ParserSupport
{
    public const int MaksLinii = 50_000;

    public static Error Blad(string opis) => Error.Validation("wyciagi.parsowanie", opis);

    public static string UsunBom(string tekst) => tekst.Length > 0 && tekst[0] == '﻿' ? tekst[1..] : tekst;

    /// <summary>Kwota z separatorem dziesiętnym przecinkiem lub kropką (bez separatora tysięcy).</summary>
    public static bool TryKwota(string? text, char separatorDziesietny, out decimal wynik)
    {
        wynik = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var czysty = new string([.. text.Where(c => !char.IsWhiteSpace(c) && c != ' ')]);
        var tysiace = separatorDziesietny == ',' ? '.' : ',';
        czysty = czysty.Replace(tysiace.ToString(), string.Empty, StringComparison.Ordinal).Replace(separatorDziesietny, '.');
        if (czysty.EndsWith('-') && czysty.Length > 1)
        {
            czysty = "-" + czysty[..^1];
        }

        return czysty.Length <= 24
            && decimal.TryParse(czysty, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out wynik)
            && Math.Abs(wynik) < 1_000_000_000_000m;
    }

    /// <summary>Normalizuje numer rachunku: bez spacji i myślników, wielkie litery, 26 cyfr → PL + NRB; zwraca <c>null</c>, gdy to nie wygląda na numer rachunku.</summary>
    public static string? NormalizujRachunek(string? numer)
    {
        if (string.IsNullOrWhiteSpace(numer))
        {
            return null;
        }

        var t = new string([.. numer.Where(c => char.IsLetterOrDigit(c))]).ToUpperInvariant();
        if (t.Length == 26 && t.All(char.IsAsciiDigit))
        {
            t = "PL" + t;
        }

        return t.Length is >= 10 and <= 34 && t.All(c => char.IsAsciiLetterOrDigit(c)) ? t : null;
    }

    public static string Maskuj(string iban) => iban.Length <= 6 ? "**" : $"{iban[..2]}**…{iban[^4..]}";
}
