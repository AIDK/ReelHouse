using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Live;
using Reelhouse.Application.Playback.Subtitles;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Playback.Subtitles;

/// <summary>
/// Finds the subtitle files next to a video (same folder, same name start) and the text streams inside it. The
/// video path comes from the library and is re-checked there; nothing from a request becomes part of a path.
/// </summary>
public sealed class SubtitleSource(IServiceScopeFactory scopes, IStreamInspector inspector) : ISubtitleSource
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (long Size, long Ticks, IReadOnlyList<EmbeddedSubtitle> Streams)> _streams = new();

    public async Task<SubtitleSet?> FindAsync(Guid fileId, CancellationToken cancellationToken)
    {
        string path;
        string? bin;
        long size;
        long ticks;

        await using (var scope = scopes.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var playable = await services.GetRequiredService<PlaybackService>().ResolveSourceAsync(fileId, cancellationToken);
            var file = playable is null ? null : await services.GetRequiredService<IMediaItemStore>().FindAsync(fileId, cancellationToken);
            if (playable is null || file is null)
            {
                return null;
            }

            path = playable.FullPath;
            size = file.SizeBytes;
            ticks = file.LastWriteUtc.Ticks;
            bin = await services.GetRequiredService<IFfmpegSettings>().GetBinDirectoryAsync(cancellationToken);
        }

        var sidecars = FindSidecars(path);

        IReadOnlyList<EmbeddedSubtitle> embedded = [];
        if (!string.IsNullOrWhiteSpace(bin))
        {
            if (_streams.TryGetValue(fileId, out var cached) && cached.Size == size && cached.Ticks == ticks)
            {
                embedded = cached.Streams;
            }
            else
            {
                var layout = await inspector.InspectAsync(bin, path, cancellationToken);
                if (layout is not null)
                {
                    embedded = layout.Subtitles ?? [];
                    _streams[fileId] = (size, ticks, embedded);
                }
            }
        }

        return new SubtitleSet(path, bin, sidecars, embedded);
    }

    private static List<SidecarFile> FindSidecars(string videoPath)
    {
        var result = new List<SidecarFile>();
        var directory = Path.GetDirectoryName(videoPath);
        if (directory is null || !Directory.Exists(directory))
        {
            return result;
        }

        var videoName = Path.GetFileName(videoPath);
        try
        {
            foreach (var candidate in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(candidate);
                var parsed = SubtitleNames.ParseSidecar(videoName, name);
                if (parsed is null || (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                result.Add(new SidecarFile(parsed, candidate));
                if (result.Count >= SubtitleService.MaxTracks)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder simply has no subtitle files.
        }

        return result;
    }
}

public sealed class SubtitleFileReader : ISubtitleFiles
{
    public byte[]? Read(string fullPath, int maxBytes)
    {
        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists || info.Length > maxBytes || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            return File.ReadAllBytes(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>Runs ffmpeg to produce WebVTT. Arguments go through ArgumentList only; output is capped; the process tree is killed on timeout.</summary>
public sealed class FfmpegSubtitleConverter : ISubtitleConverter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

    public async Task<string?> ToVttAsync(string binDirectory, string inputPath, int? subtitleOrdinal, CancellationToken cancellationToken)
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
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };

        var arguments = new List<string> { "-v", "error", "-nostdin", "-i", inputPath };
        if (subtitleOrdinal is { } ordinal)
        {
            arguments.Add("-map");
            arguments.Add($"0:s:{ordinal}");
        }

        arguments.AddRange(["-f", "webvtt", "-"]);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return null;
            }
        }
        catch (Win32Exception)
        {
            return null;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);

        try
        {
            var output = new StringBuilder();
            var stdout = ReadAsync(process, output, limit.Token);
            var stderr = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            await Task.WhenAll(stdout, stderr);

            return process.ExitCode == 0 && output.Length > 0 && output.Length <= SubtitleText.MaxBytes
                ? output.ToString()
                : null;
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return null;
        }
    }

    private static async Task ReadAsync(Process process, StringBuilder output, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        while (true)
        {
            var read = await process.StandardOutput.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0)
            {
                return;
            }

            if (output.Length <= SubtitleText.MaxBytes)
            {
                output.Append(buffer, 0, read);
            }
        }
    }
}
