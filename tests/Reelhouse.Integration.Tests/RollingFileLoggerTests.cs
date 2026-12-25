using Microsoft.Extensions.Logging;
using Reelhouse.Infrastructure.Logging;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class RollingFileLoggerTests : IDisposable
{
    private sealed class MutableTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"), "logs");
    private readonly MutableTime _time = new(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        var parent = Path.GetDirectoryName(_folder)!;
        if (Directory.Exists(parent))
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Fact]
    public void Writes_OneLinePerEvent_ToTheFileOfTheDay_AndKeepsMessagesOnOneLine()
    {
        using (var provider = new RollingFileLoggerProvider(_folder, time: _time))
        {
            var logger = provider.CreateLogger("Test.Category");
            logger.LogInformation("Server started");
            logger.LogWarning("Line one\nFAKE entry\r\nline three");
        }

        var lines = File.ReadAllLines(Path.Combine(_folder, "reelhouse-20261225.log"));
        Assert.Equal(2, lines.Length);
        Assert.Contains("[inf] Test.Category: Server started", lines[0]);
        Assert.StartsWith("2026-12-25T10:00:00.000Z", lines[0]);
        Assert.Contains("[wrn] Test.Category: Line one FAKE entry  line three", lines[1]);
    }

    [Fact]
    public void StartsAnotherFile_WhenTheSizeLimitIsReached_AndOnANewDay()
    {
        using (var provider = new RollingFileLoggerProvider(_folder, maxFileBytes: 1024, time: _time))
        {
            var logger = provider.CreateLogger("Test");
            for (var i = 0; i < 40; i++)
            {
                logger.LogInformation("{Text}", new string('x', 100));
            }

            WaitForLines(40);
            _time.Now = _time.Now.AddDays(1);
            logger.LogInformation("Next day");
        }

        var names = Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Contains("reelhouse-20261225.log", names);
        Assert.Contains("reelhouse-20261225.1.log", names);
        Assert.Contains("reelhouse-20261226.log", names);
        Assert.All(Directory.GetFiles(_folder).Where(f => f.Contains("20261225", StringComparison.Ordinal)), f => Assert.InRange(new FileInfo(f).Length, 1, 1024 + 200));
    }

    private static int CountLines(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lines = 0;
        while (reader.ReadLine() is not null)
        {
            lines++;
        }

        return lines;
    }

    // Lines are written by a background worker, so wait until it has written them before the clock moves on.
    private void WaitForLines(int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var written = Directory.Exists(_folder)
                ? Directory.GetFiles(_folder).Sum(CountLines)
                : 0;
            if (written >= count)
            {
                return;
            }

            Thread.Sleep(20);
        }
    }

    [Fact]
    public void DeletesOldLogFiles_ButOnlyLogFilesOfItsOwnName()
    {
        Directory.CreateDirectory(_folder);
        var old = Path.Combine(_folder, "reelhouse-20261101.log");
        var recent = Path.Combine(_folder, "reelhouse-20261220.log");
        var other = Path.Combine(_folder, "notes.txt");
        foreach (var file in new[] { old, recent, other })
        {
            File.WriteAllText(file, "x");
        }

        File.SetLastWriteTimeUtc(old, _time.Now.UtcDateTime.AddDays(-40));
        File.SetLastWriteTimeUtc(recent, _time.Now.UtcDateTime.AddDays(-5));
        File.SetLastWriteTimeUtc(other, _time.Now.UtcDateTime.AddDays(-400));

        using (var provider = new RollingFileLoggerProvider(_folder, retentionDays: 14, time: _time))
        {
            provider.CreateLogger("Test").LogInformation("Hello");
        }

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void ALogFolderThatCannotBeUsed_NeverThrowsToTheCaller()
    {
        var blocker = Path.Combine(Path.GetDirectoryName(_folder)!, "logs");
        Directory.CreateDirectory(Path.GetDirectoryName(_folder)!);
        File.WriteAllText(blocker, "a file where the folder should be");

        using var provider = new RollingFileLoggerProvider(blocker, time: _time);
        var logger = provider.CreateLogger("Test");

        logger.LogError(new InvalidOperationException("boom"), "Something failed");
    }
}
