using Netfds.Core.Configuration;
using Netfds.Core.Domain;

namespace netfds.Models;

public static class RepoPresentation
{
    public static string Address(Repository repository, NetfdsOptions options)
    {
        if (!string.IsNullOrWhiteSpace(repository.Address))
        {
            return repository.Address.TrimEnd('/');
        }

        var prefix = options.RepoPathPrefix.TrimEnd('/');
        var baseUrl = options.PublicBaseUrl.TrimEnd('/');
        return repository.IsDefault || repository.Slug.Equals(options.DefaultRepoSlug, StringComparison.OrdinalIgnoreCase)
            ? $"{baseUrl}{prefix}/repo"
            : $"{baseUrl}{prefix}/{repository.Slug}/repo";
    }

    public static string DeepLink(string address, string fingerprint)
    {
        var scheme = address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? "fdroidrepos://"
            : "fdroidrepo://";
        var separator = address.IndexOf("://", StringComparison.Ordinal);
        var remainder = separator >= 0 ? address[(separator + 3)..] : address;
        return $"{scheme}{remainder.TrimEnd('/')}?fingerprint={fingerprint}";
    }
}
