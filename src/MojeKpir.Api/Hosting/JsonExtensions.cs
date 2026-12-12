using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MojeKpir.Api.Hosting;

internal static class JsonExtensions
{
    public static IServiceCollection AddJsonDefaults(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            var o = options.SerializerOptions;
            o.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            o.MaxDepth = 16;
            o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            o.Converters.Add(new DecimalStringConverter());
            o.Converters.Add(new PolaWlasne.FieldNodeJsonConverter());
        });

        return services;
    }

    /// <summary>Kwoty jako string z kropką; odrzuca notację wykładniczą, separatory tysięcy i białe znaki.</summary>
    internal sealed class DecimalStringConverter : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            if (text is not null
                && text.All(c => char.IsAsciiDigit(c) || c is '.' or '-')
                && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }

            throw new JsonException("Kwota musi być tekstem w formacie 123.45.");
        }

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}
