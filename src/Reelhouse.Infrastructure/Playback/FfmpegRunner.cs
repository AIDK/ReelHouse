using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Reelhouse.Application.Playback.Conversion;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>
/// Runs ffmpeg from the user's FFmpeg folder. Arguments go through ArgumentList only, error output is capped
/// and logged (never shown to visitors), and a timed-out or cancelled run has its whole process tree killed.
/// </summary>
public sealed class FfmpegRunner(ILogger<FfmpegRunner> logger) : IFfmpegRunner
{
    private const int MaxErrorCharacters = 4000;

    public async Task<FfmpegRunResult> RunAsync(
        string binDirectory,
        IReadOnlyList<string> arguments,
        double? durationSeconds,
        TimeSpan timeout,
        Action<int> progress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binDirectory);

        var executable = Path.Combine(binDirectory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
        if (!File.Exists(executable))
        {
            return FfmpegRunResult.Fail("ffmpeg was not found in the FFmpeg folder.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return FfmpegRunResult.Fail("ffmpeg could not be started.");
            }
        }
        catch (Win32Exception)
        {
            return FfmpegRunResult.Fail("ffmpeg could not be started.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        var errors = new StringBuilder();
        try
        {
            var stdout = ReadProgressAsync(process, durationSeconds, progress, limit.Token);
            var stderr = ReadErrorsAsync(process, errors, limit.Token);

            await process.WaitForExitAsync(limit.Token);
            await Task.WhenAll(stdout, stderr);

            if (process.ExitCode != 0)
            {
                logger.LogWarning("ffmpeg exited with code {Code}: {Errors}", process.ExitCode, errors.ToString().Trim());
                return FfmpegRunResult.Fail("ffmpeg could not convert this file.");
            }

            return FfmpegRunResult.Ok();
        }
        catch (OperationCanceledException)
        {
            KillProcessTree(process);
            await WaitBrieflyForExitAsync(process);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return FfmpegRunResult.Fail("The conversion took too long.");
        }
    }

    private static async Task ReadProgressAsync(Process process, double? durationSeconds, Action<int> progress, CancellationToken cancellationToken)
    {
        var last = -1;
        while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
        {
            var percent = ConversionRules.ParseProgress(line, durationSeconds);
            if (percent is { } value && value != last)
            {
                last = value;
                progress(value);
            }
        }
    }

    private static async Task ReadErrorsAsync(Process process, StringBuilder errors, CancellationToken cancellationToken)
    {
        var buffer = new char[1024];
        while (true)
        {
            var read = await process.StandardError.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0)
            {
                return;
            }

            if (errors.Length < MaxErrorCharacters)
            {
                errors.Append(buffer, 0, Math.Min(read, MaxErrorCharacters - errors.Length));
            }
        }
    }

    // The caller deletes the half-finished file next, which fails on Windows while ffmpeg still holds it.
    private static async Task WaitBrieflyForExitAsync(Process process)
    {
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(wait.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
        {
            // Gave up waiting; startup cleanup removes any leftover.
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
            // Already exited.
        }
    }
}
