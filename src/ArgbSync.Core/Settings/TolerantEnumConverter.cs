using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArgbSync.Core.Settings;

/// <summary>
/// Reads and writes enums as strings, like <see cref="JsonStringEnumConverter"/>, but a value this
/// version doesn't know (a lighting mode added in a newer version, say) falls back to the enum's
/// first value instead of failing the whole file. Without this, going back to an older version
/// would reset every setting to its default.
/// </summary>
internal sealed class TolerantEnumConverter(JsonNamingPolicy naming) : JsonConverterFactory
{
    private readonly JsonStringEnumConverter _strings = new(naming);

    public override bool CanConvert(Type type) => type.IsEnum;

    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Converter<>).MakeGenericType(type), _strings.CreateConverter(type, options))!;

    private sealed class Converter<T>(JsonConverter strings) : JsonConverter<T> where T : struct, Enum
    {
        private readonly JsonConverter<T> _strings = (JsonConverter<T>)strings;

        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            try
            {
                return _strings.Read(ref reader, type, options);
            }
            catch (JsonException)
            {
                return default;
            }
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            _strings.Write(writer, value, options);
    }
}
