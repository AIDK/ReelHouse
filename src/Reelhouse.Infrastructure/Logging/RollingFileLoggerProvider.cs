using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Reelhouse.Infrastructure.Logging;

/// <summary>
/// Writes log lines to daily files in a folder (reelhouse-yyyyMMdd.log, then reelhouse-yyyyMMdd.1.log and so on
/// when a file reaches the size limit) and deletes log files older than the retention period. Writing happens on
/// a background thread through a bounded queue, so a slow disk never slows a request; if the queue is full or the
/// disk fails, lines are dropped rather than blocking or crashing the server.
/// </summary>
public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    public const string FilePrefix = "reelhouse-";
    public const string FileSuffix = ".log";
    public const int QueueSize = 10_000;

    private readonly string _folder;
    private readonly int _retentionDays;
    private readonly long _maxFileBytes;
    private readonly TimeProvider _time;
    private readonly Channel<string> _queue = Channel.CreateBounded<string>(
        new BoundedChannelOptions(QueueSize) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    private readonly Task _worker;

    public RollingFileLoggerProvider(string folder, int retentionDays = 14, long maxFileBytes = 10 * 1024 * 1024, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentOutOfRangeException.ThrowIfLessThan(retentionDays, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFileBytes, 1024);

        _folder = folder;
        _retentionDays = retentionDays;
        _maxFileBytes = maxFileBytes;
        _time = time ?? TimeProvider.System;
        _worker = Task.Run(RunAsync);
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, this);

    /// <summary>Stops accepting lines, writes what is queued and closes the file.</summary>
    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _worker.Wait(TimeSpan.FromSeconds(5));
    }

    internal void Enqueue(string line) => _queue.Writer.TryWrite(line);

    private async Task RunAsync()
    {
        StreamWriter? writer = null;
        var day = default(DateOnly);
        try
        {
            await foreach (var line in _queue.Reader.ReadAllAsync())
            {
                try
                {
                    var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
                    if (writer is null || today != day || writer.BaseStream.Length >= _maxFileBytes)
                    {
                        writer?.Dispose();
                        writer = null;
                        Directory.CreateDirectory(_folder);
                        DeleteOldFiles();
                        day = today;
                        writer = OpenFor(today);
                    }

                    await writer.WriteLineAsync(line);
                    await writer.FlushAsync();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The line is dropped; the next one tries to open a file again.
                    writer?.Dispose();
                    writer = null;
                }
            }
        }
        finally
        {
            writer?.Dispose();
        }
    }

    private StreamWriter OpenFor(DateOnly day)
    {
        var baseName = FilePrefix + day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        for (var part = 0; part < 1000; part++)
        {
            var name = part == 0 ? baseName + FileSuffix : $"{baseName}.{part}{FileSuffix}";
            var path = Path.Combine(_folder, name);
            if (File.Exists(path) && new FileInfo(path).Length >= _maxFileBytes)
            {
                continue;
            }

            return new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
        }

        throw new IOException("Too many log files for one day.");
    }

    private void DeleteOldFiles()
    {
        var cutoff = _time.GetUtcNow().UtcDateTime.AddDays(-_retentionDays);
        foreach (var path in Directory.EnumerateFiles(_folder, FilePrefix + "*" + FileSuffix))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(path) < cutoff)
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file that cannot be deleted now is tried again the next day.
            }
        }
    }

    private sealed class FileLogger(string category, RollingFileLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            // One event is one line, so a message with line breaks cannot forge another log entry.
            var message = formatter(state, exception).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
            var line = $"{owner._time.GetUtcNow().UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ} [{Short(logLevel)}] {category}: {message}";
            if (exception is not null)
            {
                line += Environment.NewLine + exception;
            }

            owner.Enqueue(line);
        }

        private static string Short(LogLevel level) => level switch
        {
            LogLevel.Trace => "trc",
            LogLevel.Debug => "dbg",
            LogLevel.Information => "inf",
            LogLevel.Warning => "wrn",
            LogLevel.Error => "err",
            LogLevel.Critical => "crt",
            _ => "???",
        };
    }
}
