using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace RTMsharp.Services;

/// <summary>
/// Starts the Anarchy Online client (the "AO" button), optionally with start parameters such as
/// "IA&lt;address&gt; IP&lt;port&gt; DU" that some players put in their shortcut to skip the launcher.
/// </summary>
public static class GameLauncher
{
    /// <summary>
    /// Turn what the user typed into the game path field into the client exe: a folder becomes
    /// &lt;folder&gt;\AnarchyOnline.exe. Quotes and spaces around it are removed.
    /// </summary>
    public static string NormalizeClientPath(string? input)
    {
        var path = (input ?? "").Trim().Trim('"').Trim();
        if (path.Length == 0) return "";
        if (Directory.Exists(path)) return Path.Combine(path, "AnarchyOnline.exe");
        return path;
    }

    /// <summary>
    /// The start parameters to pass. A pasted whole command line ("E:\...\AnarchyOnline.exe IA... IP... DU")
    /// is accepted too: the program part is dropped when it names the same exe file.
    /// </summary>
    public static string NormalizeArguments(string? args, string exePath)
    {
        var s = (args ?? "").Trim();
        if (s.Length == 0) return "";

        string program, rest;
        if (s.StartsWith("\""))
        {
            int close = s.IndexOf('"', 1);
            if (close < 0) return s;
            program = s.Substring(1, close - 1);
            rest = s.Substring(close + 1);
        }
        else
        {
            int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe < 0) return s;
            int end = exe + 4;
            if (end < s.Length && !char.IsWhiteSpace(s[end])) return s; // ".exe" inside a word, not a program
            program = s.Substring(0, end);
            rest = s.Substring(end);
        }

        bool sameExe = string.Equals(Path.GetFileName(program.Trim()), Path.GetFileName(exePath), StringComparison.OrdinalIgnoreCase);
        return sameExe ? rest.Trim() : s;
    }

    /// <summary>The command line the AO button runs, for tooltips and messages.</summary>
    public static string Describe(string exePath, string? args)
    {
        var a = NormalizeArguments(args, exePath);
        return a.Length == 0 ? $"\"{exePath}\"" : $"\"{exePath}\" {a}";
    }

    /// <summary>
    /// Start the client from its own folder (the game loads its data relative to the working folder).
    /// Returns the new process id. Throws with a readable message when it can't.
    /// </summary>
    public static int Start(string exePath, string? args)
    {
        if (!File.Exists(exePath))
            throw new FileNotFoundException($"The game client was not found: {exePath}. Set it in Tweaks.");
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = NormalizeArguments(args, exePath),
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
            UseShellExecute = false,
        };
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the game.");
            return p.Id;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 740) // the exe asks for administrator rights
        {
            psi.UseShellExecute = true; // lets Windows show the UAC prompt
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Windows did not start the game.");
            return p.Id;
        }
    }
}
