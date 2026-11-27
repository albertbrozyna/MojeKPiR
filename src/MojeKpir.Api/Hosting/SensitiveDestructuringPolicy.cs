using System.Reflection;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Primitives;
using Serilog.Core;
using Serilog.Events;

namespace MojeKpir.Api.Hosting;

/// <summary>
/// Maskowanie danych wrażliwych przy destrukturyzacji obiektów aplikacji w logach (<c>{@Obiekt}</c>): właściwości z
/// <see cref="WrazliweAttribute"/> oraz o nazwach z listy (hasło, token, sekret, rachunek…) są zastępowane „***”, IBAN jest skracany.
/// </summary>
public sealed class SensitiveDestructuringPolicy : IDestructuringPolicy
{
    private static readonly string[] SensitiveNames =
        ["password", "haslo", "token", "secret", "sekret", "iban", "rachunek", "authorization", "cookie", "apikey", "refresh"];

    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(propertyValueFactory);
        var type = value.GetType();
        if (value is Iban iban)
        {
            result = new ScalarValue(MaskIban(iban.Value));
            return true;
        }

        if (type.Namespace?.StartsWith("MojeKpir", StringComparison.Ordinal) != true || type.IsEnum)
        {
            result = null!;
            return false;
        }

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract")
            .Select(p => new LogEventProperty(p.Name, IsSensitive(p) ? new ScalarValue("***") : propertyValueFactory.CreatePropertyValue(p.GetValue(value), destructureObjects: true)));
        result = new StructureValue(properties, type.Name);
        return true;
    }

    private static bool IsSensitive(PropertyInfo property) =>
        property.GetCustomAttribute<WrazliweAttribute>() is not null
        || SensitiveNames.Any(n => property.Name.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static string MaskIban(string value) => value.Length <= 6 ? "***" : $"{value[..2]}{new string('*', value.Length - 6)}{value[^4..]}";
}
