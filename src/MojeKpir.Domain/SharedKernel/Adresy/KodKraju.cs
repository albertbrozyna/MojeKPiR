using System.Collections.Frozen;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.SharedKernel.Adresy;

/// <summary>Kod kraju ISO 3166-1 alpha-2. Przynależność do UE jest daną zmienną w czasie (reguły 03a), nie częścią VO.</summary>
public readonly record struct KodKraju
{
    private static readonly FrozenSet<string> Znane = (
        "AD AE AF AG AI AL AM AO AR AT AU AZ BA BB BD BE BF BG BH BR BY BZ CA CH CL CN CO CR CU CY CZ DE DK DO DZ " +
        "EC EE EG ES ET FI FR GB GE GR HK HR HU ID IE IL IN IQ IR IS IT JO JP KE KR KZ LI LT LU LV MA MC MD ME MK " +
        "MT MX MY NG NL NO NZ PE PH PK PL PT QA RO RS RU SA SE SG SI SK TH TN TR TW UA US UY UZ VN XK ZA")
        .Split(' ').ToFrozenSet();

    private readonly string? _value;

    private KodKraju(string value) => _value = value;

    public static KodKraju PL { get; } = new("PL");

    public string Value => _value ?? "PL";

    public static Result<KodKraju> Create(string? input)
    {
        var s = input?.Trim().ToUpperInvariant();
        return s is { Length: 2 } && Znane.Contains(s)
            ? new KodKraju(s)
            : Error.Validation("kraj.nieznany", "Nieznany kod kraju.");
    }

    public override string ToString() => Value;
}
