using System;
using System.IO;
using System.Text;

namespace Ramnap.Core;

/// <summary>
/// Dependency-free file logger writing to %AppData%\RAMnap\logs\ramnap.log with 2 MB rotation.
/// </summary>
public static class AppLogger
{
    private const long MaxBytes = 2L * 1024L * 1024L;
    private static readonly object Sync = new();

    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RAMnap", "logs");

    public static string LogPath => Path.Combine(LogDirectory, "ramnap.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null)
    {
        var full = ex == null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}";
        Write("ERROR", full);
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(LogDirectory);
                RotateIfNeeded();
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Never crash the app from logging failure
        }
    }

    private static void RotateIfNeeded()
    {
        if (!File.Exists(LogPath)) return;
        var info = new FileInfo(LogPath);
        if (info.Length < MaxBytes) return;

        var backup = LogPath + ".1";
        if (File.Exists(backup)) File.Delete(backup);
        File.Move(LogPath, backup);
    }
}

