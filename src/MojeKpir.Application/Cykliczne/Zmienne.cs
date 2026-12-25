using System.Globalization;
using System.Text.RegularExpressions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Cykliczne;

namespace MojeKpir.Application.Cykliczne;

/// <summary>Dane jednej faktury do podstawienia; <see cref="Jezyk"/> to tłumacz w języku faktury.</summary>
public sealed record KontekstZmiennych(TerminFaktury Termin, DateOnly DataWystawienia, int Numer, ITranslator Jezyk);

/// <summary>
/// Zmienna w nazwie pozycji i uwagach, zapisywana jako <c>{kod}</c>. Nowa zmienna = nowa klasa zarejestrowana w kontenerze (także w pluginie);
/// opis dla użytkownika pod kluczem <c>cykliczne.zmienna.{kod}</c>.
/// </summary>
public interface IZmiennaFaktury
{
    string Kod { get; }

    string Wartosc(KontekstZmiennych kontekst);
}

internal sealed class ZmiennaMiesiac : IZmiennaFaktury
{
    public string Kod => "miesiac";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Jezyk.Culture.DateTimeFormat.GetMonthName(kontekst.Termin.OkresOd.Month);
}

internal sealed class ZmiennaNumerMiesiaca : IZmiennaFaktury
{
    public string Kod => "miesiac_nr";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Termin.OkresOd.Month.ToString("00", CultureInfo.InvariantCulture);
}

internal sealed class ZmiennaKwartal : IZmiennaFaktury
{
    public string Kod => "kwartal";

    public string Wartosc(KontekstZmiennych kontekst) => (((kontekst.Termin.OkresOd.Month - 1) / 3) + 1).ToString(CultureInfo.InvariantCulture);
}

internal sealed class ZmiennaRok : IZmiennaFaktury
{
    public string Kod => "rok";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Termin.OkresOd.Year.ToString(CultureInfo.InvariantCulture);
}

internal sealed class ZmiennaOkres : IZmiennaFaktury
{
    public string Kod => "okres";

    public string Wartosc(KontekstZmiennych kontekst) => $"{kontekst.Jezyk.FormatDate(kontekst.Termin.OkresOd)}–{kontekst.Jezyk.FormatDate(kontekst.Termin.OkresDo)}";
}

internal sealed class ZmiennaOkresOd : IZmiennaFaktury
{
    public string Kod => "okres_od";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Jezyk.FormatDate(kontekst.Termin.OkresOd);
}

internal sealed class ZmiennaOkresDo : IZmiennaFaktury
{
    public string Kod => "okres_do";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Jezyk.FormatDate(kontekst.Termin.OkresDo);
}

internal sealed class ZmiennaNumer : IZmiennaFaktury
{
    public string Kod => "nr";

    public string Wartosc(KontekstZmiennych kontekst) => kontekst.Numer.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Rejestr zmiennych i podstawianie. Nieznana zmienna to błąd przy zapisie, a nie tekst w klamrach na fakturze.</summary>
public sealed partial class RejestrZmiennych(IEnumerable<IZmiennaFaktury> zmienne)
{
    private readonly Dictionary<string, IZmiennaFaktury> _zmienne = zmienne.GroupBy(z => z.Kod, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public IReadOnlyCollection<string> Kody => _zmienne.Keys;

    public IReadOnlyList<string> Nieznane(string? tekst) =>
        [.. Wzorzec().Matches(tekst ?? string.Empty).Select(m => m.Groups[1].Value).Where(k => !_zmienne.ContainsKey(k)).Distinct(StringComparer.Ordinal)];

    public string? Podstaw(string? tekst, KontekstZmiennych kontekst) =>
        tekst is null ? null : Wzorzec().Replace(tekst, m => _zmienne.TryGetValue(m.Groups[1].Value, out var z) ? z.Wartosc(kontekst) : m.Value);

    [GeneratedRegex(@"\{([A-Za-z][A-Za-z0-9_]{0,39})\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Wzorzec();
}
