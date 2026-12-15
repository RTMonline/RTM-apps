using System;
using System.IO;
using System.Windows;

namespace AoLauncher
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly AppSettings _original;   // restored unless the user saves
        private bool _saved;

        public SettingsWindow(AppSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            _original = settings.Copy();
            DataContext = _settings;   // two-way binding to the path properties
        }

        // Shared file picker. Returns the chosen path, or null if cancelled.
        private string PickFile(string title, string filter, string current)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = title,
                Filter = filter,
                CheckFileExists = true
            };
            try
            {
                if (!string.IsNullOrEmpty(current))
                    dlg.InitialDirectory = Path.GetDirectoryName(current);
            }
            catch { }

            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }

        private void BrowseExe_Click(object sender, RoutedEventArgs e)
        {
            var f = PickFile("Locate AnarchyOnline.exe",
                "Anarchy Online client (AnarchyOnline.exe)|AnarchyOnline.exe|" +
                "Executables (*.exe)|*.exe|All files (*.*)|*.*",
                _settings.ExePath);
            if (f != null) _settings.ExePath = f;   // INotifyPropertyChanged refreshes the textbox
        }

        private void BrowseAhk_Click(object sender, RoutedEventArgs e)
        {
            var f = PickFile("Locate AutoHotkey script",
                "AutoHotkey script (*.ahk)|*.ahk|All files (*.*)|*.*",
                _settings.AhkScriptPath);
            if (f != null) _settings.AhkScriptPath = f;
        }

        private void BrowseAoSharp_Click(object sender, RoutedEventArgs e)
        {
            var f = PickFile("Locate AOSharp client",
                "Executables (*.exe)|*.exe|All files (*.*)|*.*",
                _settings.AoSharpPath);
            if (f != null) _settings.AoSharpPath = f;
        }

        // Save & Close writes to disk. Cancel or the title-bar X puts the old values back, so
        // what you see after closing is always what is saved.
        private void SaveClose_Click(object sender, RoutedEventArgs e)
        {
            try { _settings.Save(); }
            catch (Exception ex)
            {
                AppPaths.LogError("Saving " + AppSettings.CurrentPath, ex);
                MessageBox.Show(this, "Could not save settings:\n" + ex.Message, "AO Launcher",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _saved = true;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_saved) _settings.CopyFrom(_original);
            base.OnClosing(e);
        }
    }
}
