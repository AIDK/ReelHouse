using System.Net;
using Reelhouse.Application.Network;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class LanAccessRulesTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.1")]
    [InlineData("192.168.1.50")]
    [InlineData("169.254.3.4")]
    [InlineData("fd12:3456::1")]
    [InlineData("fe80::1")]
    [InlineData("::ffff:192.168.1.50")]
    public void PrivateAndLoopbackAddressesAreAllowed(string text) =>
        Assert.True(LanAccessRules.IsPrivateOrLoopback(IPAddress.Parse(text)));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.15.0.1")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("::ffff:8.8.8.8")]
    public void PublicAddressesAreRefused(string text) =>
        Assert.False(LanAccessRules.IsPrivateOrLoopback(IPAddress.Parse(text)));

    [Fact]
    public void NoAddressIsRefused() => Assert.False(LanAccessRules.IsPrivateOrLoopback(null));

    [Theory]
    [InlineData("localhost:7420")]
    [InlineData("LOCALHOST")]
    [InlineData("127.0.0.1:7420")]
    [InlineData("192.168.1.50:7420")]
    [InlineData("10.1.2.3")]
    [InlineData("[::1]:7420")]
    [InlineData("[fe80::1]")]
    [InlineData("my-pc:7420")]
    [InlineData("DESKTOP-1KCKU58")]
    [InlineData("media-pc.local:7420")]
    public void LocalHostNamesAreAllowed(string host) => Assert.True(LanAccessRules.IsAllowedHost(host));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("example.com")]
    [InlineData("example.com:7420")]
    [InlineData("evil.example.com")]
    [InlineData("8.8.8.8:7420")]
    [InlineData("[2001:4860:4860::8888]:7420")]
    [InlineData("192.168.1.50.evil.com")]
    [InlineData("my pc")]
    [InlineData("a:b:c")]
    [InlineData("[::1")]
    public void PublicOrOddHostNamesAreRefused(string? host) => Assert.False(LanAccessRules.IsAllowedHost(host));
}
