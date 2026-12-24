using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Scanning;

public sealed class ProbeAndExclusionTests
{
    [Fact]
    public void ProbeOutputIsParsedToFactsOnly()
    {
        const string json = """
            {"streams":[{"codec_type":"video","codec_name":"h264"},{"codec_type":"audio"},{"codec_type":"audio"},{"codec_type":"subtitle"}],"format":{"format_name":"matroska,webm","duration":"5432.100000"}}
            """;

        var result = ProbeOutputParser.Parse(json);

        Assert.Equal("matroska,webm", result.Container);
        Assert.Equal(5432.1, result.DurationSeconds);
        Assert.Equal("h264", result.VideoCodec);
        Assert.Equal(2, result.AudioStreamCount);
        Assert.Equal(1, result.SubtitleStreamCount);
    }

    [Fact]
    public void ProbeOutputWithAnUnnamedAudioCodec_RecordsUnknown_SoTheFileIsNotProbedAgain()
    {
        const string json = """
            {"streams":[{"codec_type":"video","codec_name":"h264"},{"codec_type":"audio"}],"format":{"format_name":"matroska,webm"}}
            """;

        var result = ProbeOutputParser.Parse(json);

        Assert.Equal("unknown", result.AudioCodec);
        Assert.Equal(1, result.AudioStreamCount);
    }

    [Fact]
    public void ProbeOutputKeepsTheFirstAudioCodec()
    {
        const string json = """
            {"streams":[{"codec_type":"video","codec_name":"h264"},{"codec_type":"audio","codec_name":"ac3"},{"codec_type":"audio","codec_name":"aac"}],"format":{"format_name":"matroska,webm"}}
            """;

        Assert.Equal("ac3", ProbeOutputParser.Parse(json).AudioCodec);
    }

    [Fact]
    public void ProbeOutputWithoutStreamsStillParses()
    {
        var result = ProbeOutputParser.Parse("{}");

        Assert.Null(result.VideoCodec);
        Assert.Equal(0, result.AudioStreamCount);
    }

    [Theory]
    [InlineData("Sample", true)]
    [InlineData("samples", true)]
    [InlineData("sample.mkv", true)]
    [InlineData("Extras", true)]
    [InlineData("Movie", false)]
    public void ExcludedNamesAreSkipped(string name, bool expected)
    {
        Assert.Equal(expected, ExclusionRules.IsExcludedName(name));
    }

    [Theory]
    [InlineData("a.MKV", true)]
    [InlineData("b.mp4", true)]
    [InlineData("notes.txt", false)]
    [InlineData("poster.jpg", false)]
    public void OnlyVideoExtensionsAreCandidates(string name, bool expected)
    {
        Assert.Equal(expected, ExclusionRules.IsVideoCandidate(name));
    }
}
