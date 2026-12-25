using Reelhouse.Application.Configuration;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class ReelhouseOptionsValidatorTests
{
    private static ReelhouseOptions ValidOptions() => new()
    {
        BindAddress = "127.0.0.1",
        Port = 7420,
        DataFolder = null,
    };

    [Fact]
    public void Defaults_AreValid()
    {
        var result = new ReelhouseOptionsValidator().Validate(null, new ReelhouseOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(12, true)]
    [InlineData(168, true)]
    [InlineData(-1, false)]
    [InlineData(169, false)]
    public void ScanIntervalHours_MustBeBetweenZeroAndAWeek(int hours, bool valid)
    {
        var options = ValidOptions();
        options.ScanIntervalHours = hours;

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.Equal(valid, result.Succeeded);
    }

    [Fact]
    public void BindAddress_NotAnIp_Fails()
    {
        var options = ValidOptions();
        options.BindAddress = "not-an-address";

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, f => f.Contains("BindAddress"));
    }

    [Theory]
    [InlineData(80)]
    [InlineData(443)]
    [InlineData(5000)]
    [InlineData(5001)]
    [InlineData(8080)]
    public void Port_CommonPort_Fails(int port)
    {
        var options = ValidOptions();
        options.Port = port;

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, f => f.Contains("Port"));
    }

    [Theory]
    [InlineData(1023)]
    [InlineData(0)]
    [InlineData(65536)]
    public void Port_OutOfRange_Fails(int port)
    {
        var options = ValidOptions();
        options.Port = port;

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void DataFolder_Relative_Fails()
    {
        var options = ValidOptions();
        options.DataFolder = @"data\reelhouse";

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, f => f.Contains("DataFolder"));
    }

    [Fact]
    public void DataFolder_Absolute_Passes()
    {
        var options = ValidOptions();
        options.DataFolder = Path.Combine(Path.GetTempPath(), "reelhouse-test");

        var result = new ReelhouseOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void ResolveDataFolder_Empty_UsesLocalAppDataReelhouseFolder()
    {
        var options = new ReelhouseOptions { DataFolder = "  " };

        var resolved = options.ResolveDataFolder();

        Assert.EndsWith("Reelhouse", resolved, StringComparison.Ordinal);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), resolved, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveDataFolder_Configured_ReturnsConfiguredFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "custom");
        var options = new ReelhouseOptions { DataFolder = folder };

        Assert.Equal(folder, options.ResolveDataFolder());
    }
}
