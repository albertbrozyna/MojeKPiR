using System.Text.RegularExpressions;
using MojeKpir.Application.Slowniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>
/// Wybór ze słownika własnego lub wbudowanego (ADR-068). Opcje: <c>{"slownik":"kod"}</c>. Wartość = kod aktywnej pozycji aktywnego słownika
/// (sprawdzane przy zapisie przez <see cref="RejestrSlownikow"/>); zapisane kody dezaktywowanych pozycji zostają w danych bez zmian.
/// UI: typ <c>slownik</c>, <c>lookupSource</c> = kod słownika — SPA pobiera opcje z <c>GET /api/v1/slowniki/{kod}/pozycje</c> w języku użytkownika.
/// </summary>
public sealed partial class SlownikFieldType(RejestrSlownikow slowniki) : FieldTypeBase
{
    public const string UiType = "slownik";

    public override string Key => "slownik";

    public override string DisplayName => "Wybór ze słownika";

    public override IReadOnlyList<string> FilterOperators => ["eq"];

    public override FieldSortKind SortKind => FieldSortKind.Text;

    public override string OptionsSchemaJson =>
        """{"type":"object","additionalProperties":false,"required":["slownik"],"properties":{"slownik":{"type":"string","pattern":"^[a-z0-9][a-z0-9_.-]{0,63}$"}}}""";

    public override string ValueSchemaJson(FieldNode? options) => """{"type":"string","pattern":"^[a-z0-9][a-z0-9_.-]{0,63}$"}""";

    /// <summary>Synchronicznie sprawdzany jest kształt opcji; istnienie słownika — przy zapisie wartości (BACKLOG O-28f-1).</summary>
    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        var known = CheckKnownOptions(options, "slownik");
        if (known.IsFailure)
        {
            return known;
        }

        return Option(options, "slownik") is { Kind: FieldKind.Text } s && KodFormat().IsMatch(s.GetString()!)
            ? Result.Success()
            : InvalidOptions("Opcja 'slownik' jest wymagana: kod słownika (małe litery, cyfry, _ . -).");
    }

    public override async ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var value = input.Kind == FieldKind.Text ? input.GetString()?.Trim().ToLowerInvariant() : null;
        var slownik = Option(context.Options, "slownik")?.GetString();
        if (value is null || !KodFormat().IsMatch(value))
        {
            return Invalid("Wartość musi być kodem pozycji słownika.");
        }

        return await slowniki.CzyAktywnaPozycjaAsync(slownik, value, cancellationToken).ConfigureAwait(false)
            ? Ok(value)
            : Invalid("Wartość spoza aktywnych pozycji słownika.");
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) =>
        op == "eq" ? new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(raw.Trim().ToLowerInvariant())) : UnsupportedFilter(op);

    public override FieldUiHints UiHints(FieldNode? options) => new(UiType, LookupSource: Option(options, "slownik")?.GetString());

    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex KodFormat();
}
