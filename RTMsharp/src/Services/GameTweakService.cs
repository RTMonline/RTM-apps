using System;
using System.IO;

namespace RTMsharp.Services;

/// <summary>
/// Faithful reproduction of AOSharp.Tweaks.LargeAddressAwareTweak (AOSharp.exe, type token
/// 0x02000013). Given the Anarchy Online install folder it runs the same flow as the original Run()
/// (token 0x06000094):
///   1. preflight (refuse on the "new engine", refuse if files are locked),
///   2. back up Anarchy.exe and AnarchyOnline.exe as "&lt;exe&gt;_&lt;version&gt;.bak",
///   3. NOP/jmp-patch the integrity check in Anarchy.exe (the launcher),
///   4. set the Large-Address-Aware flag in AnarchyOnline.exe (the client).
/// The byte patterns and constants below are read verbatim from the decompiled IL.
/// </summary>
public sealed class GameTweakService
{
    // Real patterns from LargeAddressAwareTweak..ctor (token 0x06000093).
    public const string IntegrityCheckFind = "E8 ?? ?? ?? ?? 84 C0 75 ?? 39 1D ?? ?? ?? ?? 75 ?? 8B CF";
    public const string IntegrityCheckReplace = "90 90 90 90 90 90 90 EB ?? 39 1D ?? ?? ?? ?? ?? ?? ?? ??";

    /// <summary>Preflight codes, same numeric values as the original enum.</summary>
    public enum PreflightCheckResult
    {
        Passed = 0,
        NewEngineNotSupported = 4,     // already LAA on the new engine
        CannotOpenAnarchyExe = 5,
        CannotOpenAnarchyOnlineExe = 6,
        IntegrityAddressNotFound = 8,
    }

    private readonly string _installPath;
    private readonly string _anarchyExePath;         // Anarchy.exe  (the launcher)
    private readonly string _anarchyOnlineExePath;   // AnarchyOnline.exe (the client)
    private readonly string _version;
    private readonly string _anarchyExeBackupPath;
    private readonly string _anarchyOnlineExeBackupPath;

    public GameTweakService(string installPath)
    {
        _installPath = installPath;
        _anarchyExePath = Path.Combine(installPath, "Anarchy.exe");
        _anarchyOnlineExePath = Path.Combine(installPath, "AnarchyOnline.exe");
        var versionFile = Path.Combine(installPath, "version.id");
        _version = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : "unknown";
        _anarchyExeBackupPath = $"{_anarchyExePath}_{_version}.bak";
        _anarchyOnlineExeBackupPath = $"{_anarchyOnlineExePath}_{_version}.bak";
    }

    /// <summary>The "new engine" ships Cheetah.dll and already supports LAA, so the tweak is refused.</summary>
    public bool IsNewEngine() => File.Exists(Path.Combine(_installPath, "Cheetah.dll"));

    public static bool CanOpenFileForWriting(string path)
    {
        try
        {
            using var s = new FileInfo(path).Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            s.Close();
            return true;
        }
        catch { return false; }
    }

    public PreflightCheckResult RunIntegrityPreflight()
    {
        if (IsNewEngine()) return PreflightCheckResult.NewEngineNotSupported;
        if (!CanOpenFileForWriting(_anarchyExePath)) return PreflightCheckResult.CannotOpenAnarchyExe;

        // The integrity pattern must be found exactly once (original compares hit counts).
        var find = new BinaryPatternReplacer(IntegrityCheckFind, IntegrityCheckReplace);
        var findHits = find.Find(File.ReadAllBytes(_anarchyExePath));
        return findHits.Count == 1 ? PreflightCheckResult.Passed : PreflightCheckResult.IntegrityAddressNotFound;
    }

    public PreflightCheckResult RunLaaPreflight()
    {
        if (IsNewEngine()) return PreflightCheckResult.NewEngineNotSupported;
        return CanOpenFileForWriting(_anarchyOnlineExePath)
            ? PreflightCheckResult.Passed
            : PreflightCheckResult.CannotOpenAnarchyOnlineExe;
    }

    /// <summary>The full original flow. Throws with a clear message if a preflight fails.</summary>
    public void Run()
    {
        var integrity = RunIntegrityPreflight();
        if (integrity != PreflightCheckResult.Passed)
            throw new InvalidOperationException("Integrity check preflight failed: " + integrity);
        var laa = RunLaaPreflight();
        if (laa != PreflightCheckResult.Passed)
            throw new InvalidOperationException("Large address aware preflight failed: " + laa);

        BackupFiles();
        new BinaryPatternReplacer(IntegrityCheckFind, IntegrityCheckReplace)
            .FindAndReplace(_anarchyExePath, replace: true);
        LargeAddressAwareService.ApplyToFile(_anarchyOnlineExePath, backup: false);
    }

    private void BackupFiles()
    {
        File.Copy(_anarchyExePath, _anarchyExeBackupPath, overwrite: true);
        File.Copy(_anarchyOnlineExePath, _anarchyOnlineExeBackupPath, overwrite: true);
    }
}
