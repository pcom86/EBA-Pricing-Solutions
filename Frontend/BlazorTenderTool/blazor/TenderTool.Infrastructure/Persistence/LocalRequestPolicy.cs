#nullable enable

using System.Net;

namespace TenderTool.Infrastructure.Persistence;

public static class LocalRequestPolicy
{
    public static bool IsAllowed(
        IPAddress? remoteAddress, Uri request, string? origin, string? fetchSite = null)
    {
        if (remoteAddress is null || !IPAddress.IsLoopback(remoteAddress)
            || !IsLocalHost(request.Host)
            || string.Equals(fetchSite, "cross-site", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.IsNullOrEmpty(origin)
            || (Uri.TryCreate(origin, UriKind.Absolute, out var source)
                && source.Scheme == request.Scheme
                && source.Authority.Equals(request.Authority, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsLocalHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));
}
