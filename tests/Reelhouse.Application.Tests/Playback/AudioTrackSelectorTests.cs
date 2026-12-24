using Reelhouse.Application.Playback.Conversion;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class AudioTrackSelectorTests
{
    [Fact]
    public void English_BeatsTheFirstAndTheDefaultTrack()
    {
        var tracks = new[] { new AudioTrack(0, "ita", true), new AudioTrack(1, "fre", false), new AudioTrack(2, "ENG", false) };

        Assert.Equal(2, AudioTrackSelector.Choose(tracks));
    }

    [Fact]
    public void WithoutEnglish_TheDefaultTrackWins_ThenTheFirst()
    {
        Assert.Equal(1, AudioTrackSelector.Choose([new AudioTrack(0, "ita", false), new AudioTrack(1, "fre", true)]));
        Assert.Equal(0, AudioTrackSelector.Choose([new AudioTrack(0, "ita", false), new AudioTrack(1, "fre", false)]));
        Assert.Equal(0, AudioTrackSelector.Choose([]));
    }

    [Theory]
    [InlineData("eng", true)]
    [InlineData("en", true)]
    [InlineData(" English ", true)]
    [InlineData("ita", false)]
    [InlineData("und", false)]
    [InlineData(null, false)]
    public void EnglishIsRecognisedByCommonTags(string? language, bool expected)
    {
        Assert.Equal(expected, AudioTrackSelector.IsEnglish(language));
    }

    [Fact]
    public void FfprobeJson_IsParsedIntoTracks_InAudioOrder()
    {
        const string json = """
            {"streams":[
              {"index":1,"codec_type":"audio","tags":{"language":"ita"},"disposition":{"default":0}},
              {"index":2,"codec_type":"audio","tags":{"language":"eng"},"disposition":{"default":1}},
              {"index":3,"codec_type":"audio"}
            ]}
            """;

        var tracks = AudioTrackSelector.ParseTracks(json);

        Assert.Equal(3, tracks.Count);
        Assert.Equal(new AudioTrack(0, "ita", false), tracks[0]);
        Assert.Equal(new AudioTrack(1, "eng", true), tracks[1]);
        Assert.Equal(new AudioTrack(2, null, false), tracks[2]);
        Assert.Equal(1, AudioTrackSelector.Choose(tracks));
    }

    [Fact]
    public void JsonWithoutStreams_GivesNoTracks()
    {
        Assert.Empty(AudioTrackSelector.ParseTracks("{}"));
    }
}
