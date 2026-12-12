using System.Text;
using System.Text.RegularExpressions;

namespace MojeKpir.Mcp.Catalog;

/// <summary>Deterministyczne nazwy narzędzi z operacji REST: <c>get_kontrahenci_by_id</c>, <c>post_kontrahenci_archiwizuj</c>.</summary>
public static partial class ToolNaming
{
    public const int MaxLength = 64;

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$")]
    private static partial Regex ValidName();

    public static bool IsValid(string name) => ValidName().IsMatch(name);

    public static string From(OpenApiOperation operation)
    {
        var builder = new StringBuilder(operation.Method.ToLowerInvariant());
        foreach (var segment in operation.Path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            builder.Append('_');
            builder.Append(segment.StartsWith('{') ? "by_" + Snake(segment.Trim('{', '}')) : Snake(segment));
        }

        var name = builder.ToString();
        return name.Length <= MaxLength ? name : name[..MaxLength].TrimEnd('_');
    }

    private static string Snake(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value)
        {
            if (char.IsAsciiLetterUpper(character))
            {
                builder.Append('_').Append(char.ToLowerInvariant(character));
            }
            else
            {
                builder.Append(char.IsAsciiLetterOrDigit(character) ? character : '_');
            }
        }

        return builder.ToString();
    }
}
