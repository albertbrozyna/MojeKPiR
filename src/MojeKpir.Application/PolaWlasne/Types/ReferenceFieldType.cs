using System.Globalization;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

/// <summary>Referencja do innej encji (opcja <c>encja</c> = klucz zarejestrowanego <see cref="ICustomFieldReferenceTarget"/>); istnienie sprawdzane w bieżącym tenancie.</summary>
public sealed class ReferenceFieldType : FieldTypeBase
{
    public override string Key => "reference";

    public override string DisplayName => "Referencja do encji";

    public override IReadOnlyList<string> FilterOperators => ["eq"];

    public override string OptionsSchemaJson => (
        """{"type":"object","additionalProperties":false,"required":["encja"],"properties":{"encja":{"type":"string","maxLength":40}}}""");

    public override string ValueSchemaJson(FieldNode? options) => ("""{"type":"string","format":"uuid"}""");

    public override Result ValidateOptions(FieldNode? options, IReferenceResolver references)
    {
        ArgumentNullException.ThrowIfNull(references);
        var known = CheckKnownOptions(options, "encja");
        if (known.IsFailure)
        {
            return known;
        }

        return Option(options, "encja") is { Kind: FieldKind.Text } e && references.IsKnownEntity(e.GetString()!)
            ? Result.Success()
            : InvalidOptions("Opcja 'encja' jest wymagana i musi wskazywać encję dostępną jako cel referencji.");
    }

    public override async ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (input.Kind != FieldKind.Text || !Guid.TryParse(input.GetString(), out var id) || id == Guid.Empty)
        {
            return Invalid("Wartość musi być identyfikatorem (GUID).");
        }

        var entity = Option(context.Options, "encja")?.GetString();
        if (entity is null || !await context.References.ExistsAsync(entity, id, cancellationToken).ConfigureAwait(false))
        {
            return Invalid("Wskazany obiekt nie istnieje.");
        }

        return Ok(id.ToString("D", CultureInfo.InvariantCulture));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) =>
        op == "eq" && Guid.TryParse(raw.Trim(), out var id)
            ? new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(id.ToString("D", CultureInfo.InvariantCulture)))
            : op == "eq" ? Error.Validation("pole_wlasne.filtr", "Wartość filtra musi być identyfikatorem (GUID).") : UnsupportedFilter(op);

    public override FieldUiHints UiHints(FieldNode? options) => new(FieldTypes.Lookup, LookupSource: Option(options, "encja")?.GetString());
}
