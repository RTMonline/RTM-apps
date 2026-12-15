using System;
using System.ComponentModel;
using System.IO;
using Newtonsoft.Json;

namespace AoLauncher
{
    // App-wide settings (client path and optional helper programs), persisted to
    // settings.json in AppPaths.DataDir. Kept separate from the layouts/loadouts Store.
    public class AppSettings : INotifyPropertyChanged
    {
        private string _exePath = AppPaths.DefaultExePath;
        public string ExePath
        {
            get { return _exePath; }
            set { _exePath = value; Ch(nameof(ExePath)); }
        }

        // Optional helper programs. Whether they actually launch is a per-session choice made
        // with the checkboxes next to Launch; only these paths are persisted.
        private string _ahkScriptPath = "";
        public string AhkScriptPath
        {
            get { return _ahkScriptPath; }
            set { _ahkScriptPath = value; Ch(nameof(AhkScriptPath)); }
        }

        private string _aoSharpPath = "";
        public string AoSharpPath
        {
            get { return _aoSharpPath; }
            set { _aoSharpPath = value; Ch(nameof(AoSharpPath)); }
        }

        // Set if settings.json could not be read (not saved).
        [JsonIgnore] public string LoadError { get; private set; }

        // ---------- persistence ----------
        public static string CurrentPath { get { return Path.Combine(AppPaths.DataDir, "settings.json"); } }

        public static AppSettings Load()
        {
            string path = CurrentPath;
            string error = null;
            try
            {
                if (File.Exists(path))
                {
                    var s = JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(path));
                    if (s != null) return s;
                }
            }
            catch (Exception ex)
            {
                string copy = AppPaths.KeepBadCopy(path);
                error = ex.Message + (copy != null ? "  (unreadable file kept as " + copy + ")" : "");
            }

            // First run on the settings store: seed from the legacy exepath.txt if it's present,
            // so a machine that was already configured keeps its client path.
            var fresh = new AppSettings { LoadError = error };
            try
            {
                var legacy = Path.Combine(AppPaths.DataDir, "exepath.txt");
                if (File.Exists(legacy))
                {
                    var p = File.ReadAllText(legacy).Trim();
                    if (!string.IsNullOrEmpty(p)) fresh._exePath = p;
                }
            }
            catch { }
            return fresh;
        }

        // Throws on failure; callers report it.
        public void Save()
        {
            AppPaths.SafeWrite(CurrentPath, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        public AppSettings Copy()
        {
            return new AppSettings { _exePath = _exePath, _ahkScriptPath = _ahkScriptPath, _aoSharpPath = _aoSharpPath };
        }

        public void CopyFrom(AppSettings o)
        {
            ExePath = o.ExePath;
            AhkScriptPath = o.AhkScriptPath;
            AoSharpPath = o.AoSharpPath;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Ch(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }
}
