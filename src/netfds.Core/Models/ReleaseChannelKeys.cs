namespace Netfds.Core.Models;

public static class ReleaseChannelKeys
{
    public const string Beta = "Beta";

    public static bool IsBeta(string key) => key.Equals(Beta, StringComparison.OrdinalIgnoreCase);

    public static string Canonicalize(string key) => IsBeta(key) ? Beta : key;

    public static List<string> Canonicalize(IEnumerable<string> channels) =>
        channels.Select(Canonicalize).Distinct(StringComparer.Ordinal).ToList();
}
