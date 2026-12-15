using System.Text.Json;
using System.Text.Json.Serialization;

namespace Netfds.Core.Domain;

public static class LocalizedText
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static Dictionary<string, string> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IReadOnlyDictionary<string, string>? values)
    {
        return JsonSerializer.Serialize(values ?? new Dictionary<string, string>(), JsonOptions);
    }

    public static string? Resolve(string? json, string locale, string defaultLocale = "en-US")
    {
        var values = Deserialize(json);
        if (values.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(locale) && values.TryGetValue(locale, out var exact))
        {
            return exact;
        }

        var language = locale.Split('-')[0];
        var languageMatch = values.FirstOrDefault(pair =>
            pair.Key.Equals(language, StringComparison.OrdinalIgnoreCase) ||
            pair.Key.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(languageMatch.Value))
        {
            return languageMatch.Value;
        }

        if (values.TryGetValue(defaultLocale, out var fallback))
        {
            return fallback;
        }

        return values.Values.FirstOrDefault();
    }

    public static string? Resolve(Dictionary<string, string> values, string locale, string defaultLocale = "en-US")
    {
        return Resolve(Serialize(values), locale, defaultLocale);
    }

    public static string ToJson(string locale, string value)
    {
        return Serialize(new Dictionary<string, string> { [locale] = value });
    }
}

public static class JsonValue
{
    public static List<string> DeserializeList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, LocalizedText.JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string SerializeList(IEnumerable<string>? values)
    {
        return JsonSerializer.Serialize(values?.ToList() ?? [], LocalizedText.JsonOptions);
    }

    public static Dictionary<string, string> DeserializeMap(string? json)
    {
        return LocalizedText.Deserialize(json);
    }

    public static string SerializeMap(IReadOnlyDictionary<string, string>? values)
    {
        return LocalizedText.Serialize(values);
    }
}
