#nullable enable

using System.Net;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class LocalRequestPolicyTests
{
    [Theory]
    [InlineData("127.0.0.1", "http://localhost:5160", null, true)]
    [InlineData("::1", "http://[::1]:5160", "http://[::1]:5160", true)]
    [InlineData("127.0.0.1", "http://127.0.0.1:5160", "http://127.0.0.1:5160", true)]
    [InlineData("192.0.2.1", "http://localhost:5160", null, false)]
    [InlineData("127.0.0.1", "http://rebind.example:5160", null, false)]
    [InlineData("127.0.0.1", "http://localhost:5160", "http://attacker.example", false)]
    [InlineData("127.0.0.1", "http://localhost:5160", "http://localhost:9999", false)]
    [InlineData("127.0.0.1", "http://localhost:5160", "https://localhost:5160", false)]
    [InlineData("127.0.0.1", "http://localhost:5160", "null", false)]
    public void LocalAccessRequiresLoopbackHostAndMatchingOrigin(
        string remote, string request, string? origin, bool expected)
    {
        Assert.Equal(expected, LocalRequestPolicy.IsAllowed(
            IPAddress.Parse(remote), new Uri(request), origin));
    }

    [Fact]
    public void MissingPeerAddressIsRejected()
    {
        Assert.False(LocalRequestPolicy.IsAllowed(null, new Uri("http://localhost:5160"), null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost:5160")]
    public void CrossSiteBrowserRequestsAreRejectedEvenWithoutOrigin(string? origin)
    {
        Assert.False(LocalRequestPolicy.IsAllowed(
            IPAddress.Loopback, new Uri("http://localhost:5160"), origin, "cross-site"));
    }
}
