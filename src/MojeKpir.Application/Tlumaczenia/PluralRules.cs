namespace MojeKpir.Application.Tlumaczenia;

/// <summary>Operandy reguł liczby mnogiej CLDR: <c>i</c> — część całkowita, <c>v</c> — liczba widocznych cyfr po przecinku.</summary>
public readonly record struct PluralOperands(long I, int V);

/// <summary>Reguła liczby mnogiej dla jednego lub kilku języków (CLDR); nowy język = nowa klasa, rejestrowana skanem assembly.</summary>
public interface IPluralRule
{
    IReadOnlyCollection<string> Languages { get; }

    /// <summary>Kategoria: <c>zero</c>, <c>one</c>, <c>two</c>, <c>few</c>, <c>many</c> lub <c>other</c>.</summary>
    string Select(PluralOperands n);
}

/// <summary>Polski: one (1), few (2–4 poza 12–14), many (0, 1 po 10, 5–9, 12–14), other (ułamki).</summary>
public sealed class PolishPluralRule : IPluralRule
{
    public IReadOnlyCollection<string> Languages { get; } = ["pl"];

    public string Select(PluralOperands n)
    {
        if (n.V != 0)
        {
            return "other";
        }

        var i = n.I;
        if (i == 1)
        {
            return "one";
        }

        var m10 = i % 10;
        var m100 = i % 100;
        if (m10 is >= 2 and <= 4 && m100 is not (>= 12 and <= 14))
        {
            return "few";
        }

        return "many";
    }
}

/// <summary>Języki z podziałem one/other (angielski, niemiecki, holenderski, szwedzki, włoski…): one tylko dla 1 bez ułamka.</summary>
public sealed class OneOtherPluralRule : IPluralRule
{
    public IReadOnlyCollection<string> Languages { get; } = ["en", "de", "nl", "sv", "nb", "da", "it", "es"];

    public string Select(PluralOperands n) => n is { I: 1, V: 0 } ? "one" : "other";
}

/// <summary>Czeski i słowacki: one (1), few (2–4), many (ułamki), other.</summary>
public sealed class CzechPluralRule : IPluralRule
{
    public IReadOnlyCollection<string> Languages { get; } = ["cs", "sk"];

    public string Select(PluralOperands n) => n switch
    {
        { V: not 0 } => "many",
        { I: 1 } => "one",
        { I: >= 2 and <= 4 } => "few",
        _ => "other",
    };
}

/// <summary>Ukraiński i rosyjski: one (…1 poza 11), few (…2–4 poza 12–14), many (reszta liczb całkowitych), other (ułamki).</summary>
public sealed class EastSlavicPluralRule : IPluralRule
{
    public IReadOnlyCollection<string> Languages { get; } = ["uk", "ru"];

    public string Select(PluralOperands n)
    {
        if (n.V != 0)
        {
            return "other";
        }

        var m10 = n.I % 10;
        var m100 = n.I % 100;
        if (m10 == 1 && m100 != 11)
        {
            return "one";
        }

        return m10 is >= 2 and <= 4 && m100 is not (>= 12 and <= 14) ? "few" : "many";
    }
}

/// <summary>Francuski i portugalski: one dla 0 i 1.</summary>
public sealed class ZeroOneOtherPluralRule : IPluralRule
{
    public IReadOnlyCollection<string> Languages { get; } = ["fr", "pt"];

    public string Select(PluralOperands n) => n.I is 0 or 1 ? "one" : "other";
}

/// <summary>Rejestr reguł po języku; język bez reguły ma wyłącznie kategorię <c>other</c> (np. japoński).</summary>
public sealed class PluralRuleRegistry(IEnumerable<IPluralRule> rules)
{
    private readonly Dictionary<string, IPluralRule> _byLanguage = rules
        .SelectMany(r => r.Languages.Select(l => (Language: l, Rule: r)))
        .GroupBy(x => x.Language, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.Last().Rule, StringComparer.OrdinalIgnoreCase);

    public string Select(string language, PluralOperands n)
    {
        var primary = language.Split('-')[0];
        return _byLanguage.TryGetValue(primary, out var rule) ? rule.Select(n) : "other";
    }
}
