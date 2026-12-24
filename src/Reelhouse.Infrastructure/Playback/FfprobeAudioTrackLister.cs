using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Reelhouse.Application.Playback.Conversion;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>Lists a file's audio streams with ffprobe. Arguments go through ArgumentList only; output is capped.</summary>
public sealed class FfprobeAudioTrackLister : IAudioTrackLister
{
    private const int MaxOutputCharacters = 256 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async Task<IReadOnlyList<AudioTrack>?> ListAsync(string binDirectory, string fullPath, CancellationToken cancellationToken)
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

        foreach (var argument in new[] { "-v", "error", "-print_format", "json", "-select_streams", "a", "-show_streams", "--", fullPath })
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
                ? AudioTrackSelector.ParseTracks(output.ToString())
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (OperationCanceledException)
        {
            Kill(process);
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

    private static void Kill(Process process)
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
    }
}
