using System.Text;
using Reelhouse.Application.Playback.Live;
using Reelhouse.Application.Playback.Subtitles;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class SubtitleNamesTests
{
    [Theory]
    [InlineData("Harbor Lights (2019).mkv", "Harbor Lights (2019).srt", ".srt", null, false, false)]
    [InlineData("Harbor Lights (2019).mkv", "Harbor Lights (2019).en.srt", ".srt", "en", false, false)]
    [InlineData("Harbor Lights (2019).mkv", "harbor lights (2019).English.forced.srt", ".srt", "English", true, false)]
    [InlineData("Harbor Lights (2019).mkv", "Harbor Lights (2019).fre.sdh.vtt", ".vtt", "fre", false, true)]
    [InlineData("Harbor Show - S01E01.mkv", "Harbor Show - S01E01.ita.ass", ".ass", "ita", false, false)]
    public void Sidecars_AreRecognisedByNameStartAndExtension(string video, string candidate, string extension, string? language, bool forced, bool sdh)
    {
        var parsed = SubtitleNames.ParseSidecar(video, candidate);

        Assert.NotNull(parsed);
        Assert.Equal(extension, parsed!.Extension);
        Assert.Equal(language, parsed.Language);
        Assert.Equal(forced, parsed.Forced);
        Assert.Equal(sdh, parsed.Sdh);
    }

    [Theory]
    [InlineData("Harbor Lights.mkv", "Harbor Lights 2.srt")]
    [InlineData("Harbor Lights.mkv", "Harbor Lightsout.srt")]
    [InlineData("Harbor Lights.mkv", "Harbor Lights.txt")]
    [InlineData("Harbor Lights.mkv", "Harbor Lights.mkv")]
    [InlineData("Harbor Lights.mkv", "Copper Field.srt")]
    [InlineData("Harbor Lights.mkv", "Harbor Lights.sub")]
    public void OtherFiles_AreNotSidecars(string video, string candidate)
    {
        Assert.Null(SubtitleNames.ParseSidecar(video, candidate));
    }

    [Theory]
    [InlineData("eng", null, false, false, "English")]
    [InlineData("eng", null, true, false, "English (forced)")]
    [InlineData("fre", null, false, true, "French (SDH)")]
    [InlineData(null, null, false, false, "Subtitles")]
    [InlineData("eng", "Commentary", true, false, "English (Commentary, forced)")]
    [InlineData("eng", "English", false, false, "English")]
    public void Labels_NameTheLanguageAndFlags(string? language, string? title, bool forced, bool sdh, string expected)
    {
        Assert.Equal(expected, SubtitleNames.Label(language, title, forced, sdh));
    }

    [Theory]
    [InlineData("subrip", true)]
    [InlineData("ASS", true)]
    [InlineData("mov_text", true)]
    [InlineData("webvtt", true)]
    [InlineData("hdmv_pgs_subtitle", false)]
    [InlineData("dvd_subtitle", false)]
    [InlineData(null, false)]
    public void OnlyTextCodecsAreOffered(string? codec, bool expected)
    {
        Assert.Equal(expected, SubtitleNames.IsTextCodec(codec));
    }

    [Theory]
    [InlineData("eng", true)]
    [InlineData("English", true)]
    [InlineData("forced", false)]
    [InlineData("und", false)]
    [InlineData("", false)]
    public void IsLanguage_KnowsCodesAndNames(string text, bool expected)
    {
        Assert.Equal(expected, AudioTrackLabels.IsLanguage(text));
    }
}

public sealed class SubtitleTextTests
{
    [Fact]
    public void Srt_BecomesWebVtt_WithDotsInTimes_AndNoStyleCodes()
    {
        var srt = "1\r\n00:00:01,500 --> 00:00:03,250\r\n{\\an8}Hello <i>there</i>\r\n\r\n2\r\n01:02:03,004 --> 01:02:04,000\r\nBye\r\n";

        var vtt = SubtitleText.SrtToVtt(srt);

        Assert.StartsWith("WEBVTT\n\n", vtt);
        Assert.Contains("00:00:01.500 --> 00:00:03.250", vtt);
        Assert.Contains("01:02:03.004 --> 01:02:04.000", vtt);
        Assert.Contains("Hello <i>there</i>", vtt);
        Assert.DoesNotContain("an8", vtt);
        Assert.DoesNotContain("\r", vtt);
        Assert.DoesNotContain(",", vtt.Replace("Hello", string.Empty)); // no decimal commas left in the times
    }

    [Fact]
    public void Decode_ReadsUtf8WithOrWithoutABom_AndFallsBackToLatin1()
    {
        var withBom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("caf\u00e9")).ToArray();

        Assert.Equal("caf\u00e9", SubtitleText.Decode(withBom));
        Assert.Equal("caf\u00e9", SubtitleText.Decode(Encoding.UTF8.GetBytes("caf\u00e9")));
        Assert.Equal("caf\u00e9", SubtitleText.Decode([0x63, 0x61, 0x66, 0xE9]));
    }

    [Fact]
    public void Vtt_IsKept_AHeaderIsAdded_AndNonsenseIsRefused()
    {
        Assert.Equal("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nHi\n", SubtitleText.NormaliseVtt("\uFEFFWEBVTT\n\n00:00:01.000 --> 00:00:02.000\nHi\n"));
        Assert.StartsWith("WEBVTT\n\n", SubtitleText.NormaliseVtt("00:00:01.000 --> 00:00:02.000\nHi\n"));
        Assert.Null(SubtitleText.NormaliseVtt("this is not a subtitle file"));
    }
}

public sealed class SubtitleServiceTests
{
    private sealed class FakeSource(SubtitleSet? set) : ISubtitleSource
    {
        public Task<SubtitleSet?> FindAsync(Guid fileId, CancellationToken cancellationToken) => Task.FromResult(set);
    }

    private sealed class FakeFiles : ISubtitleFiles
    {
        public Dictionary<string, byte[]> Contents { get; } = [];

        public byte[]? Read(string fullPath, int maxBytes) => Contents.GetValueOrDefault(fullPath);
    }

    private sealed class FakeConverter : ISubtitleConverter
    {
        public List<(string Input, int? Ordinal)> Calls { get; } = [];

        public Task<string?> ToVttAsync(string binDirectory, string inputPath, int? subtitleOrdinal, CancellationToken cancellationToken)
        {
            Calls.Add((inputPath, subtitleOrdinal));
            return Task.FromResult<string?>("WEBVTT\n\nconverted\n");
        }
    }

    private const string Video = "/media/Harbor Lights.mkv";

    private static SidecarFile Sidecar(string fileName)
    {
        var parsed = SubtitleNames.ParseSidecar("Harbor Lights.mkv", fileName)!;
        return new SidecarFile(parsed, "/media/" + fileName);
    }

    private static (SubtitleService Service, FakeFiles Files, FakeConverter Converter) Make(SubtitleSet? set)
    {
        var files = new FakeFiles();
        var converter = new FakeConverter();
        return (new SubtitleService(new FakeSource(set), files, converter), files, converter);
    }

    private static SubtitleSet Set(string? bin, IReadOnlyList<SidecarFile> sidecars, params EmbeddedSubtitle[] embedded) =>
        new(Video, bin, sidecars, embedded);

    [Fact]
    public async Task List_PutsEnglishFirst_ThenByName_AndSkipsPictureSubtitles()
    {
        var (service, _, _) = Make(Set("/bin",
            [Sidecar("Harbor Lights.fre.srt"), Sidecar("Harbor Lights.eng.srt")],
            new EmbeddedSubtitle(0, "ita", null, "subrip", false),
            new EmbeddedSubtitle(1, "eng", null, "hdmv_pgs_subtitle", false),
            new EmbeddedSubtitle(2, "eng", "Commentary", "ass", false)));

        var tracks = await service.ListAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(new[] { "English", "English (Commentary)", "French", "Italian" }, tracks.Select(t => t.Label).ToArray());
        Assert.DoesNotContain(tracks, t => t.Id == "e1");
    }

    [Fact]
    public async Task List_NumbersTracksThatWouldLookTheSame()
    {
        var (service, _, _) = Make(Set(null, [Sidecar("Harbor Lights.en.srt"), Sidecar("Harbor Lights.eng.vtt")]));

        var tracks = await service.ListAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(new[] { "English", "English (2)" }, tracks.Select(t => t.Label).ToArray());
    }

    [Fact]
    public async Task List_IsEmpty_ForAnUnknownFile()
    {
        var (service, _, _) = Make(null);

        Assert.Empty(await service.ListAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Get_ConvertsSrtInProcess_AndServesVttAsItIs()
    {
        var set = Set("/bin", [Sidecar("Harbor Lights.eng.srt"), Sidecar("Harbor Lights.fre.vtt")]);
        var (service, files, converter) = Make(set);
        files.Contents["/media/Harbor Lights.eng.srt"] = Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nHi\n");
        files.Contents["/media/Harbor Lights.fre.vtt"] = Encoding.UTF8.GetBytes("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nSalut\n");
        var tracks = await service.ListAsync(Guid.NewGuid(), CancellationToken.None);

        var english = await service.GetVttAsync(Guid.NewGuid(), tracks.Single(t => t.Label == "English").Id, CancellationToken.None);
        var french = await service.GetVttAsync(Guid.NewGuid(), tracks.Single(t => t.Label == "French").Id, CancellationToken.None);

        Assert.Contains("00:00:01.000 --> 00:00:02.000", english);
        Assert.StartsWith("WEBVTT", english);
        Assert.Contains("Salut", french);
        Assert.Empty(converter.Calls);
    }

    [Fact]
    public async Task Get_SendsAssFilesAndEmbeddedStreamsToFfmpeg()
    {
        var set = Set("/bin", [Sidecar("Harbor Lights.eng.ass")], new EmbeddedSubtitle(3, "ita", null, "subrip", false));
        var (service, _, converter) = Make(set);
        var tracks = await service.ListAsync(Guid.NewGuid(), CancellationToken.None);

        var ass = await service.GetVttAsync(Guid.NewGuid(), tracks.Single(t => t.Label == "English").Id, CancellationToken.None);
        var embedded = await service.GetVttAsync(Guid.NewGuid(), "e3", CancellationToken.None);

        Assert.Equal("WEBVTT\n\nconverted\n", ass);
        Assert.Equal("WEBVTT\n\nconverted\n", embedded);
        Assert.Equal(new (string, int?)[] { ("/media/Harbor Lights.eng.ass", null), (Video, 3) }, converter.Calls.ToArray());
    }

    [Fact]
    public async Task Get_WithoutFfmpeg_CannotConvertAssOrEmbedded_ButStillServesSrt()
    {
        var set = Set(null, [Sidecar("Harbor Lights.eng.ass")], new EmbeddedSubtitle(0, "ita", null, "subrip", false));
        var (service, _, converter) = Make(set);

        Assert.Null(await service.GetVttAsync(Guid.NewGuid(), "e0", CancellationToken.None));
        Assert.Null(await service.GetVttAsync(Guid.NewGuid(), "s0", CancellationToken.None));
        Assert.Empty(converter.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x1")]
    [InlineData("s")]
    [InlineData("s1234")]
    [InlineData("../s0")]
    [InlineData("s0/../s1")]
    [InlineData("s9")]
    [InlineData("e9")]
    [InlineData("s0\n")]
    public async Task Get_RefusesIdsThatAreNotThisFilesTracks(string trackId)
    {
        var (service, files, _) = Make(Set("/bin", [Sidecar("Harbor Lights.eng.srt")]));
        files.Contents["/media/Harbor Lights.eng.srt"] = Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nHi\n");

        Assert.Null(await service.GetVttAsync(Guid.NewGuid(), trackId, CancellationToken.None));
    }

    [Fact]
    public void StreamLayoutParser_ReadsSubtitleStreams_CountedAmongSubtitlesOnly()
    {
        const string json = """
            {"streams":[
              {"codec_type":"video","codec_name":"h264","width":1920},
              {"codec_type":"audio","codec_name":"aac","channels":2},
              {"codec_type":"subtitle","codec_name":"subrip","tags":{"language":"eng","title":"Full"},"disposition":{"default":1,"forced":0}},
              {"codec_type":"subtitle","codec_name":"hdmv_pgs_subtitle","tags":{"language":"fre"},"disposition":{"forced":1}}
            ]}
            """;

        var layout = StreamLayoutParser.Parse(json);

        Assert.Equal(2, layout.Subtitles!.Count);
        Assert.Equal(new EmbeddedSubtitle(0, "eng", "Full", "subrip", false), layout.Subtitles[0]);
        Assert.Equal(new EmbeddedSubtitle(1, "fre", null, "hdmv_pgs_subtitle", true), layout.Subtitles[1]);
        Assert.Single(layout.AudioTracks);
    }
}
