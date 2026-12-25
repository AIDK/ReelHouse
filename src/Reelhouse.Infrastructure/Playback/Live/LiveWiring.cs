using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Live;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Playback.Live;

/// <summary>Reads stream details with ffprobe. Arguments go through ArgumentList only; output is capped; the process tree is killed on timeout.</summary>
public sealed class FfprobeStreamInspector : IStreamInspector
{
    private const int MaxOutputCharacters = 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async Task<StreamLayout?> InspectAsync(string binDirectory, string fullPath, CancellationToken cancellationToken)
    {
        var executable = Path.Combine(binDirectory, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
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
            CreateNoWindow = true,
        };

        foreach (var argument in new[] { "-v", "error", "-print_format", "json", "-show_entries", "stream=codec_type,codec_name,channels,width:stream_tags=language,title:stream_disposition=default,forced", "--", fullPath })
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

            return process.ExitCode == 0 && output.Length <= MaxOutputCharacters
                ? StreamLayoutParser.Parse(output.ToString())
                : null;
        }
        catch (JsonException)
        {
            return null;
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

            if (output.Length <= MaxOutputCharacters)
            {
                output.Append(buffer, 0, read);
            }
        }
    }
}

/// <summary>The video encoder choice, stored as the <c>video.encoder</c> setting (auto, gpu or cpu).</summary>
public sealed class LiveSettings(ReelhouseDbContext db, TimeProvider time)
{
    public const string EncoderKey = "video.encoder";

    public async Task<VideoEncoderMode> GetEncoderAsync(CancellationToken cancellationToken)
    {
        var setting = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == EncoderKey, cancellationToken);
        return setting?.Value switch
        {
            "gpu" => VideoEncoderMode.Gpu,
            "cpu" => VideoEncoderMode.Cpu,
            _ => VideoEncoderMode.Auto,
        };
    }

    public async Task SaveEncoderAsync(VideoEncoderMode mode, CancellationToken cancellationToken)
    {
        var value = mode switch
        {
            VideoEncoderMode.Gpu => "gpu",
            VideoEncoderMode.Cpu => "cpu",
            _ => "auto",
        };

        var now = time.GetUtcNow().UtcDateTime;
        var existing = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == EncoderKey, cancellationToken);
        if (existing is null)
        {
            db.AppSettings.Add(AppSetting.Create(EncoderKey, value, now));
        }
        else
        {
            existing.Update(value, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Looks a file up in its own scope, because the live stream service lives as long as the app.</summary>
public sealed class LiveSourceLookup(IServiceScopeFactory scopes, IStreamInspector inspector) : ILiveSourceLookup
{
    // Track lists by file, valid while the file's size and write time are unchanged.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (long Size, long Ticks, IReadOnlyList<AudioTrack> Tracks)> _tracks = new();

    public const string NoFfmpegMessage = "FFmpeg is not set up. An administrator can set the FFmpeg folder on the Settings page.";
    public const string UnknownLengthMessage = "This file's length is not known yet. An administrator can run a library scan, then try again.";

    public async Task<IReadOnlyList<AudioTrack>?> ListAudioTracksAsync(Guid fileId, CancellationToken cancellationToken)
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

        if (_tracks.TryGetValue(fileId, out var cached) && cached.Size == size && cached.Ticks == ticks)
        {
            return cached.Tracks;
        }

        if (string.IsNullOrWhiteSpace(bin))
        {
            return null;
        }

        var layout = await inspector.InspectAsync(bin, path, cancellationToken);
        if (layout is null)
        {
            return null;
        }

        _tracks[fileId] = (size, ticks, layout.AudioTracks);
        return layout.AudioTracks;
    }

    public async Task<(LiveSource? Source, string? Error)> ResolveAsync(Guid fileId, bool copyVideo, int? audioOrdinal, CancellationToken cancellationToken)
    {
        string path;
        double? duration;
        string? bin;
        VideoEncoderMode mode;

        await using (var scope = scopes.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var playable = await services.GetRequiredService<PlaybackService>().ResolveSourceAsync(fileId, cancellationToken);
            var file = playable is null ? null : await services.GetRequiredService<IMediaItemStore>().FindAsync(fileId, cancellationToken);
            if (playable is null || file is null)
            {
                return (null, null);
            }

            path = playable.FullPath;
            duration = file.DurationSeconds;
            bin = await services.GetRequiredService<IFfmpegSettings>().GetBinDirectoryAsync(cancellationToken);
            mode = await services.GetRequiredService<LiveSettings>().GetEncoderAsync(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(bin))
        {
            return (null, NoFfmpegMessage);
        }

        // A converted picture needs the length to build the playlist; a copied one does not.
        if (!copyVideo && duration is not > 0)
        {
            return (null, UnknownLengthMessage);
        }

        var layout = await inspector.InspectAsync(bin, path, cancellationToken);
        var tracks = layout?.AudioTracks ?? [];
        var ordinal = audioOrdinal is { } chosen && chosen >= 0 && chosen < tracks.Count
            ? chosen
            : AudioTrackSelector.Choose(tracks);
        return (new LiveSource(fileId, path, duration ?? 0, layout?.VideoWidth, ordinal, bin, mode, copyVideo), null);
    }
}

/// <summary>Ends idle live sessions, stops jobs that run far ahead, and clears temporary files at start and stop.</summary>
public sealed class LiveMaintenanceService(
    LiveStreamService live,
    ILiveStorage storage,
    IOptions<Reelhouse.Application.Configuration.ReelhouseOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        storage.WipeAll();
        RemoveOldAudioCache();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                live.Maintain();
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
    }

    // Earlier versions kept converted audio copies here. They are no longer used, so free the disk space.
    private void RemoveOldAudioCache()
    {
        try
        {
            var folder = Path.Combine(options.Value.ResolveDataFolder(), "audio-cache");
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort; tried again at the next start.
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        live.Shutdown();
        return base.StopAsync(cancellationToken);
    }
}
