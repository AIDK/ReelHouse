using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Scanning;

public sealed class FfmpegBuildInfoTests
{
    [Fact]
    public void GplBuildIsReported()
    {
        const string output = "ffmpeg version 7.1-example Copyright (c) 2000-2024\nbuilt with gcc\nconfiguration: --enable-gpl --enable-libx264\nlibavutil 59";

        var info = FfmpegBuildInfo.Parse(output);

        Assert.NotNull(info);
        Assert.Equal("7.1-example", info.Version);
        Assert.True(info.IsGpl);
        Assert.False(info.IsNonfree);
    }

    [Fact]
    public void NonfreeBuildIsReported()
    {
        const string output = "ffmpeg version 7.1\nconfiguration: --enable-nonfree --enable-libfdk-aac";

        var info = FfmpegBuildInfo.Parse(output);

        Assert.NotNull(info);
        Assert.True(info.IsNonfree);
        Assert.False(info.IsGpl);
    }

    [Fact]
    public void OutputWithoutConfigurationLineHasNoFlags()
    {
        var info = FfmpegBuildInfo.Parse("ffmpeg version 6.0");

        Assert.NotNull(info);
        Assert.False(info.IsGpl);
        Assert.False(info.IsNonfree);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello world")]
    public void NonFfmpegOutputIsRejected(string output)
    {
        Assert.Null(FfmpegBuildInfo.Parse(output));
    }
}
