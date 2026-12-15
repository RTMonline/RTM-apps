using System;
using System.IO;

namespace RTMsharp.Services;

/// <summary>Tiny file logger so there's something to open from the "Open logs" button.</summary>
public static class AppLog
{
    private static readonly object Gate = new object();

    public static string Dir => Path.Combine(AppContext.BaseDirectory, "logs");
    public static string FilePath => Path.Combine(Dir, "rtmsharp.log");

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            lock (Gate)
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { /* logging must never throw */ }
    }
}
