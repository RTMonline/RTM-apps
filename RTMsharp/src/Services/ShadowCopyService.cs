using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RTMsharp.Services;

/// <summary>
/// Copies plugins to a private folder before the game loads them. The bootstrap loads each plugin
/// with Assembly.LoadFrom, which locks the DLL for as long as it is loaded — so without a copy you
/// can't rebuild a plugin while it's injected. With a copy, the build output stays free; on reload
/// RTMsharp makes a fresh copy and the bootstrap swaps to it.
///
/// Each load gets its own generation folder (shadow\&lt;timestamp&gt;\&lt;n&gt;\), because the previous
/// generation stays locked until the old plugin AppDomain unloads. The plugin's whole build folder is
/// copied (top-level files), since the bootstrap resolves a plugin's dependencies from its own folder.
///
/// Trade-off: a plugin that saves settings next to its own DLL will now write into the copy, and
/// those changes are lost on the next reload. That's why this is opt-in.
/// </summary>
public static class ShadowCopyService
{
    public static string DefaultRoot => Path.Combine(AppContext.BaseDirectory, "shadow");

    private const long MaxFileBytes = 64L * 1024 * 1024;
    private const long MaxFolderBytes = 256L * 1024 * 1024;
    private static readonly string[] CodeExtensions = { ".dll", ".pdb", ".config" };

    /// <summary>
    /// Copy the plugins (and their folders' files) into a new generation folder and return the paths
    /// the game should load, in the same order as <paramref name="pluginPaths"/>.
    /// </summary>
    public static IReadOnlyList<string> Prepare(IReadOnlyList<string> pluginPaths, string? root = null)
    {
        root ??= DefaultRoot;
        var generation = Path.Combine(root,
            DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));

        var copiedDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var plugin in pluginPaths)
        {
            var full = Path.GetFullPath(plugin);
            var srcDir = Path.GetDirectoryName(full) ?? "";
            if (!copiedDirs.TryGetValue(srcDir, out var dstDir))
            {
                dstDir = Path.Combine(generation, copiedDirs.Count.ToString());
                CopyFolder(srcDir, dstDir);
                copiedDirs[srcDir] = dstDir;
            }

            var target = Path.Combine(dstDir, Path.GetFileName(full));
            if (!File.Exists(target)) CopyWithRetry(full, target); // always copy the plugin itself
            result.Add(target);
        }

        AppLog.Write($"Shadow-copied {pluginPaths.Count} plugin(s) from {copiedDirs.Count} folder(s) to {generation}");
        return result;
    }

    private static void CopyFolder(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        var files = new DirectoryInfo(srcDir).GetFiles().Where(f => f.Length <= MaxFileBytes).ToList();

        // A plugin pointed at a huge folder (say, the game folder) — copy only code files.
        if (files.Sum(f => f.Length) > MaxFolderBytes)
            files = files.Where(f => CodeExtensions.Contains(f.Extension.ToLowerInvariant())).ToList();

        foreach (var f in files)
        {
            try { CopyWithRetry(f.FullName, Path.Combine(dstDir, f.Name)); }
            catch (Exception ex) { AppLog.Write($"Shadow copy skipped {f.FullName}: {ex.Message}"); }
        }
    }

    // A build may still be writing the DLL when the watcher fires; retry briefly on sharing errors.
    private static void CopyWithRetry(string src, string dst)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { File.Copy(src, dst, overwrite: true); return; }
            catch (IOException) when (attempt < 8) { System.Threading.Thread.Sleep(250); }
        }
    }

    /// <summary>
    /// Delete generation folders that no live session is loading from. Folders still locked by the
    /// game are skipped silently and retried next time.
    /// </summary>
    public static int Cleanup(IEnumerable<string> pathsInUse, string? root = null)
    {
        root ??= DefaultRoot;
        if (!Directory.Exists(root)) return 0;
        var inUse = pathsInUse.Select(Path.GetFullPath).ToList();
        int deleted = 0;
        foreach (var dir in Directory.GetDirectories(root))
        {
            var prefix = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            if (inUse.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
            try { Directory.Delete(dir, recursive: true); deleted++; }
            catch { /* still locked by an unloading plugin AppDomain */ }
        }
        return deleted;
    }
}
