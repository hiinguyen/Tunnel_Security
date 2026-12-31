using System;
using System.IO;

namespace Station.Services;

/// <summary>
/// Appends unexpected-error details to <c>%LOCALAPPDATA%\TunnelSecurity\logs\station-errors.log</c>.
/// Release builds run without a debugger, so <c>Debug.WriteLine</c> output is lost; this file is
/// the only record of an error that the UI swallowed.
/// </summary>
public static class CrashLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TunnelSecurity",
        "logs",
        "station-errors.log");

    public static void Write(string source, Exception exception)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);

                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxBytes)
                {
                    File.Move(LogPath, LogPath + ".old", overwrite: true);
                }

                File.AppendAllText(
                    LogPath,
                    $"[{DateTimeOffset.Now:O}] {source}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch (Exception ex)
        {
            // A logger must never throw into the code path it is reporting on.
            System.Diagnostics.Debug.WriteLine($"[CrashLog] could not write log: {ex.Message}");
        }
    }
}
