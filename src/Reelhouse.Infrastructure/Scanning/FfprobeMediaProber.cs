using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>
/// Runs ffprobe from the user's FFmpeg folder. Arguments go through ArgumentList only, output is capped,
/// and a timed-out or oversized run has its whole process tree killed.
/// </summary>
public sealed class FfprobeMediaProber : IMediaProber
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Cap on probe output, counted in characters (JSON from ffprobe is ASCII in practice).</summary>
    public const int MaxOutputCharacters = 1024 * 1024;

    private const int BufferSize = 4096;

    private readonly TimeSpan _timeout;

    public FfprobeMediaProber()
        : this(DefaultTimeout)
    {
    }

    public FfprobeMediaProber(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        _timeout = timeout;
    }

    public async Task<ProbeOutcome> ProbeAsync(string binDirectory, string fullPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        var executable = Path.Combine(binDirectory, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (!File.Exists(executable))
        {
            return ProbeOutcome.Unavailable("ffprobe was not found in the FFmpeg folder.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        foreach (var argument in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", "--", fullPath })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return ProbeOutcome.Unavailable("ffprobe could not be started.");
            }
        }
        catch (Win32Exception)
        {
            return ProbeOutcome.Unavailable("ffprobe could not be started.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);

        try
        {
            var stdoutTask = ReadCappedAsync(process, limit.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(limit.Token);

            await process.WaitForExitAsync(limit.Token);
            var stdout = await stdoutTask;
            await stderrTask;

            if (stdout is null)
            {
                return ProbeOutcome.Failed("The probe output was too large.");
            }

            if (process.ExitCode != 0)
            {
                return ProbeOutcome.Failed("FFprobe could not read this file.");
            }

            return ProbeOutcome.Probed(ProbeOutputParser.Parse(stdout));
        }
        catch (JsonException)
        {
            return ProbeOutcome.Failed("The FFprobe output was not understood.");
        }
        catch (OperationCanceledException)
        {
            KillProcessTree(process);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return ProbeOutcome.Failed("The file took too long to probe.");
        }
    }

    /// <summary>Returns the stdout text, or null after killing the process when the cap is exceeded.</summary>
    private static async Task<string?> ReadCappedAsync(Process process, CancellationToken cancellationToken)
    {
        var buffer = new char[BufferSize];
        var text = new StringBuilder();

        while (true)
        {
            var read = await process.StandardOutput.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0)
            {
                return text.ToString();
            }

            if (text.Length + read > MaxOutputCharacters)
            {
                KillProcessTree(process);
                return null;
            }

            text.Append(buffer, 0, read);
        }
    }

    private static void KillProcessTree(Process process)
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
            // The process had already exited.
        }
    }
}
