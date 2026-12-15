using Netfds.Core.Domain;

namespace netfds.Core.Tests;

public sealed class LocalizedTextTests
{
    [Fact]
    public void Resolve_UsesExactLanguageThenDefault()
    {
        var json = LocalizedText.Serialize(new Dictionary<string, string>
        {
            ["en-US"] = "Hello",
            ["fr"] = "Bonjour",
        });

        Assert.Equal("Bonjour", LocalizedText.Resolve(json, "fr-FR"));
        Assert.Equal("Hello", LocalizedText.Resolve(json, "de-DE"));
        Assert.Equal("Hello", LocalizedText.Resolve(json, "en-US"));
    }

    [Fact]
    public void Serialize_RoundTrips()
    {
        var json = LocalizedText.ToJson("en-US", "Example");
        var values = LocalizedText.Deserialize(json);
        Assert.Equal("Example", values["en-US"]);
    }

    [Fact]
    public void JsonValue_ListsRoundTrip()
    {
        var json = JsonValue.SerializeList(["alpha", "beta"]);
        Assert.Equal(["alpha", "beta"], JsonValue.DeserializeList(json));
    }
}
