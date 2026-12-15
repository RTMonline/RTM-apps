using System.Diagnostics;
using System.IO;
using RTMsharp.Models;

namespace RTMsharp.Services;

/// <summary>
/// Turns a chosen DLL into a PluginEntry the way AOSharp's Add-Plugin does
/// (AddPluginButton_Click, token 0x060000a6): Name = FileVersionInfo.ProductName,
/// Version = FileVersionInfo.FileVersion, keyed by the DLL's MD5; with the original's path checks.
/// </summary>
public static class PluginImport
{
    /// <summary>Returns an error message to show the user, or null if the path is acceptable.</summary>
    public static string? ValidatePluginPath(string? dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath))
            return "No plugin path specified.";

        // The original rejects the intermediate \obj\ build folder and suggests \bin\.
        if (dllPath.ToLowerInvariant().Contains("\\obj\\"))
            return "Plugin path should not include \\obj\\. Did you mean "
                   + dllPath.Replace("\\obj\\", "\\bin\\") + "?";

        return null;
    }

    /// <summary>Build the plugin entry from the DLL's version info, like the original.</summary>
    public static PluginEntry BuildPluginEntry(string dllPath)
    {
        string name = Path.GetFileNameWithoutExtension(dllPath);
        string version = "1.0.0.0";
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(dllPath);
            if (!string.IsNullOrWhiteSpace(vi.ProductName)) name = vi.ProductName!.Trim();
            if (!string.IsNullOrWhiteSpace(vi.FileVersion)) version = vi.FileVersion!.Trim();
        }
        catch { /* not a versioned assembly — fall back to the file name */ }

        return new PluginEntry { Name = name, Version = version, Path = dllPath };
    }
}
