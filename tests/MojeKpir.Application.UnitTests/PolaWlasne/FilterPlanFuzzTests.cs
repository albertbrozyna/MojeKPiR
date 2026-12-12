using MojeKpir.Application.PolaWlasne;

namespace MojeKpir.Application.UnitTests.PolaWlasne;

/// <summary>Fuzz deterministyczny planowania filtrów po polach własnych (etap 14a): żaden typ pola nie rzuca wyjątku dla hostylnych wartości i operatorów.</summary>
public sealed class FilterPlanFuzzTests
{
    private static readonly string[] Fragmenty =
    [
        "'", "\"", "\\", "%", "_", "\0", "\r\n", ";", "--", "{0}", "{", "$1", "' OR '1'='1", "1e999", "-1e999", "99999999999999999999999999999999999999", "NaN", "٣", "２０２６",
        "2026-02-30", "9999-12-31", "0000-01-01", "true", "null", "[]", "{}", "a", "Ż", "😀", "\uD800", "(?:a+)+$", ".", ",", " ", "-", "+", "e", "1,5", "1.5", "0x10",
    ];

    private static readonly string[] Operatory = ["eq", "gt", "lt", "contains", "ne", "like", "", "EQ", "x'y", "gte"];

    [Fact]
    public void Planowanie_filtrow_nie_rzuca_wyjatkow_dla_hostylnego_wejscia()
    {
        var types = typeof(IFieldType).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IFieldType).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (IFieldType)Activator.CreateInstance(t)!)
            .ToList();
        types.Count.ShouldBeGreaterThan(8);
        var rnd = new Random(14_004);
        var context = new FieldContext("k", null, new FakeResolver());
        foreach (var type in types)
        {
            for (var i = 0; i < 1500; i++)
            {
                var raw = string.Concat(Enumerable.Range(0, rnd.Next(0, 6)).Select(_ => Fragmenty[rnd.Next(Fragmenty.Length)]));
                var op = rnd.Next(3) == 0 ? Operatory[rnd.Next(Operatory.Length)] : type.FilterOperators.Count > 0 ? type.FilterOperators[rnd.Next(type.FilterOperators.Count)] : "eq";
                var result = Should.NotThrow(() => type.PlanFilter(op, raw, context), $"{type.Key} op={op} raw={raw.Replace("\0", "\\0", StringComparison.Ordinal)}");
                if (result.IsSuccess && result.Value.Kind is FieldFilterKind.TextContains or FieldFilterKind.TextGreater or FieldFilterKind.TextLess)
                {
                    result.Value.Text.ShouldNotBeNull();
                }
            }
        }
    }
}
