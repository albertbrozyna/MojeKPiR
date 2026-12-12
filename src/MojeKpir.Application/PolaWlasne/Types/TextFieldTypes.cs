using System.Text.RegularExpressions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Wspólna logika typów tekstowych: przycięcie, długość, filtry <c>eq</c>/<c>contains</c>, sortowanie tekstowe.</summary>
public abstract class TextLikeFieldType : FieldTypeBase
{
    protected abstract int DefaultMaxLength { get; }

    protected abstract int HardMaxLength { get; }

    protected virtual string UiType => FieldTypes.Text;

    protected virtual bool AllowsPattern => true;

    public override IReadOnlyList<string> FilterOperators => ["eq", "contains"];

    public override FieldSortKind SortKind => FieldSortKind.Text;

    public override string OptionsSchemaJson => (
        "{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"maxLength\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":"
        + HardMaxLength.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}"
        + (AllowsPattern ? ",\"pattern\":{\"type\":\"string\",\"maxLength\":200}" : string.Empty) + "}}");

    public override string ValueSchemaJson(FieldNode? options) =>
        $$"""{"type":"string","minLength":1,"maxLength":{{MaxLength(options)}}}""";

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var known = AllowsPattern ? CheckKnownOptions(options, "maxLength", "pattern") : CheckKnownOptions(options, "maxLength");
        if (known.IsFailure)
        {
            return known;
        }

        var max = IntOption(options, "maxLength", 1, HardMaxLength);
        if (max.IsFailure)
        {
            return max.Error;
        }

        if (Option(options, "pattern") is { } pattern)
        {
            if (pattern.Kind != FieldKind.Text || pattern.GetString() is not { Length: > 0 and <= 200 } text)
            {
                return InvalidOptions("Opcja 'pattern' musi być niepustym tekstem do 200 znaków.");
            }

            try
            {
                _ = new Regex(text, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException)
            {
                return InvalidOptions("Opcja 'pattern' nie jest poprawnym wyrażeniem regularnym.");
            }
        }

        return Result.Success();
    }

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (input.Kind != FieldKind.Text)
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Wartość musi być tekstem."));
        }

        var text = input.GetString()!.Trim();
        var max = MaxLength(context.Options);
        if (!PolaWlasneSupport.IsStorableText(text))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Tekst zawiera niedozwolone znaki (NUL, niepoprawny Unicode)."));
        }

        if (text.Length == 0 || text.Length > max)
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid($"Tekst: 1–{max} znaków."));
        }

        if (AllowsPattern && Option(context.Options, "pattern") is { } p
            && !new Regex(p.GetString()!, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).IsMatch(text))
        {
            return ValueTask.FromResult<Result<FieldNode>>(Invalid("Wartość nie pasuje do wymaganego wzorca."));
        }

        var extra = Check(text);
        return ValueTask.FromResult(extra is null ? Ok(Convert(text)) : (Result<FieldNode>)Invalid(extra));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var text = raw.Trim();
        return op switch
        {
            "eq" => new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(Convert(text))),
            "contains" => new FieldFilterPlan(FieldFilterKind.TextContains, Text: text),
            _ => UnsupportedFilter(op),
        };
    }

    public override FieldUiHints UiHints(FieldNode? options) => new(
        UiType, MaxLength: MaxLength(options), Pattern: Option(options, "pattern") is { Kind: FieldKind.Text } p ? p.GetString() : null);

    /// <summary>Dodatkowa walidacja formatu; zwraca komunikat błędu lub <c>null</c>.</summary>
    protected virtual string? Check(string text) => null;

    protected virtual string Convert(string text) => text;

    private int MaxLength(FieldNode? options) => Option(options, "maxLength") is { } m && m.TryGetInt32(out var i) ? i : DefaultMaxLength;
}

public sealed class TextFieldType : TextLikeFieldType
{
    public override string Key => "text";

    public override string DisplayName => "Tekst";

    protected override int DefaultMaxLength => 255;

    protected override int HardMaxLength => 1000;
}

public sealed class LongTextFieldType : TextLikeFieldType
{
    public override string Key => "longtext";

    public override string DisplayName => "Tekst wielowierszowy";

    public override IReadOnlyList<string> FilterOperators => ["contains"];

    public override FieldSortKind SortKind => FieldSortKind.None;

    protected override int DefaultMaxLength => 2000;

    protected override int HardMaxLength => 10000;

    protected override string UiType => FieldTypes.Textarea;

    protected override bool AllowsPattern => false;
}

public sealed class EmailFieldType : TextLikeFieldType
{
    private static readonly Regex Format = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    public override string Key => "email";

    public override string DisplayName => "Adres e-mail";

    protected override int DefaultMaxLength => 254;

    protected override int HardMaxLength => 254;

    protected override string UiType => "email";

    protected override bool AllowsPattern => false;

    protected override string? Check(string text) => Format.IsMatch(text) ? null : "Niepoprawny adres e-mail.";

    protected override string Convert(string text) => text.ToLowerInvariant();
}

public sealed class UrlFieldType : TextLikeFieldType
{
    public override string Key => "url";

    public override string DisplayName => "Adres URL";

    protected override int DefaultMaxLength => 2000;

    protected override int HardMaxLength => 2000;

    protected override string UiType => "url";

    protected override bool AllowsPattern => false;

    protected override string? Check(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && !string.IsNullOrEmpty(uri.Host)
            ? null
            : "Adres URL musi być bezwzględny (http lub https).";
}
