using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace MojeKpir.Application.Tlumaczenia;

/// <summary>
/// Własny, minimalny podzbiór ICU MessageFormat (ADR-064; brak zależności zewnętrznej): <c>{nazwa}</c>, <c>{0}</c>,
/// <c>{n, number[, integer|percent]}</c>, <c>{d, date[, short|long]}</c>, <c>{d, time[, short|long]}</c>,
/// <c>{n, plural, =0{…} one{…} few{…} many{…} other{… #}}</c> (z <c>offset:N</c>), <c>{x, select, a{…} other{…}}</c>;
/// apostrof cytuje tylko przed <c>{ } #</c> (<c>''</c> = apostrof). Nigdy nie rzuca: błąd składni lub brak argumentu daje tekst bez zmian / <c>{nazwa}</c>.
/// </summary>
public sealed class MessageFormat(PluralRuleRegistry plurals)
{
    private const int MaxDepth = 8;
    private static readonly ConcurrentDictionary<string, Node[]?> Cache = new(StringComparer.Ordinal);

    /// <summary>Formatuje szablon; <paramref name="language"/> wybiera reguły liczby mnogiej, <paramref name="culture"/> format liczb i dat.</summary>
    public string Format(string template, IReadOnlyDictionary<string, object?>? args, string language, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(culture);
        if (template.IndexOf('{', StringComparison.Ordinal) < 0 && template.IndexOf('\'', StringComparison.Ordinal) < 0)
        {
            return template;
        }

        var nodes = Cache.GetOrAdd(template, static t => Parse(t));
        if (nodes is null)
        {
            return template;
        }

        var sb = new StringBuilder(template.Length + 16);
        try
        {
            Render(nodes, args ?? EmptyArgs, language, culture, null, sb, 0);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            return template;
        }

        return sb.ToString();
    }

    /// <summary>Zamienia argumenty pozycyjne na nazwane <c>"0"</c>, <c>"1"</c>… (dla <c>{0}</c>).</summary>
    public static IReadOnlyDictionary<string, object?> Positional(object?[]? args)
    {
        if (args is null or { Length: 0 })
        {
            return EmptyArgs;
        }

        var map = new Dictionary<string, object?>(args.Length, StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            map[i.ToString(CultureInfo.InvariantCulture)] = args[i];
        }

        return map;
    }

    private static readonly IReadOnlyDictionary<string, object?> EmptyArgs = new Dictionary<string, object?>(0);

    // ---------- Render ----------

    private void Render(Node[] nodes, IReadOnlyDictionary<string, object?> args, string language, CultureInfo culture, decimal? hash, StringBuilder sb, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        foreach (var node in nodes)
        {
            switch (node)
            {
                case TextNode t:
                    sb.Append(t.Text);
                    break;
                case HashNode:
                    sb.Append(hash is { } h ? h.ToString("#,##0.###", culture) : "#");
                    break;
                case ArgNode a:
                    if (!args.TryGetValue(a.Name, out var value))
                    {
                        sb.Append('{').Append(a.Name).Append('}');
                        break;
                    }

                    sb.Append(FormatValue(value, a.Type, a.Style, culture));
                    break;
                case PluralNode p:
                    RenderPlural(p, args, language, culture, sb, depth);
                    break;
                case SelectNode s:
                    if (!args.TryGetValue(s.Name, out var selector))
                    {
                        sb.Append('{').Append(s.Name).Append('}');
                        break;
                    }

                    var key = Convert.ToString(selector, CultureInfo.InvariantCulture) ?? string.Empty;
                    if (s.Options.TryGetValue(key, out var chosen) || s.Options.TryGetValue("other", out chosen))
                    {
                        Render(chosen, args, language, culture, hash, sb, depth + 1);
                    }

                    break;
            }
        }
    }

    private void RenderPlural(PluralNode p, IReadOnlyDictionary<string, object?> args, string language, CultureInfo culture, StringBuilder sb, int depth)
    {
        if (!args.TryGetValue(p.Name, out var value) || !TryDecimal(value, out var number))
        {
            sb.Append('{').Append(p.Name).Append('}');
            return;
        }

        var shifted = number - p.Offset;
        Node[]? chosen = null;
        if (p.Options.TryGetValue("=" + number.ToString("0.############################", CultureInfo.InvariantCulture), out var exact))
        {
            chosen = exact;
        }
        else
        {
            var abs = Math.Abs(shifted);
            var scale = (decimal.GetBits(abs)[3] >> 16) & 0xFF;
            var operands = new PluralOperands((long)decimal.Truncate(abs), scale);
            var category = plurals.Select(language, operands);
            if (!p.Options.TryGetValue(category, out chosen) && !p.Options.TryGetValue("other", out chosen))
            {
                return;
            }
        }

        Render(chosen, args, language, culture, shifted, sb, depth + 1);
    }

    private static string FormatValue(object? value, string? type, string? style, CultureInfo culture)
    {
        if (value is null)
        {
            return string.Empty;
        }

        switch (type)
        {
            case "number":
                if (TryDecimal(value, out var d))
                {
                    return style switch
                    {
                        "integer" => d.ToString("#,##0", culture),
                        "percent" => d.ToString("P0", culture),
                        _ => d.ToString("#,##0.###", culture),
                    };
                }

                break;
            case "date":
                return style switch
                {
                    "long" => FormatDateTime(value, "D", culture),
                    _ => FormatDateTime(value, "d", culture),
                };
            case "time":
                return style switch
                {
                    "long" => FormatDateTime(value, "T", culture),
                    _ => FormatDateTime(value, "t", culture),
                };
        }

        return value switch
        {
            IFormattable f => f.ToString(null, culture),
            _ => value.ToString() ?? string.Empty,
        };
    }

    private static string FormatDateTime(object value, string format, CultureInfo culture) => value switch
    {
        DateOnly d => d.ToString(format is "t" or "T" ? "d" : format, culture),
        TimeOnly t => t.ToString(format is "d" or "D" ? "t" : format, culture),
        DateTime dt => dt.ToString(format, culture),
        DateTimeOffset dto => dto.ToString(format, culture),
        IFormattable f => f.ToString(null, culture),
        _ => value.ToString() ?? string.Empty,
    };

    private static bool TryDecimal(object? value, out decimal number)
    {
        switch (value)
        {
            case decimal d:
                number = d;
                return true;
            case int or long or short or byte or sbyte or ushort or uint or ulong:
                number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return true;
            case double or float:
                var asDouble = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsFinite(asDouble) && Math.Abs(asDouble) < 1e15)
                {
                    number = (decimal)asDouble;
                    return true;
                }

                break;
            case string s when decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed):
                number = parsed;
                return true;
        }

        number = 0;
        return false;
    }

    // ---------- Parsowanie ----------

    private abstract record Node;

    private sealed record TextNode(string Text) : Node;

    private sealed record HashNode : Node;

    private sealed record ArgNode(string Name, string? Type, string? Style) : Node;

    private sealed record PluralNode(string Name, decimal Offset, Dictionary<string, Node[]> Options) : Node;

    private sealed record SelectNode(string Name, Dictionary<string, Node[]> Options) : Node;

    private static Node[]? Parse(string template)
    {
        try
        {
            var parser = new Parser(template);
            return parser.ParseTop();
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed class Parser(string s)
    {
        private int _pos;

        public Node[] ParseTop()
        {
            var nodes = ParseNodes(false, false, 0);
            if (_pos < s.Length)
            {
                throw new FormatException("Nadmiarowy nawias.");
            }

            return nodes;
        }

        private Node[] ParseNodes(bool nested, bool inPlural, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new FormatException("Zbyt głębokie zagnieżdżenie.");
            }

            var nodes = new List<Node>();
            var text = new StringBuilder();

            void Flush()
            {
                if (text.Length > 0)
                {
                    nodes.Add(new TextNode(text.ToString()));
                    text.Clear();
                }
            }

            while (_pos < s.Length)
            {
                var c = s[_pos];
                if (c == '\'')
                {
                    var next = _pos + 1 < s.Length ? s[_pos + 1] : '\0';
                    if (next == '\'')
                    {
                        text.Append('\'');
                        _pos += 2;
                    }
                    else if (next is '{' or '}' || (inPlural && next == '#'))
                    {
                        _pos++;
                        while (_pos < s.Length)
                        {
                            if (s[_pos] == '\'')
                            {
                                if (_pos + 1 < s.Length && s[_pos + 1] == '\'')
                                {
                                    text.Append('\'');
                                    _pos += 2;
                                    continue;
                                }

                                _pos++;
                                break;
                            }

                            text.Append(s[_pos++]);
                        }
                    }
                    else
                    {
                        text.Append('\'');
                        _pos++;
                    }
                }
                else if (c == '{')
                {
                    Flush();
                    nodes.Add(ParseArgument(inPlural, depth));
                }
                else if (c == '}')
                {
                    if (nested)
                    {
                        break;
                    }

                    throw new FormatException("Nadmiarowy nawias zamykający.");
                }
                else if (c == '#' && inPlural)
                {
                    Flush();
                    nodes.Add(new HashNode());
                    _pos++;
                }
                else
                {
                    text.Append(c);
                    _pos++;
                }
            }

            Flush();
            return [.. nodes];
        }

        private Node ParseArgument(bool inPlural, int depth)
        {
            _pos++; // '{'
            var name = ReadUntil(',', '}').Trim();
            if (name.Length == 0)
            {
                throw new FormatException("Pusta nazwa argumentu.");
            }

            if (Peek() == '}')
            {
                _pos++;
                return new ArgNode(name, null, null);
            }

            _pos++; // ','
            var type = ReadUntil(',', '}').Trim();
            string? style = null;
            if (Peek() == ',')
            {
                _pos++;
                if (type is "plural" or "select")
                {
                    return ParseOptions(name, type == "plural", inPlural, depth);
                }

                style = ReadUntil('}').Trim();
            }

            Expect('}');
            if (type is "plural" or "select")
            {
                throw new FormatException("Brak opcji.");
            }

            return new ArgNode(name, type, style.AsNullIfEmpty());
        }

        private Node ParseOptions(string name, bool plural, bool outerPlural, int depth)
        {
            var options = new Dictionary<string, Node[]>(StringComparer.Ordinal);
            decimal offset = 0;
            while (true)
            {
                SkipWhitespace();
                if (Peek() == '}')
                {
                    _pos++;
                    break;
                }

                var selector = ReadUntilWhitespaceOr('{');
                if (selector.Length == 0)
                {
                    throw new FormatException("Brak selektora.");
                }

                if (plural && selector.StartsWith("offset:", StringComparison.Ordinal))
                {
                    offset = decimal.Parse(selector[7..], NumberStyles.Number, CultureInfo.InvariantCulture);
                    continue;
                }

                SkipWhitespace();
                Expect('{');
                options[selector] = ParseNodes(true, plural || outerPlural, depth + 1);
                Expect('}');
            }

            if (!options.ContainsKey("other"))
            {
                throw new FormatException("Brak opcji 'other'.");
            }

            return plural ? new PluralNode(name, offset, options) : new SelectNode(name, options);
        }

        private char Peek() => _pos < s.Length ? s[_pos] : '\0';

        private void Expect(char c)
        {
            if (Peek() != c)
            {
                throw new FormatException($"Oczekiwano '{c}'.");
            }

            _pos++;
        }

        private void SkipWhitespace()
        {
            while (_pos < s.Length && char.IsWhiteSpace(s[_pos]))
            {
                _pos++;
            }
        }

        private string ReadUntil(params char[] stops)
        {
            var start = _pos;
            while (_pos < s.Length && Array.IndexOf(stops, s[_pos]) < 0)
            {
                _pos++;
            }

            if (_pos >= s.Length)
            {
                throw new FormatException("Nieoczekiwany koniec szablonu.");
            }

            return s[start.._pos];
        }

        private string ReadUntilWhitespaceOr(char stop)
        {
            var start = _pos;
            while (_pos < s.Length && s[_pos] != stop && !char.IsWhiteSpace(s[_pos]) && s[_pos] != '}')
            {
                _pos++;
            }

            return s[start.._pos];
        }
    }
}

internal static class MessageFormatStringExtensions
{
    public static string? AsNullIfEmpty(this string? value) => string.IsNullOrEmpty(value) ? null : value;
}
