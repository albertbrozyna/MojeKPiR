using System.Globalization;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

public enum StronaUzgodnienia
{
    Sprzedaz = 1,
    Zakupy = 2,
}

public enum WagaRoznicy
{
    /// <summary>Trzeba coś zrobić przed rozliczeniem okresu.</summary>
    Blad = 1,

    /// <summary>Warto sprawdzić.</summary>
    Ostrzezenie = 2,

    /// <summary>Nic nie trzeba robić.</summary>
    Informacja = 3,
}

/// <summary>Obiekt, którego dotyczy różnica. Litera jest częścią identyfikatora różnicy w API.</summary>
public enum ObiektRoznicy
{
    Faktura = 'f',
    SprzedazKsef = 's',
    ZakupKsef = 'k',
    DokumentZakupu = 'z',
}

/// <summary>
/// Porównywana wartość po obu stronach. <paramref name="Pole"/> — klucz nazwy (<c>ksef.roznica_pole.*</c>), <paramref name="Typ"/> — typ z <see cref="FieldTypes"/>, a wartości mają postać
/// niezależną od języka (data ISO, kwota z kropką).
/// </summary>
public sealed record WartoscRoznicy(string Pole, string Typ, string? Program, string? Ksef)
{
    public static WartoscRoznicy Tekst(string pole, string? program, string? ksef) => new(pole, FieldTypes.Text, program, ksef);

    public static WartoscRoznicy Dzien(string pole, DateOnly? program, DateOnly? ksef) =>
        new(pole, FieldTypes.Date, program?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ksef?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public static WartoscRoznicy Kwota(string pole, decimal? program, decimal? ksef) =>
        new(pole, FieldTypes.Money, program?.ToString("0.00", CultureInfo.InvariantCulture), ksef?.ToString("0.00", CultureInfo.InvariantCulture));
}

/// <summary>
/// Różnica znaleziona przez regułę. <paramref name="DrugiId"/> — druga strona porównania, gdy reguła może znaleźć kilka różnic dla jednego obiektu.
/// </summary>
public sealed record RoznicaKsef(ObiektRoznicy Obiekt, Guid ObiektId, Guid? DrugiId, WagaRoznicy Waga, DateOnly Data, string Numer, IReadOnlyList<WartoscRoznicy> Wartosci)
{
    /// <summary>Wybiera osobną wskazówkę (<c>ksef.roznica.{kod}.rada.{wariant}</c>).</summary>
    public string? Wariant { get; init; }

    public string? NumerKsef { get; init; }

    public string? Kontrahent { get; init; }

    public string? KontrahentNip { get; init; }

    public decimal? Kwota { get; init; }

    public string? Waluta { get; init; }

    /// <summary>Obiekty, do których prowadzą odnośniki.</summary>
    public Guid? FakturaId { get; init; }

    public Guid? WysylkaId { get; init; }

    public Guid? OfflineId { get; init; }

    public Guid? ZakupKsefId { get; init; }

    public Guid? DokumentId { get; init; }

    /// <summary>Drugi dokument zakupu przy podejrzeniu duplikatu.</summary>
    public Guid? DrugiDokumentId { get; init; }

    public static RoznicaKsef Z(ParaSprzedazy p, WagaRoznicy waga, params WartoscRoznicy[] wartosci)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Faktura is { } f
            ? new RoznicaKsef(ObiektRoznicy.Faktura, f.Id.Value, null, waga, f.DataWystawienia, f.Numer ?? string.Empty, wartosci)
            {
                NumerKsef = p.NumerKsef, Kontrahent = f.Nabywca?.Nazwa, KontrahentNip = f.Nabywca?.Nip, Kwota = f.BruttoRazem, Waluta = f.Waluta, FakturaId = f.Id.Value,
                WysylkaId = p.Wysylka?.Id.Value, OfflineId = p.Offline?.Id.Value,
            }
            : new RoznicaKsef(ObiektRoznicy.SprzedazKsef, p.Ksef!.Id.Value, null, waga, p.Ksef.DataWystawienia, p.Ksef.NumerFaktury, wartosci)
            {
                NumerKsef = p.Ksef.NumerKsef, Kontrahent = p.Ksef.NabywcaNazwa, KontrahentNip = p.Ksef.NabywcaId, Kwota = p.Ksef.Brutto, Waluta = p.Ksef.Waluta,
            };
    }

    public static RoznicaKsef Z(FakturaZakupuKsef k, DokumentZakupu? d, WagaRoznicy waga, params WartoscRoznicy[] wartosci)
    {
        ArgumentNullException.ThrowIfNull(k);
        return new RoznicaKsef(ObiektRoznicy.ZakupKsef, k.Id.Value, null, waga, k.DataWystawienia, k.NumerFaktury, wartosci)
        {
            NumerKsef = k.NumerKsef, Kontrahent = k.SprzedawcaNazwa, KontrahentNip = k.SprzedawcaNip, Kwota = k.Brutto, Waluta = k.Waluta, ZakupKsefId = k.Id.Value, DokumentId = d?.Id.Value,
        };
    }
}

/// <summary>
/// Reguła różnicy między KSeF a programem. Rejestr: nowa różnica to nowa klasa w module albo pluginie (wykrywana skanem) i teksty <c>ksef.roznica.{kod}</c>
/// oraz <c>ksef.roznica.{kod}.rada</c>. Reguła tylko czyta — niczego nie zmienia.
/// </summary>
public interface IRegulaRoznicyKsef
{
    /// <summary>Stały kod (<c>[a-z0-9_]</c>), część identyfikatora różnicy i zapisanych wyjaśnień.</summary>
    string Kod { get; }

    StronaUzgodnienia Strona { get; }

    IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst);
}

/// <summary>Reguły w stałej kolejności; powtórzony albo niepoprawny kod to błąd konfiguracji.</summary>
public sealed class RejestrRoznicKsef
{
    public RejestrRoznicKsef(IEnumerable<IRegulaRoznicyKsef> reguly)
    {
        ArgumentNullException.ThrowIfNull(reguly);
        Reguly = [.. reguly.OrderBy(r => r.Strona).ThenBy(r => r.Kod, StringComparer.Ordinal)];
        if (Reguly.FirstOrDefault(r => r.Kod.Length is 0 or > WyjasnienieRoznicyKsef.MaksReguly || !r.Kod.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')) is { } zly)
        {
            throw new InvalidOperationException($"Niepoprawny kod reguły różnicy KSeF '{zly.Kod}'.");
        }

        if (Reguly.GroupBy(r => r.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } dubel)
        {
            throw new InvalidOperationException($"Zduplikowany kod reguły różnicy KSeF '{dubel.Key}'.");
        }
    }

    public IReadOnlyList<IRegulaRoznicyKsef> Reguly { get; }

    public IRegulaRoznicyKsef? Znajdz(string kod) => Reguly.FirstOrDefault(r => r.Kod == kod);
}
