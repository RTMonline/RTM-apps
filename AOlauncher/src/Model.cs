using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AoLauncher
{
    // A named on-screen spot within a Layout: a label plus the window rectangle.
    public class Position : INotifyPropertyChanged
    {
        public string Label { get; set; } = "";

        private int _x, _y, _w = 1280, _h = 720;
        public int X { get { return _x; } set { _x = value; Ch(nameof(X)); } }
        public int Y { get { return _y; } set { _y = value; Ch(nameof(Y)); } }
        public int W { get { return _w; } set { _w = value; Ch(nameof(W)); } }
        public int H { get { return _h; } set { _h = value; Ch(nameof(H)); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Ch(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }

    // How many clients and where they sit. Positions.Count == client count.
    public class Layout
    {
        public string Name { get; set; } = "";
        public List<Position> Positions { get; set; } = new List<Position>();

        // The dark ComboBox's closed box renders the selected item via ToString() (its custom
        // template doesn't push DisplayMemberPath to the selection box), so surface the friendly
        // name here instead of the default "AoLauncher.Layout" type string.
        public override string ToString() { return Name; }
    }

    // One character at one position: which account, which character row (1-based).
    public class Assignment
    {
        public string CredentialTarget { get; set; } = "";
        public int CharacterSlot { get; set; } = 1;
    }

    // A saved character set bound to a Layout: a complete, launchable team.
    // A favorite is a Loadout with Pinned = true (shown as a card under the header).
    public class Loadout
    {
        public string Name { get; set; } = "";
        public string LayoutName { get; set; } = "";
        public List<Assignment> Assignments { get; set; } = new List<Assignment>();
        public bool Pinned { get; set; } = false;

        // Shown in the loadout dropdown (which lists every layout's loadouts) so same-named
        // loadouts on different layouts are distinguishable.
        [JsonIgnore]
        public string Display { get { return Name + "  (" + LayoutName + ")"; } }

        // Same reason as Layout.ToString: the closed combo falls back to ToString(), so return
        // the readable display string rather than "AoLauncher.Loadout".
        public override string ToString() { return Display; }
    }

    // One editable builder row: a fixed position label + the account/character for it.
    // Transient UI object; persisted only as an Assignment inside a Loadout.
    public class PositionRow : INotifyPropertyChanged
    {
        public string Label { get; set; } = "";

        private string _cred = "";
        public string CredentialTarget { get { return _cred; } set { _cred = value; Ch(nameof(CredentialTarget)); } }

        private int _slot = 1;
        public int CharacterSlot { get { return _slot; } set { _slot = value; Ch(nameof(CharacterSlot)); } }

        private string _status = "";
        public string Status { get { return _status; } set { _status = value; Ch(nameof(Status)); } }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Ch(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }

    // Persists layouts + loadouts to one JSON file in AppPaths.DataDir (store.json).
    public class Store
    {
        public const int MaxClients = 8;

        public List<Layout> Layouts { get; set; } = new List<Layout>();
        public List<Loadout> Loadouts { get; set; } = new List<Loadout>();

        // Set if a load failed (so the UI can show it instead of silently starting fresh).
        [JsonIgnore] public string LoadError { get; set; }

        public static string CurrentPath { get { return Path.Combine(AppPaths.DataDir, "store.json"); } }

        public static Store Load()
        {
            string path = CurrentPath;
            try
            {
                if (File.Exists(path))
                {
                    var s = JsonConvert.DeserializeObject<Store>(File.ReadAllText(path));
                    if (s != null)
                    {
                        if (s.Layouts == null) s.Layouts = new List<Layout>();
                        if (s.Loadouts == null) s.Loadouts = new List<Loadout>();
                        s.Layouts.RemoveAll(l => l == null);
                        s.Loadouts.RemoveAll(l => l == null);
                        foreach (var lo in s.Loadouts)
                            if (lo.Assignments == null) lo.Assignments = new List<Assignment>();
                        s.MigrateLegacyNames();
                        s.EnsureSeedLayouts();
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                // Never let the next Save overwrite a file we could not read: keep a copy first.
                string copy = AppPaths.KeepBadCopy(path);
                var bad = new Store();
                bad.EnsureSeedLayouts();
                bad.LoadError = ex.Message + (copy != null ? "  (unreadable file kept as " + copy + ")" : "");
                return bad;
            }
            var fresh = new Store();
            fresh.EnsureSeedLayouts();
            return fresh;
        }

        // Throws on failure; callers report it.
        public void Save()
        {
            AppPaths.SafeWrite(CurrentPath, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        // One-time rename of the original layout names to the Clientx<N> scheme. Keeps existing
        // stores working: any saved Loadout that pointed at "Solo"/"Dual"/"Trip" is repointed to
        // the new layout name so it still resolves. Idempotent (re-running does nothing).
        private static readonly Dictionary<string, string> LegacyLayoutRenames =
            new Dictionary<string, string> { { "Solo", "Clientx1" }, { "Dual", "Clientx2" }, { "Trip", "Clientx3" } };

        public void MigrateLegacyNames()
        {
            foreach (var l in Layouts)
                if (l.Name != null && LegacyLayoutRenames.TryGetValue(l.Name, out var nn)) l.Name = nn;
            foreach (var lo in Loadouts)
                if (lo.LayoutName != null && LegacyLayoutRenames.TryGetValue(lo.LayoutName, out var nn)) lo.LayoutName = nn;
        }

        // Seed the three standard layouts when there are none (first run, or every layout was
        // deleted). Placeholder rectangles; the user refines them in the Screen Layout editor.
        // Seeding only into an empty list means a deleted standard layout stays deleted.
        public void EnsureSeedLayouts()
        {
            if (Layouts.Count > 0) return;
            Layouts.Add(new Layout
            {
                Name = "Clientx1",
                Positions = new List<Position> { new Position { Label = "Center", X = 320, Y = 80, W = 1280, H = 800 } }
            });
            Layouts.Add(new Layout
            {
                Name = "Clientx2",
                Positions = new List<Position>
                {
                    new Position { Label = "Center-Left",  X = 0,   Y = 80, W = 960, H = 800 },
                    new Position { Label = "Center-Right", X = 960, Y = 80, W = 960, H = 800 }
                }
            });
            Layouts.Add(new Layout
            {
                Name = "Clientx3",
                Positions = new List<Position>
                {
                    new Position { Label = "Far Left",  X = 0,    Y = 80, W = 640, H = 800 },
                    new Position { Label = "Center",    X = 640,  Y = 80, W = 640, H = 800 },
                    new Position { Label = "Far Right", X = 1280, Y = 80, W = 640, H = 800 }
                }
            });
        }

        // Create a layout with `count` positions tiled side by side across `screenWidth`.
        // Returns null and sets `error` if the name or count is not valid.
        public Layout AddLayout(string name, int count, int screenWidth, out string error)
        {
            name = (name ?? "").Trim();
            error = null;
            if (name.Length == 0) { error = "Layout name is required."; return null; }
            if (Layouts.Any(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
            { error = "A layout named '" + name + "' already exists."; return null; }
            if (count < 1 || count > MaxClients) { error = "Clients must be 1 to " + MaxClients + "."; return null; }
            if (screenWidth < 640) screenWidth = 1920;

            var layout = new Layout { Name = name };
            int w = screenWidth / count;
            for (int i = 0; i < count; i++)
                layout.Positions.Add(new Position { Label = "Client " + (i + 1), X = i * w, Y = 80, W = w, H = 800 });
            Layouts.Add(layout);
            return layout;
        }

        public List<Loadout> LoadoutsUsing(Layout layout)
        {
            return Loadouts.Where(lo => lo.LayoutName == layout.Name).ToList();
        }

        // Remove a layout and every loadout bound to it. Returns how many loadouts went with it.
        public int RemoveLayout(Layout layout)
        {
            var dead = LoadoutsUsing(layout);
            foreach (var lo in dead) Loadouts.Remove(lo);
            Layouts.Remove(layout);
            return dead.Count;
        }

        // Account labels a loadout uses that are not in `knownLabels` (deleted or never saved).
        public static List<string> MissingAccounts(Loadout lo, ICollection<string> knownLabels)
        {
            return lo.Assignments
                .Select(a => a.CredentialTarget)
                .Where(t => !string.IsNullOrEmpty(t) && !knownLabels.Contains(t))
                .Distinct().ToList();
        }
    }
}
