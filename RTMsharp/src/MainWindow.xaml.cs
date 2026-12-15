using System;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using RTMsharp.Services;
using RTMsharp.ViewModels;

namespace RTMsharp;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _loginTimer;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;

        // Headless modes (screenshot) keep the default size and never write the config.
        if (!InjectionService.Offline)
        {
            RestorePlacement();
            Closing += (_, _) => SavePlacement();
        }

        _vm.TweaksRequested += OpenTweaks;
        _vm.AddPluginRequested += BrowseForPlugin;
        _vm.RenameRequested += RenameProfile;
        _vm.DeleteRequested += DeleteProfile;
        _vm.AutoInject.Injected += OnAutoInjected;
        _vm.AutoReloaded += OnAutoInjected; // same: background message -> status line
        _vm.UserMessage += OnUserMessage;

        // Poll for logged-in characters every second (like AOSharp's ProfilesModel timer).
        _loginTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _loginTimer.Tick += (_, _) => _vm.RefreshLogins();

        Loaded += (_, _) =>
        {
            if (ConfigService.LoadWarning is { } warn)
                MessageBox.Show(this, warn, "RTMsharp", MessageBoxButton.OK, MessageBoxImage.Warning);
            _vm.RefreshLogins();
            _loginTimer.Start();
            _vm.SyncWatcher();
            _vm.SyncPluginWatcher();
        };
        Closed += (_, _) =>
        {
            _loginTimer.Stop();
            _vm.AutoInject.Stop();
            _vm.PluginWatcher.Dispose();
        };
    }

    /// <summary>
    /// Put the window back where it was last time, if that spot is still on a screen (a monitor may
    /// have been unplugged since); otherwise keep the default size, centred.
    /// </summary>
    private void RestorePlacement()
    {
        if (_vm.Config.Window is not { } w || w.Width < MinWidth || w.Height < MinHeight) return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                              SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // The title bar (top 30 px, at least 100 px of it) must be visible so the window can be moved.
        var titleBar = new Rect(w.Left, w.Top, w.Width, 30);
        titleBar.Intersect(screen);
        if (titleBar.IsEmpty || titleBar.Width < 100 || titleBar.Height < 10) return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = w.Left;
        Top = w.Top;
        Width = w.Width;
        Height = w.Height;
        if (w.Maximized) WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        try
        {
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (b.IsEmpty || b.Width <= 0 || b.Height <= 0) return;
            _vm.Config.Window = new Models.WindowPlacement
            {
                Left = Math.Round(b.Left), Top = Math.Round(b.Top),
                Width = Math.Round(b.Width), Height = Math.Round(b.Height),
                Maximized = WindowState == WindowState.Maximized
            };
            _vm.Save();
        }
        catch (Exception ex) { AppLog.Write($"Could not save the window position: {ex.Message}"); }
    }

    // The watcher runs on a background thread; marshal its message to the UI.
    private void OnAutoInjected(string message) => Dispatcher.BeginInvoke(new Action(() => _vm.ShowStatus(message)));

    // Pop up results that need attention (a failed inject, or the bootstrap reporting a problem).
    // A clean inject only updates the status line, the profile's "injected" badge and the header.
    private void OnUserMessage(string message) =>
        Dispatcher.Invoke(() => MessageBox.Show(this, message, "RTMsharp", MessageBoxButton.OK, MessageBoxImage.Information));

    private void RenameProfile()
    {
        var current = _vm.ActiveProfile?.Name.Trim() ?? "";
        var dlg = new PromptWindow("Rename profile", "New profile name:", current) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.Value))
            _vm.RenameActiveProfile(dlg.Value);
    }

    private void DeleteProfile()
    {
        var name = _vm.ActiveProfile?.Name.Trim() ?? "";
        var result = MessageBox.Show(this,
            $"Delete profile '{name}'? This cannot be undone.",
            "Delete profile", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result == MessageBoxResult.OK)
            _vm.DeleteActiveProfile();
    }

    private void OpenTweaks()
    {
        var win = new TweaksWindow(_vm) { Owner = this };
        win.ShowDialog();
        _vm.RefreshLaunchInfo();
    }

    private void BrowseForPlugin()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Add a plugin assembly",
            Filter = "Plugin assemblies (*.dll)|*.dll|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            // Same checks as the original: reject \obj\ paths, read Name/Version from the DLL.
            var error = PluginImport.ValidatePluginPath(dlg.FileName);
            if (error is not null)
            {
                MessageBox.Show(this, error, "Add plugin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _vm.AddPlugin(PluginImport.BuildPluginEntry(dlg.FileName));
        }
    }
}
