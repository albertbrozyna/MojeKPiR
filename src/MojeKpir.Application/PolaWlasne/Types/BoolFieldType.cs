using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne.Types;

public sealed class BoolFieldType : FieldTypeBase
{
    public override string Key => "bool";

    public override string DisplayName => "Tak/Nie";

    public override IReadOnlyList<string> FilterOperators => ["eq"];

    public override string ValueSchemaJson(FieldNode? options) => ("""{"type":"boolean"}""");

    public override ValueTask<Result<FieldNode>> NormalizeAsync(FieldNode input, FieldContext context, CancellationToken cancellationToken)
    {
        bool? value = input.Kind switch
        {
            FieldKind.True => true,
            FieldKind.False => false,
            FieldKind.Text when bool.TryParse(input.GetString(), out var parsed) => parsed,
            _ => null,
        };
        return ValueTask.FromResult(value is { } v ? Ok(v) : (Result<FieldNode>)Invalid("Wartość musi być logiczna (true/false)."));
    }

    public override Result<FieldFilterPlan> PlanFilter(string op, string raw, FieldContext context) =>
        op == "eq" && bool.TryParse(raw.Trim(), out var value)
            ? new FieldFilterPlan(FieldFilterKind.JsonContains, ContainsValue: FieldNode.Of(value))
            : op == "eq" ? Error.Validation("pole_wlasne.filtr", "Wartość filtra musi być true lub false.") : UnsupportedFilter(op);

    public override FieldUiHints UiHints(FieldNode? options) => new(FieldTypes.Boolean);
}
