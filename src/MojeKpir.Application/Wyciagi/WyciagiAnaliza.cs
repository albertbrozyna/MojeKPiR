using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Application.Wyciagi.Parsing;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi;

/// <summary>Wiersz po analizie: transakcja z pliku, ujednolicona waluta i IBAN, hash deduplikacji i flaga duplikatu.</summary>
internal sealed record WierszAnalizy(int Lp, ParsedTransaction Transakcja, string Waluta, string? IbanZnormalizowany, string Hash, bool Duplikat);

/// <summary>Wynik analizy pliku wyciągu (wspólny dla podglądu i zatwierdzenia). Nic nie jest zapisywane.</summary>
internal sealed record AnalizaWyciagu(
    string ParserKod, string Sha256, string Waluta, DateOnly OkresOd, DateOnly OkresDo, decimal? SaldoPoczatkowe, decimal? SaldoKoncowe,
    IReadOnlyList<WierszAnalizy> Wiersze, IReadOnlyList<string> Ostrzezenia, ImportWyciagu? IstniejacyImport);

/// <summary>
/// Analiza pliku: wybór parsera (jawny lub autodetekcja), parsowanie, zgodność rachunku (indeks ślepy IBAN) i waluty, hash deduplikacji
/// (SHA-256 kanonicznej postaci + numer wystąpienia w pliku), wykrycie duplikatów względem wcześniejszych importów, kontrola sald
/// (zgodność w pliku oraz ciągłość z poprzednim importem rachunku).
/// </summary>
internal sealed class AnalizatorWyciagow(
    RejestrParserowWyciagow parsery, ITransakcjaBankowaRepository transakcje, IImportWyciaguRepository importy, IBlindIndexer indexer, ITenantContext tenant,
    IOptions<WyciagiOptions> options)
{
    public async Task<Result<AnalizaWyciagu>> AnalizujAsync(
        RachunekFirmy rachunek, ReadOnlyMemory<byte> tresc, string? parserKod, MapowanieCsv? profil, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rachunek);
        var sha = Convert.ToHexStringLower(SHA256.HashData(tresc.Span));
        var wybrany = string.IsNullOrWhiteSpace(parserKod) ? parsery.Wykryj(tresc.Span[..Math.Min(tresc.Length, 8192)]) : parsery.Znajdz(parserKod);
        if (wybrany is null)
        {
            return string.IsNullOrWhiteSpace(parserKod)
                ? Error.Validation("wyciagi.nieznany_format", "Nie rozpoznano formatu pliku — wskaż parser (np. csv z profilem, mt940, camt053).")
                : Error.Validation("wyciagi.nieznany_parser", $"Nieznany parser „{parserKod}”.");
        }

        if (wybrany.WymagaProfilu && profil is null)
        {
            return Error.Validation("wyciagi.profil_wymagany", $"Parser „{wybrany.Kod}” wymaga profilu mapowania kolumn.");
        }

        Result<ParsedStatement> wynik;
        try
        {
            wynik = wybrany.Parsuj(tresc, new ParserOptions(profil));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Parser (także z pluginu) nie może zrzucić żądania; szczegóły wyjątku (mogą zawierać dane) nie wracają do klienta.
            return Error.Validation("wyciagi.parsowanie", "Nie udało się odczytać pliku w wybranym formacie.");
        }

        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var w = wynik.Value;
        if (w.Transakcje.Count == 0)
        {
            return Error.Validation("wyciagi.pusty", "Plik nie zawiera żadnych transakcji.");
        }

        if (w.Transakcje.Count > options.Value.MaksTransakcji)
        {
            return Error.Validation("wyciagi.za_duzo_transakcji", $"Plik zawiera więcej niż {options.Value.MaksTransakcji} transakcji.");
        }

        var tenantId = tenant.Current;
        if (tenantId is null)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var numer = ParserSupport.NormalizujRachunek(w.NumerRachunku);
        if (numer is not null && Domain.SharedKernel.Identyfikatory.Iban.Create(numer).IsSuccess)
        {
            var indeks = await indexer.ComputeAsync(numer, Firmy.RachunkiSupport.PurposeIndeks, tenantId, cancellationToken).ConfigureAwait(false);
            if (indeks != rachunek.IbanIndeks)
            {
                return Error.Validation("wyciagi.rachunek_niezgodny", "Numer rachunku w pliku nie zgadza się z wybranym rachunkiem firmy.");
            }
        }

        if (w.Waluta is not null && !string.Equals(w.Waluta, rachunek.Waluta, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("wyciagi.waluta_niezgodna", $"Waluta wyciągu ({w.Waluta}) różni się od waluty rachunku ({rachunek.Waluta}).");
        }

        var ostrzezenia = w.Ostrzezenia.ToList();
        var uporzadkowane = UstalKolejnosc(w, ostrzezenia, out var saldoPocz, out var saldoKonc);
        var wiersze = new List<WierszAnalizy>(uporzadkowane.Count);
        var wystapienia = new Dictionary<string, int>(StringComparer.Ordinal);
        var lp = 0;
        foreach (var t in uporzadkowane)
        {
            lp++;
            var waluta = t.Waluta?.ToUpperInvariant() ?? rachunek.Waluta;
            if (!string.Equals(waluta, rachunek.Waluta, StringComparison.Ordinal))
            {
                return Error.Validation("wyciagi.waluta_niezgodna", $"Transakcja {lp}: waluta {waluta} różni się od waluty rachunku ({rachunek.Waluta}).");
            }

            if (t.Kwota == 0m)
            {
                return Error.Validation("wyciagi.parsowanie", $"Transakcja {lp}: kwota zerowa.");
            }

            var iban = ParserSupport.NormalizujRachunek(t.KontrahentIban);
            var klucz = string.Create(
                CultureInfo.InvariantCulture,
                $"{t.DataKsiegowania:yyyy-MM-dd}|{t.DataOperacji:yyyy-MM-dd}|{t.Kwota:0.########}|{waluta}|{iban}|{Normalizuj(t.KontrahentNazwa)}|{Normalizuj(t.Tytul)}|{Normalizuj(t.Referencja)}");
            wystapienia[klucz] = wystapienia.GetValueOrDefault(klucz) + 1;
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"v1|{klucz}|{wystapienia[klucz]}")));
            wiersze.Add(new WierszAnalizy(lp, t, waluta, iban, hash, false));
        }

        var istniejace = await transakcje.ExistingHashesAsync(rachunek.Id, [.. wiersze.Select(x => x.Hash)], cancellationToken).ConfigureAwait(false);
        var oznaczone = wiersze.Select(x => istniejace.Contains(x.Hash) ? x with { Duplikat = true } : x).ToList();

        var od = w.OkresOd ?? oznaczone.Min(x => x.Transakcja.DataKsiegowania);
        var @do = w.OkresDo ?? oznaczone.Max(x => x.Transakcja.DataKsiegowania);
        if (saldoPocz is not null && saldoKonc is not null)
        {
            var suma = oznaczone.Sum(x => x.Transakcja.Kwota);
            if (saldoPocz + suma != saldoKonc)
            {
                ostrzezenia.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Niezgodność sald: saldo początkowe {saldoPocz:0.00} + suma transakcji {suma:0.00} = {saldoPocz + suma:0.00}, a saldo końcowe w pliku to {saldoKonc:0.00}."));
            }
        }

        if (saldoPocz is not null)
        {
            var poprzedni = await importy.FindPrecedingAsync(rachunek.Id, od, cancellationToken).ConfigureAwait(false);
            if (poprzedni?.SaldoKoncowe is { } poprzednieSaldo && poprzednieSaldo != saldoPocz)
            {
                ostrzezenia.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Brak ciągłości sald: saldo początkowe {saldoPocz:0.00} różni się od salda końcowego poprzedniego importu {poprzednieSaldo:0.00} (okres do {poprzedni.OkresDo:yyyy-MM-dd})."));
            }
        }

        var istniejacyImport = await importy.FindBySha256Async(rachunek.Id, sha, cancellationToken).ConfigureAwait(false);
        return new AnalizaWyciagu(wybrany.Kod, sha, rachunek.Waluta, od, @do, saldoPocz, saldoKonc, oznaczone, ostrzezenia, istniejacyImport);
    }

    /// <summary>
    /// Gdy wszystkie wiersze niosą saldo po operacji (CSV), a salda wyciągu nie są podane: wyprowadza je z łańcucha sald (kolejność chronologiczna lub
    /// odwrotna — wtedy odwraca listę). Niespójny łańcuch to ostrzeżenie. W pozostałych przypadkach kolejność z pliku jest zachowana.
    /// </summary>
    private static List<ParsedTransaction> UstalKolejnosc(ParsedStatement w, List<string> ostrzezenia, out decimal? pocz, out decimal? konc)
    {
        pocz = w.SaldoPoczatkowe;
        konc = w.SaldoKoncowe;
        var lista = w.Transakcje.ToList();
        if (pocz is not null || konc is not null || lista.Any(t => t.SaldoPo is null) || lista.Count == 0)
        {
            return lista;
        }

        if (Lancuch(lista))
        {
            pocz = lista[0].SaldoPo - lista[0].Kwota;
            konc = lista[^1].SaldoPo;
            return lista;
        }

        var odwrocona = Enumerable.Reverse(lista).ToList();
        if (Lancuch(odwrocona))
        {
            pocz = odwrocona[0].SaldoPo - odwrocona[0].Kwota;
            konc = odwrocona[^1].SaldoPo;
            return odwrocona;
        }

        ostrzezenia.Add("Salda w kolumnie salda nie tworzą spójnego łańcucha (brak ciągłości między wierszami pliku).");
        return lista;
    }

    private static bool Lancuch(List<ParsedTransaction> lista)
    {
        for (var i = 1; i < lista.Count; i++)
        {
            if (lista[i - 1].SaldoPo + lista[i].Kwota != lista[i].SaldoPo)
            {
                return false;
            }
        }

        return true;
    }

    private static string Normalizuj(string? s) =>
        string.IsNullOrWhiteSpace(s) ? string.Empty : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}
