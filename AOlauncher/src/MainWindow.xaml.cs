using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace AoLauncher
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private readonly Store _store;
        private bool _loading;

        public ObservableCollection<Layout> Layouts { get; } = new ObservableCollection<Layout>();
        public ObservableCollection<Loadout> AllLoadouts { get; } = new ObservableCollection<Loadout>();
        // Pinned loadouts shown as cards under the header.
        public ObservableCollection<Loadout> Favorites { get; } = new ObservableCollection<Loadout>();
        public ObservableCollection<string> AccountLabels { get; } = new ObservableCollection<string>();
        // The builder rows for the current layout (one per position).
        public ObservableCollection<PositionRow> Rows { get; } = new ObservableCollection<PositionRow>();

        private Layout _layout;
        public Layout CurrentLayout
        {
            get { return _layout; }
            set
            {
                if (ReferenceEquals(_layout, value)) return;
                _layout = value;
                OnChanged(nameof(CurrentLayout));
                if (!_loading)
                {
                    _loadout = null; OnChanged(nameof(CurrentLoadout)); // manual layout pick = ad-hoc
                    UpdateStar();
                    BuildRows();
                }
            }
        }

        private Loadout _loadout;
        public Loadout CurrentLoadout
        {
            get { return _loadout; }
            set
            {
                _loadout = value;
                OnChanged(nameof(CurrentLoadout));
                if (_loadout != null && !_loading) FillRowsFromLoadout(_loadout);
                UpdateStar();
            }
        }

        // App-wide settings (client path, helper programs), edited in the Settings window.
        private readonly AppSettings _settings;

        // Per-session helper toggles (default off, not persisted): the checkboxes above Launch.
        private bool _launchAhk;
        public bool LaunchAhk
        {
            get { return _launchAhk; }
            set { _launchAhk = value; OnChanged(nameof(LaunchAhk)); }
        }

        private bool _launchAoSharp;
        public bool LaunchAoSharp
        {
            get { return _launchAoSharp; }
            set { _launchAoSharp = value; OnChanged(nameof(LaunchAoSharp)); }
        }

        // Non-null while a launch is running; the Launch button then acts as Stop.
        private CancellationTokenSource _launchCts;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;

            // Title carries the version (single source of truth: <Version> in the .csproj).
            string vs = SelfTest.VersionText();
            Title = "AO Launcher v" + vs;
            HeaderVersion.Text = "v" + vs;

            _store = Store.Load();
            foreach (var l in _store.Layouts) Layouts.Add(l);
            RefreshAllLoadouts();
            RefreshFavorites();

            _settings = AppSettings.Load();
            RefreshAccounts();

            // No auto-select: open with the Layout combo on its "Select" prompt so the client
            // count is always a deliberate pick (favorites fill it in on click).
            UpdateStar();

            Log("Data folder: " + AppPaths.DataDir);
            Log("Loaded " + _store.Layouts.Count + " layout(s), " + _store.Loadouts.Count + " loadout(s), " +
                AccountLabels.Count + " account(s).");
            if (!string.IsNullOrEmpty(_store.LoadError)) Warn("Your saved layouts/loadouts could not be read: " + _store.LoadError);
            if (!string.IsNullOrEmpty(_settings.LoadError)) Warn("Your settings could not be read: " + _settings.LoadError);
        }

        // ---------- saving ----------
        // Every store write goes through here so a disk/permission error is reported, not a crash.
        private bool SaveStore()
        {
            try { _store.Save(); return true; }
            catch (Exception ex)
            {
                AppPaths.LogError("Saving " + Store.CurrentPath, ex);
                Warn("Could not save to " + Store.CurrentPath + ":\n" + ex.Message);
                return false;
            }
        }

        private void Warn(string msg)
        {
            Log(msg);
            MessageBox.Show(this, msg, "AO Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private bool Confirm(string msg)
        {
            return MessageBox.Show(this, msg, "AO Launcher", MessageBoxButton.YesNo,
                                   MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        // ---------- builder rows ----------
        private void BuildRows()
        {
            Rows.Clear();
            if (_layout == null) return;
            foreach (var p in _layout.Positions)
                Rows.Add(new PositionRow { Label = p.Label });
        }

        private void FillRowsFromLoadout(Loadout lo)
        {
            var layout = Layouts.FirstOrDefault(l => l.Name == lo.LayoutName);
            if (layout == null) { Log("Layout '" + lo.LayoutName + "' for this loadout no longer exists."); return; }

            _loading = true;
            CurrentLayout = layout;
            _loading = false;

            BuildRows();
            for (int i = 0; i < Rows.Count && i < lo.Assignments.Count; i++)
            {
                Rows[i].CredentialTarget = lo.Assignments[i].CredentialTarget;
                Rows[i].CharacterSlot = lo.Assignments[i].CharacterSlot;
            }
            LoadoutName.Text = lo.Name;
            MarkMissingAccounts();
        }

        // A row whose account was deleted shows an empty account box; say why in its status.
        private void MarkMissingAccounts()
        {
            foreach (var r in Rows)
            {
                bool missing = !string.IsNullOrEmpty(r.CredentialTarget) && !AccountLabels.Contains(r.CredentialTarget);
                if (missing) r.Status = "Account '" + r.CredentialTarget + "' is not saved";
                else if (r.Status.StartsWith("Account '")) r.Status = "";
            }
        }

        private void RefreshAllLoadouts()
        {
            AllLoadouts.Clear();
            foreach (var lo in _store.Loadouts) AllLoadouts.Add(lo);
        }

        // ---------- loadouts ----------
        private void SaveLoadout_Click(object sender, RoutedEventArgs e)
        {
            var name = LoadoutName.Text.Trim();
            if (string.IsNullOrEmpty(name)) { Log("Loadout name is required."); return; }
            if (CurrentLayout == null) { Log("Pick a layout first."); return; }

            var lo = _store.Loadouts.FirstOrDefault(x => x.Name == name && x.LayoutName == CurrentLayout.Name);
            if (lo == null) { lo = new Loadout { Name = name, LayoutName = CurrentLayout.Name }; _store.Loadouts.Add(lo); }
            lo.Assignments = Rows.Select(r => new Assignment
            {
                CredentialTarget = r.CredentialTarget,
                CharacterSlot = r.CharacterSlot
            }).ToList();

            if (!SaveStore()) return;
            RefreshAllLoadouts();
            RefreshFavorites();
            _loading = true;   // the rows already hold this loadout; don't rebuild them
            CurrentLoadout = lo;
            _loading = false;
            Log("Saved loadout '" + name + "' for " + CurrentLayout.Name + ".");
        }

        private void DeleteLoadout_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentLoadout == null) { Log("No loadout selected."); return; }
            var name = CurrentLoadout.Name;
            if (!Confirm("Delete loadout '" + CurrentLoadout.Display + "'?")) return;
            _store.Loadouts.Remove(CurrentLoadout);
            SaveStore();
            CurrentLoadout = null;
            RefreshAllLoadouts();
            RefreshFavorites();
            Log("Deleted loadout '" + name + "'.");
        }

        // ---------- favorites (pinned loadouts) ----------
        private void RefreshFavorites()
        {
            Favorites.Clear();
            foreach (var lo in _store.Loadouts.Where(l => l.Pinned)) Favorites.Add(lo);
            if (FavoritesPanel != null)
                FavoritesPanel.Visibility = Favorites.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Star toggle on the bar: pin/unpin the currently selected loadout.
        private void TogglePin_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentLoadout == null) { Log("Select a loadout to pin it."); return; }
            CurrentLoadout.Pinned = !CurrentLoadout.Pinned;
            SaveStore();
            RefreshFavorites();
            UpdateStar();
            Log((CurrentLoadout.Pinned ? "Pinned '" : "Unpinned '") + CurrentLoadout.Name + "'.");
        }

        // The "x" on a card: unpin that loadout directly.
        private void UnpinFavorite_Click(object sender, RoutedEventArgs e)
        {
            var lo = (sender as FrameworkElement)?.DataContext as Loadout;
            if (lo == null) return;
            lo.Pinned = false;
            SaveStore();
            RefreshFavorites();
            if (ReferenceEquals(lo, CurrentLoadout)) UpdateStar();
            Log("Unpinned '" + lo.Name + "'.");
        }

        // Clicking a card body loads that loadout into the builder (never launches).
        private void Favorite_Click(object sender, MouseButtonEventArgs e)
        {
            var lo = (sender as FrameworkElement)?.DataContext as Loadout;
            if (lo == null) return;
            CurrentLoadout = lo;   // selects the layout, fills the rows, sets the name
            Log("Loaded favorite '" + lo.Name + "'.");
        }

        // Reflect the selected loadout's pin state in the star button (filled = pinned).
        private void UpdateStar()
        {
            if (StarButton == null) return;
            bool pinned = CurrentLoadout != null && CurrentLoadout.Pinned;
            StarButton.Content = pinned ? "★" : "☆";   // filled / hollow star
            StarButton.IsEnabled = CurrentLoadout != null;
            StarButton.ToolTip = CurrentLoadout == null ? "Select a loadout to pin it"
                                 : (pinned ? "Unpin from favorites" : "Pin as favorite");
        }

        // ---------- layout editor ----------
        private async void CapturePos_Click(object sender, RoutedEventArgs e)
        {
            var pos = (sender as FrameworkElement)?.DataContext as Position;
            if (pos == null) return;
            Log("Capturing " + pos.Label + " in 3s - click the window to use...");
            await Task.Delay(3000);
            var fg = Native.GetForeground();
            var r = Native.GetRect(fg);                 // outer top-left for X/Y
            int cw, ch; Native.GetClientSize(fg, out cw, out ch); // client size for W/H
            pos.X = r.Left; pos.Y = r.Top; pos.W = cw; pos.H = ch;
            Log(pos.Label + " set to client " + pos.W + "x" + pos.H + " @ " + pos.X + "," + pos.Y +
                " (click Save layouts to keep it)");
        }

        private void SaveLayouts_Click(object sender, RoutedEventArgs e)
        {
            if (SaveStore()) Log("Layouts saved.");
        }

        private void AddLayout_Click(object sender, RoutedEventArgs e)
        {
            int count;
            if (!int.TryParse(NewLayoutCount.Text.Trim(), out count)) count = 0;
            string error;
            var l = _store.AddLayout(NewLayoutName.Text, count, Native.PrimaryScreenWidth(), out error);
            if (l == null) { Log(error); MessageBox.Show(this, error, "AO Launcher"); return; }
            if (!SaveStore()) return;
            Layouts.Add(l);
            CurrentLayout = l;
            NewLayoutName.Clear();
            Log("Added layout '" + l.Name + "' with " + count + " client(s). Set each position, then Save layouts.");
        }

        private void DeleteLayout_Click(object sender, RoutedEventArgs e)
        {
            var l = CurrentLayout;
            if (l == null) { Log("Pick the layout to delete in the Layout box first."); return; }
            int used = _store.LoadoutsUsing(l).Count;
            string msg = "Delete layout '" + l.Name + "'?" +
                         (used > 0 ? "\n\nThis also deletes the " + used + " loadout(s) that use it." : "");
            if (!Confirm(msg)) return;
            _store.RemoveLayout(l);
            if (!SaveStore()) return;
            Layouts.Remove(l);
            CurrentLayout = null;
            RefreshAllLoadouts();
            RefreshFavorites();
            Log("Deleted layout '" + l.Name + "'" + (used > 0 ? " and " + used + " loadout(s)." : "."));
        }

        // ---------- accounts ----------
        private void RefreshAccounts()
        {
            AccountLabels.Clear();
            var labels = App.DemoAccounts ?? Credentials.ListLabels();
            foreach (var l in labels.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AccountLabels.Add(l);
            MarkMissingAccounts();
        }

        // Clicking an account chip puts it in the edit fields (to change its username/password).
        private void AccountChip_Click(object sender, MouseButtonEventArgs e)
        {
            var label = (sender as FrameworkElement)?.DataContext as string;
            if (label == null) return;
            AcctLabel.Text = label;
            var acct = App.DemoAccounts == null ? Credentials.Read(Credentials.Prefix + label) : null;
            AcctUser.Text = acct != null ? acct.Username : "";
            AcctPass.Clear();
            Log("Editing account '" + label + "': enter the password and Save account to change it.");
        }

        private void SaveAccount_Click(object sender, RoutedEventArgs e)
        {
            var label = AcctLabel.Text.Trim();
            if (string.IsNullOrEmpty(label)) { Log("Account label is required."); return; }
            if (string.IsNullOrEmpty(AcctUser.Text.Trim())) { Log("Username is required."); return; }
            try
            {
                Credentials.Save(label, AcctUser.Text.Trim(), AcctPass.Password);
                AcctPass.Clear();
                RefreshAccounts();
                Log("Saved account '" + label + "'.");
            }
            catch (Exception ex) { Warn("Save account failed: " + ex.Message); }
        }

        private void DeleteAccount_Click(object sender, RoutedEventArgs e)
        {
            var label = (sender as FrameworkElement)?.DataContext as string;
            if (label == null) return;
            var users = _store.Loadouts.Where(lo => lo.Assignments.Any(a => a.CredentialTarget == label)).ToList();
            string msg = "Delete account '" + label + "' from Windows Credential Manager?" +
                         (users.Count > 0 ? "\n\nIt is used by " + users.Count + " loadout(s); they will show it as not saved." : "");
            if (!Confirm(msg)) return;
            if (Credentials.Delete(label)) Log("Deleted account '" + label + "'.");
            else Log("Account '" + label + "' was not found in Credential Manager.");
            RefreshAccounts();
        }

        // ---------- launch ----------
        private async void Launch_Click(object sender, RoutedEventArgs e)
        {
            if (_launchCts != null)   // running: this click means Stop
            {
                _launchCts.Cancel();
                LaunchButton.IsEnabled = false;
                LaunchButton.Content = "STOPPING...";
                Log("Stop requested: no new keys will be sent. Clients already started stay open.");
                return;
            }

            if (CurrentLayout == null || Rows.Count == 0) { Log("Nothing to launch."); return; }
            RefreshAccounts();
            var problems = LaunchCheck.Problems(_settings.ExePath, Rows, AccountLabels);
            if (problems.Count > 0)
            {
                Warn("Not launched:\n\n" + string.Join("\n", problems));
                return;
            }

            SaveStore();   // keeps any unsaved layout edits, as before
            foreach (var r in Rows) r.Status = "";
            _launchCts = new CancellationTokenSource();
            LaunchButton.Content = "STOP";
            try
            {
                var settings = new LaunchSettings
                {
                    ExePath = _settings.ExePath,
                    AhkScriptPath = _settings.AhkScriptPath,
                    LaunchAhk = LaunchAhk,
                    AoSharpPath = _settings.AoSharpPath,
                    LaunchAoSharp = LaunchAoSharp
                };
                var engine = new BootEngine(settings);
                Log("=== Launching " + CurrentLayout.Name + " (" + Rows.Count + " client/s) ===");
                await engine.LaunchTeam(CurrentLayout, Rows.ToList(), Log, SetStatus, _launchCts.Token);
            }
            catch (Exception ex) { Log("Launch error: " + ex.Message); AppPaths.LogError("Launch", ex); }
            finally
            {
                _launchCts.Dispose();
                _launchCts = null;
                LaunchButton.Content = "LAUNCH";
                LaunchButton.IsEnabled = true;
            }
        }

        // Marshalled status from worker threads -> UI thread.
        private void SetStatus(PositionRow row, string s)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => SetStatus(row, s)); return; }
            row.Status = s;
            Log(row.Label + ": " + s);
        }

        private void Log(string line)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => Log(line)); return; }
            LogBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
            LogBox.ScrollToEnd();
        }

        // ---------- settings ----------
        private void OpenSettings_Click(object sender, RoutedEventArgs e)
        {
            var win = new SettingsWindow(_settings) { Owner = this };
            if (win.ShowDialog() == true) Log("Settings saved. Client: " + _settings.ExePath);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_launchCts != null &&
                !Confirm("A launch is still running. Stop it and close the launcher?\n(Game clients stay open.)"))
            {
                e.Cancel = true;
                return;
            }
            if (_launchCts != null) _launchCts.Cancel();
            base.OnClosing(e);
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnChanged(string name)
        {
            var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }
}
