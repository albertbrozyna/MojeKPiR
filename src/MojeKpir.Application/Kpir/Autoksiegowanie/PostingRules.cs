using MojeKpir.Application.Dokumenty;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>
/// Migawka dokumentu przekazywana regułom księgowania — reguły nie znają agregatów, tylko ten kontrakt, więc nowy typ dokumentu
/// (faktura zakupu, korekta, nota, raport fiskalny) to nowa klasa <see cref="IPostingRule"/> z własnym wpisem w danych reguł.
/// <paramref name="Koszty"/> — kwoty w złotych wg pól wzoru księgi, <paramref name="Przedmiot"/> — opis zdarzenia (dokumenty zakupu),
/// <paramref name="DataUjecia"/> — dzień wyliczony przez dokument (korekty zakupu), <paramref name="DowodWewnetrzny"/> — podstawa i dane dowodu własnego,
/// <paramref name="CzescDokumentuId"/> — dokument, którego część przychodu albo kosztu ujmuje się w dniu zapłaty (metoda kasowa).
/// </summary>
public sealed record DokumentDoKsiegowania(
    Guid Id, string Typ, string Agregat, KierunekDokumentu Kierunek, bool CzyKsiegowany, string Numer, DateOnly DataWystawienia, DateOnly? DataSprzedazy, string Waluta,
    decimal Netto, decimal Vat, decimal Brutto, StronaFaktury? Kontrahent, string? NumerKsef,
    KorektaDokumentu? Korekta = null, IReadOnlyDictionary<string, decimal>? Koszty = null, string? Przedmiot = null,
    DateOnly? DataUjecia = null, DowodWewnetrzny? DowodWewnetrzny = null, Guid? CzescDokumentuId = null);

/// <summary>
/// Źródło dokumentów do księgowania (rejestr): zwraca migawkę dokumentu gotowego do ujęcia w księdze albo <c>null</c>, gdy to nie jego dokument.
/// Używane przy ponawianiu odrzuconych księgowań.
/// </summary>
public interface IZrodloDokumentowKsiegowania
{
    Task<DokumentDoKsiegowania?> ZnajdzAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Dane korekty istotne dla księgowania: charakter przyczyny i data zdarzenia dokumentu pierwotnego.</summary>
public sealed record KorektaDokumentu(CharakterPrzyczynyKorekty Charakter, DateOnly DataPierwotna, string KorygowanyNumer, Guid? KorygowanyId = null);

/// <summary>Wejście reguły: wzór księgi na dzień zdarzenia i wpis danych reguły (<c>kpir.reguly_ksiegowania</c>) wybrany dla dokumentu.</summary>
public sealed record KontekstKsiegowania(WzorKpir Wzor, RegulaKsiegowaniaKpir Dane);

/// <summary>Propozycja zapisu roboczego z dokumentu.</summary>
public sealed record PropozycjaWpisuKpir(DaneWpisuKpir Dane);

/// <summary>
/// Reguła księgowania dokumentu do KPiR (PLAN 07a): rozpoznaje dokument, wylicza datę zdarzenia i kwoty w kolumnach wzoru obowiązującego w tym dniu.
/// Rejestracja: skan assembly (także z pluginów). Nie zapisuje nic sama — zapis, idempotencję i okresy zamknięte obsługuje <see cref="AutoksiegowanieDokumentow"/>.
/// </summary>
public interface IPostingRule
{
    /// <summary>Stabilny kod reguły — część klucza idempotencji (dokument, reguła).</summary>
    string Kod { get; }

    /// <summary>
    /// Klucz danych reguły. Zweryfikowanych rekordów nie wolno zmieniać, więc reguła nowego rodzaju dokumentu wnosi własny klucz zamiast dopisywać się
    /// do istniejącej listy.
    /// </summary>
    RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirAutoksiegowanieRuleKeys.RegulyKsiegowania;

    /// <summary>Czy reguła dotyczy dokumentu (np. typ i kierunek).</summary>
    bool Obsluguje(DokumentDoKsiegowania dokument);

    /// <summary>Dzień zdarzenia gospodarczego — wzór księgi i słowniki wybierane są na ten dzień.</summary>
    DateOnly DataZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane);

    Result<PropozycjaWpisuKpir> Zaproponuj(DokumentDoKsiegowania dokument, KontekstKsiegowania kontekst);
}

/// <summary>Rejestr reguł księgowania (zduplikowany kod to błąd startu).</summary>
public sealed class RejestrReguKsiegowania
{
    private readonly IReadOnlyList<IPostingRule> _reguly;

    public RejestrReguKsiegowania(IEnumerable<IPostingRule> reguly)
    {
        ArgumentNullException.ThrowIfNull(reguly);
        _reguly = [.. reguly.OrderBy(r => r.Kod, StringComparer.Ordinal)];
        var duplikat = _reguly.GroupBy(r => r.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplikat is not null)
        {
            throw new InvalidOperationException($"Duplikat reguły księgowania '{duplikat.Key}'.");
        }
    }

    public IReadOnlyList<IPostingRule> Wszystkie => _reguly;

    public IPostingRule? Znajdz(string kod) => _reguly.FirstOrDefault(r => string.Equals(r.Kod, kod, StringComparison.Ordinal));

    public IEnumerable<IPostingRule> Dla(DokumentDoKsiegowania dokument) => _reguly.Where(r => r.Obsluguje(dokument));
}
