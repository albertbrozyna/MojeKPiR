using System.Globalization;
using System.Text;

namespace MojeKpir.Domain.SharedKernel.Tlumaczenia;

/// <summary>
/// Minimalny parser/zapis JSON dla danych tłumaczeń (obiekty, tablice, teksty, liczby, bool, null). Domena i Application nie używają
/// System.Text.Json (testy architektury), a katalogi i etykiety to proste dane. Parsowanie rzuca <see cref="FormatException"/>.
/// Wynik: <c>Dictionary&lt;string, object?&gt;</c>, <c>List&lt;object?&gt;</c>, <c>string</c>, <c>decimal</c>, <c>bool</c>, <c>null</c>.
/// </summary>
public static class MiniJson
{
    private const int MaxDepth = 32;

    public static object? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var reader = new Reader(json);
        reader.SkipWhitespace();
        var value = reader.ReadValue(0);
        reader.SkipWhitespace();
        if (!reader.End)
        {
            throw reader.Error("nadmiarowe znaki po wartości");
        }

        return value;
    }

    /// <summary>Tekst jako literał JSON (bez ucieczki znaków spoza ASCII, z ucieczką znaków sterujących).</summary>
    public static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    /// <summary>Obiekt tekst→tekst jako JSON (jedna linia).</summary>
    public static string WriteObject(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        return "{" + string.Join(',', pairs.Select(p => Quote(p.Key) + ":" + Quote(p.Value))) + "}";
    }

    private sealed class Reader(string text)
    {
        private int _pos;

        public bool End => _pos >= text.Length;

        public FormatException Error(string message) => new($"JSON: {message} (pozycja {_pos}).");

        public void SkipWhitespace()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos]))
            {
                _pos++;
            }
        }

        public object? ReadValue(int depth)
        {
            if (depth > MaxDepth)
            {
                throw Error("zbyt głębokie zagnieżdżenie");
            }

            if (End)
            {
                throw Error("nieoczekiwany koniec");
            }

            switch (text[_pos])
            {
                case '{': return ReadObject(depth);
                case '[': return ReadArray(depth);
                case '"': return ReadString();
                case 't': Expect("true"); return true;
                case 'f': Expect("false"); return false;
                case 'n': Expect("null"); return null;
                default: return ReadNumber();
            }
        }

        private Dictionary<string, object?> ReadObject(int depth)
        {
            var result = new Dictionary<string, object?>(StringComparer.Ordinal);
            _pos++;
            SkipWhitespace();
            if (Peek('}'))
            {
                _pos++;
                return result;
            }

            while (true)
            {
                SkipWhitespace();
                if (End || text[_pos] != '"')
                {
                    throw Error("oczekiwano nazwy właściwości");
                }

                var key = ReadString();
                SkipWhitespace();
                if (!Peek(':'))
                {
                    throw Error("oczekiwano ':'");
                }

                _pos++;
                SkipWhitespace();
                result[key] = ReadValue(depth + 1);
                SkipWhitespace();
                if (Peek(','))
                {
                    _pos++;
                    SkipWhitespace();
                    if (Peek('}'))
                    {
                        _pos++;
                        return result;
                    }

                    continue;
                }

                if (Peek('}'))
                {
                    _pos++;
                    return result;
                }

                throw Error("oczekiwano ',' lub '}'");
            }
        }

        private List<object?> ReadArray(int depth)
        {
            var result = new List<object?>();
            _pos++;
            SkipWhitespace();
            if (Peek(']'))
            {
                _pos++;
                return result;
            }

            while (true)
            {
                SkipWhitespace();
                result.Add(ReadValue(depth + 1));
                SkipWhitespace();
                if (Peek(','))
                {
                    _pos++;
                    SkipWhitespace();
                    if (Peek(']'))
                    {
                        _pos++;
                        return result;
                    }

                    continue;
                }

                if (Peek(']'))
                {
                    _pos++;
                    return result;
                }

                throw Error("oczekiwano ',' lub ']'");
            }
        }

        private string ReadString()
        {
            _pos++;
            var sb = new StringBuilder();
            while (_pos < text.Length)
            {
                var c = text[_pos++];
                if (c == '"')
                {
                    return sb.ToString();
                }

                if (c == '\\')
                {
                    if (_pos >= text.Length)
                    {
                        break;
                    }

                    var e = text[_pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > text.Length
                                || !int.TryParse(text.AsSpan(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                throw Error("niepoprawna sekwencja \\u");
                            }

                            sb.Append((char)code);
                            _pos += 4;
                            break;
                        default: throw Error("niepoprawna sekwencja ucieczki");
                    }
                }
                else if (c < 0x20)
                {
                    throw Error("znak sterujący w tekście");
                }
                else
                {
                    sb.Append(c);
                }
            }

            throw Error("niezamknięty tekst");
        }

        private decimal ReadNumber()
        {
            var start = _pos;
            while (_pos < text.Length && (char.IsAsciiDigit(text[_pos]) || text[_pos] is '-' or '+' or '.' or 'e' or 'E'))
            {
                _pos++;
            }

            if (_pos == start
                || !decimal.TryParse(text.AsSpan(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                throw Error("niepoprawna wartość");
            }

            return number;
        }

        private void Expect(string literal)
        {
            if (string.CompareOrdinal(text, _pos, literal, 0, literal.Length) != 0)
            {
                throw Error("niepoprawny literał");
            }

            _pos += literal.Length;
        }

        private bool Peek(char c) => _pos < text.Length && text[_pos] == c;
    }
}
