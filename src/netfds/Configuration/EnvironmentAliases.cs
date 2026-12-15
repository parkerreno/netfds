using System.Collections;
using Microsoft.Extensions.Configuration;

namespace netfds.Configuration;

public static class EnvironmentAliases
{
    public static IConfigurationBuilder AddNetfdsEnvironmentAliases(this IConfigurationBuilder builder)
    {
        var aliases = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var name = entry.Key?.ToString();
            var value = entry.Value?.ToString();
            if (string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(value) ||
                !name.Contains("__", StringComparison.Ordinal) ||
                name.Any(char.IsLower))
            {
                continue;
            }

            var key = string.Join(
                ':',
                name.Split("__", StringSplitOptions.RemoveEmptyEntries)
                    .Select(ConvertSegment));
            aliases[key] = value;
        }

        if (aliases.Count > 0)
        {
            builder.AddInMemoryCollection(aliases);
        }

        return builder;
    }

    private static string ConvertSegment(string segment)
    {
        if (segment.Length == 0 || segment.All(char.IsDigit))
        {
            return segment;
        }

        return string.Concat(segment
            .Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }
}
