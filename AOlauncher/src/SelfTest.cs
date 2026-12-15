using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace AoLauncher
{
    // Headless logic checks for `AoLauncher.exe --self-test`. Runs in a throwaway data folder,
    // never reads or writes Windows Credential Manager, never starts the game and never sends
    // keys. Exit code 0 = all passed, 1 = at least one failure.
    public static class SelfTest
    {
        private static readonly List<string> Report = new List<string>();
        private static int _pass, _fail;

        public static int Run(out string report)
        {
            Report.Clear(); _pass = 0; _fail = 0;
            string origDir = AppPaths.DataDir;
            string tmp = Path.Combine(Path.GetTempPath(), "AoLauncher-selftest-" + Guid.NewGuid().ToString("N"));
            AppPaths.DataDir = tmp;
            Line("AoLauncher self-test, version " + VersionText());
            try
            {
                Step("version is read from the assembly", TestVersion);
                Step("fresh store seeds three layouts", TestFreshSeed);
                Step("store save/load round trip", TestRoundTrip);
                Step("legacy layout names are migrated", TestLegacyMigration);
                Step("deleted standard layout stays deleted", TestNoReseed);
                Step("unreadable store is kept, not overwritten", TestCorruptStore);
                Step("add layout validates and tiles", TestAddLayout);
                Step("remove layout removes its loadouts", TestRemoveLayout);
                Step("missing accounts are detected", TestMissingAccounts);
                Step("settings round trip", TestSettingsRoundTrip);
                Step("legacy exepath.txt seeds settings", TestLegacyExePath);
                Step("unreadable settings are kept", TestCorruptSettings);
                Step("settings copy/restore (Settings window Cancel)", TestSettingsCopy);
                Step("window outer-size maths", TestOuterSize);
                Step("launch validation", TestLaunchValidation);
            }
            finally
            {
                AppPaths.DataDir = origDir;
                try { Directory.Delete(tmp, true); } catch { }
            }
            Line("");
            Line(_fail == 0 ? "PASS: " + _pass + " checks" : "FAIL: " + _fail + " of " + (_pass + _fail) + " checks failed");
            report = string.Join(Environment.NewLine, Report);
            return _fail == 0 ? 0 : 1;
        }

        public static string VersionText()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? v.ToString(2) : "?";
        }

        // ---------------- helpers ----------------
        private static void Line(string s) { Report.Add(s); }

        private static void Step(string name, Action test)
        {
            ResetDir();
            try { test(); _pass++; Line("ok    " + name); }
            catch (Exception ex) { _fail++; Line("FAIL  " + name + ": " + ex.Message); }
        }

        private static void ResetDir()
        {
            if (Directory.Exists(AppPaths.DataDir)) Directory.Delete(AppPaths.DataDir, true);
            Directory.CreateDirectory(AppPaths.DataDir);
        }

        private static void Check(bool cond, string what) { if (!cond) throw new Exception(what); }

        // ---------------- tests ----------------
        private static void TestVersion()
        {
            Check(Assembly.GetExecutingAssembly().GetName().Version.Major >= 1, "assembly version missing");
        }

        private static void TestFreshSeed()
        {
            var s = Store.Load();
            Check(s.LoadError == null, "unexpected load error");
            Check(s.Layouts.Select(l => l.Name).SequenceEqual(new[] { "Clientx1", "Clientx2", "Clientx3" }), "seed names");
            Check(s.Layouts[2].Positions.Count == 3, "Clientx3 position count");
            Check(s.Loadouts.Count == 0, "fresh store has loadouts");
        }

        private static void TestRoundTrip()
        {
            var s = Store.Load();
            s.Loadouts.Add(new Loadout
            {
                Name = "Team", LayoutName = "Clientx2", Pinned = true,
                Assignments = new List<Assignment> { new Assignment { CredentialTarget = "main", CharacterSlot = 3 } }
            });
            s.Layouts[0].Positions[0].X = 123;
            s.Save();
            Check(!File.Exists(Store.CurrentPath + ".tmp"), "temp file left behind");
            var r = Store.Load();
            Check(r.Loadouts.Count == 1 && r.Loadouts[0].Pinned, "loadout/pin lost");
            Check(r.Loadouts[0].Assignments[0].CharacterSlot == 3, "slot lost");
            Check(r.Layouts[0].Positions[0].X == 123, "position lost");
            r.Save(); // second save goes through File.Replace
            Check(Store.Load().Loadouts.Count == 1, "second save lost data");
        }

        private static void TestLegacyMigration()
        {
            File.WriteAllText(Store.CurrentPath,
                "{\"Layouts\":[{\"Name\":\"Dual\",\"Positions\":[{\"Label\":\"A\"},{\"Label\":\"B\"}]}]," +
                "\"Loadouts\":[{\"Name\":\"Old\",\"LayoutName\":\"Dual\",\"Assignments\":null}]}");
            var s = Store.Load();
            Check(s.Layouts.Count == 1 && s.Layouts[0].Name == "Clientx2", "layout not renamed");
            Check(s.Loadouts[0].LayoutName == "Clientx2", "loadout not repointed");
            Check(s.Loadouts[0].Assignments != null, "null assignments not repaired");
        }

        private static void TestNoReseed()
        {
            var s = Store.Load();
            s.RemoveLayout(s.Layouts.First(l => l.Name == "Clientx1"));
            s.Save();
            var r = Store.Load();
            Check(r.Layouts.Count == 2 && r.Layouts.All(l => l.Name != "Clientx1"), "Clientx1 came back");
        }

        private static void TestCorruptStore()
        {
            File.WriteAllText(Store.CurrentPath, "{ this is not json");
            var s = Store.Load();
            Check(!string.IsNullOrEmpty(s.LoadError), "no load error reported");
            var copies = Directory.GetFiles(AppPaths.DataDir, "store.json.bad-*");
            Check(copies.Length == 1, "bad copy not kept");
            Check(File.ReadAllText(copies[0]).StartsWith("{ this is not json"), "bad copy content differs");
            Check(s.Layouts.Count == 3, "fallback store not seeded");
        }

        private static void TestAddLayout()
        {
            var s = Store.Load();
            string err;
            Check(s.AddLayout("", 2, 1920, out err) == null && err != null, "empty name accepted");
            Check(s.AddLayout("clientx2", 2, 1920, out err) == null, "duplicate name accepted (case)");
            Check(s.AddLayout("Big", 0, 1920, out err) == null, "0 clients accepted");
            Check(s.AddLayout("Big", Store.MaxClients + 1, 1920, out err) == null, "too many clients accepted");
            var l = s.AddLayout("  Quad  ", 4, 2000, out err);
            Check(l != null && err == null, "valid layout refused: " + err);
            Check(l.Name == "Quad", "name not trimmed");
            Check(l.Positions.Count == 4 && l.Positions[3].X == 1500 && l.Positions[3].W == 500, "tiling wrong");
            Check(l.Positions[0].Label == "Client 1", "position label");
        }

        private static void TestRemoveLayout()
        {
            var s = Store.Load();
            s.Loadouts.Add(new Loadout { Name = "A", LayoutName = "Clientx2" });
            s.Loadouts.Add(new Loadout { Name = "B", LayoutName = "Clientx2" });
            s.Loadouts.Add(new Loadout { Name = "C", LayoutName = "Clientx3" });
            int n = s.RemoveLayout(s.Layouts.First(l => l.Name == "Clientx2"));
            Check(n == 2, "removed count " + n);
            Check(s.Loadouts.Count == 1 && s.Loadouts[0].Name == "C", "wrong loadouts left");
        }

        private static void TestMissingAccounts()
        {
            var lo = new Loadout
            {
                Assignments = new List<Assignment>
                {
                    new Assignment { CredentialTarget = "main" },
                    new Assignment { CredentialTarget = "gone" },
                    new Assignment { CredentialTarget = "gone" },
                    new Assignment { CredentialTarget = "" }
                }
            };
            var miss = Store.MissingAccounts(lo, new List<string> { "main", "alt" });
            Check(miss.Count == 1 && miss[0] == "gone", "missing list wrong");
        }

        private static void TestSettingsRoundTrip()
        {
            var s = AppSettings.Load();
            Check(s.ExePath == AppPaths.DefaultExePath, "default exe path");
            s.ExePath = @"D:\Games\AO\AnarchyOnline.exe";
            s.AhkScriptPath = @"D:\x.ahk";
            s.Save();
            var r = AppSettings.Load();
            Check(r.ExePath == @"D:\Games\AO\AnarchyOnline.exe" && r.AhkScriptPath == @"D:\x.ahk", "values lost");
        }

        private static void TestLegacyExePath()
        {
            File.WriteAllText(Path.Combine(AppPaths.DataDir, "exepath.txt"), @"  E:\AO\AnarchyOnline.exe  ");
            Check(AppSettings.Load().ExePath == @"E:\AO\AnarchyOnline.exe", "legacy path not used");
        }

        private static void TestCorruptSettings()
        {
            File.WriteAllText(AppSettings.CurrentPath, "garbage");
            var s = AppSettings.Load();
            Check(s.LoadError != null, "no load error");
            Check(Directory.GetFiles(AppPaths.DataDir, "settings.json.bad-*").Length == 1, "bad copy not kept");
        }

        private static void TestSettingsCopy()
        {
            var s = new AppSettings { ExePath = "a", AhkScriptPath = "b", AoSharpPath = "c" };
            var snap = s.Copy();
            s.ExePath = "changed"; s.AoSharpPath = "changed";
            s.CopyFrom(snap);
            Check(s.ExePath == "a" && s.AhkScriptPath == "b" && s.AoSharpPath == "c", "restore failed");
        }

        private static void TestOuterSize()
        {
            // 8px side borders, 31px title+bottom: outer 1616x1071 for a 1600x1040 client.
            var wr = new Native.RECT { Left = 100, Top = 50, Right = 100 + 816, Bottom = 50 + 631 };
            var cr = new Native.RECT { Left = 0, Top = 0, Right = 800, Bottom = 600 };
            int w, h;
            Native.OuterSize(wr, cr, 1600, 1040, out w, out h);
            Check(w == 1616 && h == 1071, "got " + w + "x" + h);
        }

        private static void TestLaunchValidation()
        {
            string exe = Path.Combine(AppPaths.DataDir, "AnarchyOnline.exe");
            File.WriteAllText(exe, "");
            var accts = new List<string> { "main" };
            var good = new List<PositionRow> { new PositionRow { Label = "A", CredentialTarget = "main", CharacterSlot = 2 } };
            Check(LaunchCheck.Problems(exe, good, accts).Count == 0, "valid team refused");
            Check(LaunchCheck.Problems(exe + "x", good, accts).Count == 1, "missing exe not caught");
            var bad = new List<PositionRow>
            {
                new PositionRow { Label = "A", CredentialTarget = "", CharacterSlot = 1 },
                new PositionRow { Label = "B", CredentialTarget = "gone", CharacterSlot = 1 },
                new PositionRow { Label = "C", CredentialTarget = "main", CharacterSlot = 0 },
                new PositionRow { Label = "D", CredentialTarget = "main", CharacterSlot = LaunchCheck.MaxSlot + 1 }
            };
            Check(LaunchCheck.Problems(exe, bad, accts).Count == 4, "bad rows not all caught");
        }
    }
}
