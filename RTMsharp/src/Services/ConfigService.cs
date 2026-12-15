using System;
using System.IO;
using Newtonsoft.Json;
using RTMsharp.Models;

namespace RTMsharp.Services;

/// <summary>Loads and saves the launcher config.json (Newtonsoft.Json, AOSharp's schema).</summary>
public static class ConfigService
{
    public static string DefaultPath =>
        Path.Combine(AppContext.BaseDirectory, "config.json");

    /// <summary>
    /// When true (only the headless --self-test / --screenshot modes), a missing config.json gives the
    /// sample profiles and plugins. A real first run starts with an empty config (no fake entries to delete).
    /// </summary>
    public static bool SampleWhenMissing { get; set; }

    /// <summary>The config a fresh start begins with: empty in normal use, the sample in headless modes.</summary>
    public static AppConfig FreshConfig() => SampleWhenMissing ? SampleConfig() : new AppConfig();

    public static AppConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            return FreshConfig();

        try
        {
            var json = File.ReadAllText(path);
            var cfg = JsonConvert.DeserializeObject<AppConfig>(json);
            return cfg ?? FreshConfig();
        }
        catch (Exception ex)
        {
            // Don't let the next Save() silently overwrite the person's real (but unreadable) config:
            // keep the broken file aside so plugins/profiles can be recovered by hand.
            var keep = $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Copy(path, keep, overwrite: false); } catch { /* best effort */ }
            AppLog.Write($"config.json could not be read ({ex.Message}); kept a copy at {keep} and started fresh.");
            LoadWarning = "Your config.json could not be read, so RTMsharp started with a fresh one.\n" +
                          $"The original was kept as:\n{keep}\n\nReason: {ex.Message}";
            return FreshConfig();
        }
    }

    /// <summary>Set when Load had to discard an unreadable config.json (the View shows it once).</summary>
    public static string? LoadWarning { get; private set; }

    public static void Save(AppConfig config, string? path = null)
    {
        path ??= DefaultPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        // Write to a temp file and swap it in, so a crash mid-save can't leave a half-written config.
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonConvert.SerializeObject(config, Formatting.Indented));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }

    /// <summary>
    /// Plugin id = uppercase MD5 hex (no dashes) of the DLL, reproducing AOSharp.Utils.HashFromFile
    /// (token 0x06000031) — this is why config.json keys look like "5523F58B683260EA93E014FA241C86B1".
    /// </summary>
    public static string PluginId(string filePath)
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
        using (var fs = File.OpenRead(filePath))
            return BitConverter.ToString(md5.ComputeHash(fs)).Replace("-", string.Empty);
    }

    /// <summary>
    /// A neutral sample config for the headless modes (self-test, screenshot), so they show and switch
    /// a populated launcher. Names are placeholders, not copied from anyone. Never used on a real first run.
    /// </summary>
    public static AppConfig SampleConfig()
    {
        var cfg = new AppConfig();
        cfg.Plugins["A1"] = new PluginEntry { Name = "Sample Combat Helper", Version = "1.0.0.0", Path = @"C:\plugins\CombatHelper.dll" };
        cfg.Plugins["B2"] = new PluginEntry { Name = "Sample Mission Roller", Version = "1.2.0.0", Path = @"C:\plugins\MissionRoller.dll" };
        cfg.Plugins["C3"] = new PluginEntry { Name = "Sample Buff Manager", Version = "0.9.0.0", Path = @"C:\plugins\BuffManager.dll" };
        cfg.Profiles.Add(new Profile { Name = "Main", EnabledPlugins = { "A1", "C3" } });
        cfg.Profiles.Add(new Profile { Name = "Alt", EnabledPlugins = { "B2" } });
        return cfg;
    }
}
