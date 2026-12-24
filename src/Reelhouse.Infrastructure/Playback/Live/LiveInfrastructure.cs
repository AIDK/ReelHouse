using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Playback.Live;

namespace Reelhouse.Infrastructure.Playback.Live;

/// <summary>An ffmpeg process writing segments. Arguments are an ArgumentList; error output is capped and logged.</summary>
public sealed class FfmpegLiveJob : ILiveJob
{
    private const int MaxErrorCharacters = 4000;

    private readonly Process _process;
    private readonly ILogger _logger;
    private readonly System.Text.StringBuilder _errors = new();
    private volatile bool _stoppedOnPurpose;

    internal FfmpegLiveJob(Process process, ILogger logger)
    {
        _process = process;
        _logger = logger;
        process.EnableRaisingEvents = true;
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (_errors)
                {
                    if (_errors.Length < MaxErrorCharacters)
                    {
                        _errors.AppendLine(e.Data);
                    }
                }
            }
        };
        process.Exited += (_, _) =>
        {
            if (Failed)
            {
                lock (_errors)
                {
                    _logger.LogWarning("Live ffmpeg stopped with an error: {Errors}", _errors.ToString().Trim());
                }
            }
        };
    }

    public bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public bool Failed
    {
        get
        {
            try
            {
                return _process.HasExited && !_stoppedOnPurpose && _process.ExitCode != 0;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    public void Stop()
    {
        _stoppedOnPurpose = true;
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(2000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // Already gone.
        }
    }
}

public sealed class FfmpegLiveJobStarter(ILogger<FfmpegLiveJobStarter> logger) : ILiveJobStarter
{
    public ILiveJob? Start(string binDirectory, IReadOnlyList<string> arguments)
    {
        var executable = Path.Combine(binDirectory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
        if (!File.Exists(executable))
        {
            return null;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            RedirectStandardInput = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = startInfo };
        try
        {
            var job = new FfmpegLiveJob(process, logger);
            if (!process.Start())
            {
                process.Dispose();
                return null;
            }

            process.BeginErrorReadLine();
            return job;
        }
        catch (Win32Exception)
        {
            process.Dispose();
            return null;
        }
    }
}

/// <summary>Live segments live in the data folder under <c>live-temp</c>, one folder per session.</summary>
public sealed class LiveStorage(IOptions<ReelhouseOptions> options) : ILiveStorage
{
    private string Root => Path.Combine(options.Value.ResolveDataFolder(), "live-temp");

    public string Prepare(Guid sessionId)
    {
        var folder = FolderFor(sessionId);
        Directory.CreateDirectory(folder);
        return folder;
    }

    public bool SegmentExists(Guid sessionId, int index) => File.Exists(SegmentPath(sessionId, index));

    public string SegmentPath(Guid sessionId, int index)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return Path.Combine(FolderFor(sessionId), LivePlan.SegmentName(index));
    }

    public string? ReadPlaylist(Guid sessionId)
    {
        var path = Path.Combine(FolderFor(sessionId), LivePlan.PlaylistFileName);
        try
        {
            // ffmpeg may be rewriting the file; read it without blocking it.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // not written yet, or being replaced
        }
    }

    public void DeleteSegmentsBelow(Guid sessionId, int index)
    {
        var folder = FolderFor(sessionId);
        if (index <= 0 || !Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("seg-*.ts"))
        {
            if (LivePlan.TryParseSegmentName(file.Name, out var number) && number < index)
            {
                TryDelete(file.FullName);
            }
        }
    }

    public void DeleteSession(Guid sessionId)
    {
        var folder = FolderFor(sessionId);
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ffmpeg may still hold a file; the next startup wipe removes it.
        }
    }

    public void WipeAll()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                foreach (var directory in new DirectoryInfo(Root).EnumerateDirectories())
                {
                    try
                    {
                        directory.Delete(recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Try again next time.
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing to clean.
        }
    }

    // The folder name is a GUID produced here, never text from a request.
    private string FolderFor(Guid sessionId) => Path.Combine(Root, sessionId.ToString("N"));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use; deleted later.
        }
    }
}
