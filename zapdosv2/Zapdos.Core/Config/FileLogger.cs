using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Zapdos.Config;

/// <summary>
/// Thread-safe logger for runtime errors, writing to filelog.txt.
/// Uses async queue processing to avoid blocking caller threads.
/// </summary>
public static class FileLogger
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB
    private const int MaxLogFiles = 5; // Manter últimos 5 arquivos

    private static readonly object _logLock = new object();
    private static readonly BlockingCollection<string> _logQueue = new(1000);
    private static readonly CancellationTokenSource _cts = new();
    private static readonly Task _writerTask;

    static FileLogger()
    {
        _writerTask = Task.Run(ProcessLogQueue);
    }

    public static string LogPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "filelog.txt");

    /// <summary>
    /// Logs a message asynchronously (non-blocking).
    /// </summary>
    public static void Log(string message)
    {
        try
        {
            var logEntry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {message}";

            // Try to add to queue (non-blocking)
            if (!_logQueue.TryAdd(logEntry, 100))
            {
                // Queue full - fallback to synchronous write
                lock (_logLock)
                {
                    File.AppendAllText(LogPath, logEntry + Environment.NewLine);
                }
            }
        }
        catch
        {
            // Fail silently if logging fails
        }
    }

    /// <summary>
    /// Background task that processes log queue.
    /// </summary>
    private static void ProcessLogQueue()
    {
        int writeCount = 0;
        try
        {
            foreach (var entry in _logQueue.GetConsumingEnumerable(_cts.Token))
            {
                try
                {
                    lock (_logLock)
                    {
                        File.AppendAllText(LogPath, entry + Environment.NewLine);
                    }

                    // Check rotation every 100 writes
                    if (++writeCount % 100 == 0)
                    {
                        CheckAndRotateLog();
                    }
                }
                catch
                {
                    // Ignore write errors in background thread
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown
        }
    }

    /// <summary>
    /// Checks if log file needs rotation and performs it if necessary.
    /// </summary>
    private static void CheckAndRotateLog()
    {
        lock (_logLock)
        {
            try
            {
                if (!File.Exists(LogPath))
                    return;

                var fileInfo = new FileInfo(LogPath);
                if (fileInfo.Length < MaxFileSizeBytes)
                    return;

                // Rotate logs
                var baseDir = Path.GetDirectoryName(LogPath)!;
                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var archivePath = Path.Combine(baseDir, $"filelog_{timestamp}.txt");

                // Move current log to archive
                File.Move(LogPath, archivePath);

                // Clean old archives (keep only last N files)
                var archives = Directory.GetFiles(baseDir, "filelog_*.txt")
                    .OrderByDescending(f => f)
                    .Skip(MaxLogFiles - 1)
                    .ToArray();

                foreach (var oldFile in archives)
                {
                    try { File.Delete(oldFile); } catch { }
                }
            }
            catch
            {
                // Ignore rotation errors
            }
        }
    }

    public static void Clear()
    {
        try
        {
            lock (_logLock)
            {
                if (File.Exists(LogPath))
                {
                    File.Delete(LogPath);
                }
            }
        }
        catch
        {
            // Fail silently
        }
    }

    public static void LogSection(string title)
    {
        Log($"--- {title} ---");
    }

    /// <summary>
    /// Flushes pending logs and stops background writer (call on app shutdown).
    /// </summary>
    public static void Shutdown()
    {
        try
        {
            _logQueue.CompleteAdding();
            _cts.Cancel();
            _writerTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch
        {
            // Best effort cleanup
        }
    }
}
