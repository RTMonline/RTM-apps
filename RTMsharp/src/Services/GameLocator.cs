using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace RTMsharp.Services;

/// <summary>Finds the Anarchy Online client, on disk and as a running process.</summary>
public static class GameLocator
{
    // The AO client process/exe names seen in the wild. "AnarchyOnline" is the retail client.
    public static readonly string[] ProcessNames = { "AnarchyOnline", "anarchyonline", "AOClient", "testclient" };

    private static readonly string[] CommonDirs =
    {
        @"C:\Funcom\Anarchy Online",
        @"C:\Program Files (x86)\Funcom\Anarchy Online",
        @"C:\Program Files\Funcom\Anarchy Online",
        @"C:\GridStream Productions\Anarchy Online",
    };

    /// <summary>All running AO client process ids (one per logged-in character/window).</summary>
    public static IReadOnlyList<int> RunningClientPids()
    {
        var pids = new List<int>();
        foreach (var name in ProcessNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(name))
                    pids.Add(p.Id);
            }
            catch { /* access denied etc. */ }
        }
        return pids;
    }

    /// <summary>Is any AO client process running? Returns one id, or null.</summary>
    public static int? RunningClientPid()
    {
        foreach (var name in ProcessNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var p = Process.GetProcessesByName(name).FirstOrDefault();
                if (p is not null) return p.Id;
            }
            catch { /* access denied etc. — keep looking */ }
        }
        return null;
    }

    /// <summary>
    /// Best guess at the client exe on disk: the configured path, else a running client's exe, else the
    /// common install folders. Null if none is found.
    /// </summary>
    public static string? FindClientExe(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            return configuredPath;

        if (RunningClientExe() is { } running)
            return running;

        foreach (var dir in CommonDirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var exe in new[] { "AnarchyOnline.exe", "AOClient.exe" })
            {
                var full = Path.Combine(dir, exe);
                if (File.Exists(full)) return full;
            }
        }
        return null;
    }

    /// <summary>The exe of a running AO client (installs outside the common folders, e.g. E:\AO1), or null.</summary>
    public static string? RunningClientExe()
    {
        foreach (var pid in RunningClientPids())
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                var exe = p.MainModule?.FileName;
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
            }
            catch { /* access denied (e.g. game running as admin) — try the next */ }
        }
        return null;
    }
}
