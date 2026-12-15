using System;
using System.IO;

namespace AoLauncher
{
    // Where the launcher keeps its per-user data, plus safe file helpers.
    // All user data (layouts, loadouts, settings, error log) lives in DataDir, never next to
    // the exe, so a release zip carries no personal data and every user starts clean.
    public static class AppPaths
    {
        public const string DefaultExePath = @"C:\Funcom\Anarchy Online\AnarchyOnline.exe";

        private static string _dataDir;

        // %AppData%\AoLauncher unless overridden with --data-dir (self-test, screenshots).
        public static string DataDir
        {
            get
            {
                return _dataDir ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AoLauncher");
            }
            set { _dataDir = value; }
        }

        public static string ErrorLog { get { return Path.Combine(DataDir, "error.log"); } }

        // Write via a temp file, then swap it in, so a crash or full disk mid-write never
        // leaves a half-written (and therefore unreadable) data file behind.
        public static void SafeWrite(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        // Keep a copy of a file that failed to load, so the next save cannot destroy it.
        // Returns the copy's path, or null if no copy could be made.
        public static string KeepBadCopy(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string copy = path + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(path, copy, true);
                return copy;
            }
            catch { return null; }
        }

        public static void LogError(string what, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(ErrorLog, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + what +
                    Environment.NewLine + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }
}
