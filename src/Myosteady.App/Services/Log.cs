using System.IO;

namespace Myosteady.App.Services;

/// <summary>
/// Tiny local rolling log. Only lifecycle and error events belong here: never cursor
/// coordinates, raw motion traces, or foreground app names.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1_000_000;
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message} ({exception.GetType().Name}: {exception.Message})");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDirectory);
                var path = AppPaths.LogPath;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    var backup = path + ".1";
                    if (File.Exists(backup))
                    {
                        File.Delete(backup);
                    }

                    File.Move(path, backup);
                }

                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
