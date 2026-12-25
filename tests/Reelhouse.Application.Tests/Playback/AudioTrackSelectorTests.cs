using Reelhouse.Application.Playback.Live;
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

    [Fact]
    public void FfprobeJson_AlsoReadsTitleCodecAndChannels()
    {
        const string json = """
            {"streams":[{"codec_type":"audio","codec_name":"eac3","channels":6,"tags":{"language":"eng","title":"Dolby Digital Plus + Dolby Atmos"},"disposition":{"default":1}}]}
            """;

        var track = AudioTrackSelector.ParseTracks(json).Single();

        Assert.Equal("eac3", track.Codec);
        Assert.Equal(6, track.Channels);
        Assert.Equal("Dolby Digital Plus + Dolby Atmos", track.Title);
    }

    [Theory]
    [InlineData("eng", null, "eac3", 6, "English - Dolby Digital Plus 5.1")]
    [InlineData("ita", null, "aac", 2, "Italian - AAC stereo")]
    [InlineData("eng", "Commentary", "ac3", 2, "English - Commentary (stereo)")]
    [InlineData(null, null, "dts", 8, "Unknown language - DTS 7.1")]
    [InlineData("xyz", null, null, null, "xyz")]
    [InlineData("fre", null, "weird", 3, "French - WEIRD 3 channels")]
    public void Labels_NameTheLanguageAndFormat(string? language, string? title, string? codec, int? channels, string expected)
    {
        Assert.Equal(expected, AudioTrackLabels.Build(new AudioTrack(0, language, false, title, codec, channels)));
    }

    [Fact]
    public void Menu_IsNullForOneTrack_AndKnowsTheEnglishDefaultAndTheBrowserDefault()
    {
        Assert.Null(AudioTrackLabels.BuildMenu([new AudioTrack(0, "eng", true)]));
        Assert.Null(AudioTrackLabels.BuildMenu([]));

        var menu = AudioTrackLabels.BuildMenu([new AudioTrack(0, "ita", true, null, "aac", 2), new AudioTrack(1, "eng", false, null, "aac", 2)]);

        Assert.NotNull(menu);
        Assert.Equal(2, menu!.Options.Count);
        Assert.Equal(1, menu.DefaultOrdinal);
        Assert.Equal(0, menu.BrowserDefaultOrdinal);
        Assert.Equal("English - AAC stereo", menu.Options[1].Label);
    }

    [Fact]
    public void Menu_BrowserDefaultIsTheFirstTrack_WhenNoneIsFlagged()
    {
        var menu = AudioTrackLabels.BuildMenu([new AudioTrack(0, "fre", false), new AudioTrack(1, "ita", false)]);

        Assert.Equal(0, menu!.BrowserDefaultOrdinal);
        Assert.Equal(0, menu.DefaultOrdinal);
    }
}
