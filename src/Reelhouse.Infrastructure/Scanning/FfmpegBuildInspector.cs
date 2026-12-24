using System.ComponentModel;
using System.Diagnostics;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>Runs <c>ffmpeg -version</c> from the user's FFmpeg folder to read the build and its licence flags.</summary>
public sealed class FfmpegBuildInspector
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<FfmpegBuildInfo?> InspectAsync(string binDirectory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binDirectory);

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
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-version");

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
            var stdoutTask = process.StandardOutput.ReadToEndAsync(limit.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            var stdout = await stdoutTask;
            await stderrTask;

            return process.ExitCode == 0 ? FfmpegBuildInfo.Parse(stdout) : null;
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
                // The process had already exited.
            }

            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }
}
