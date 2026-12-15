using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using RTMsharp.Models;
using RTMsharp.Services;
using RTMsharp.ViewModels;

namespace RTMsharp;

public partial class TweaksWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppConfig _config;
    private readonly bool _detected; // the path shown was found automatically, not saved yet

    /// <param name="vm">The launcher's view model: settings are saved through it, and the plugin-development checkboxes bind to it.</param>
    public TweaksWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        _vm = vm;
        _config = vm.Config;

        var saved = _config.ClientPath;
        _detected = string.IsNullOrWhiteSpace(saved);
        ClientPathBox.Text = saved ?? GameLocator.FindClientExe() ?? "";
        ArgsBox.Text = _config.LaunchArguments ?? "";
        UpdatePathNote();

        // Headless screenshots never write the config.
        if (!InjectionService.Offline) Closing += (_, _) => Commit();
    }

    /// <summary>The client exe from the path box (a folder becomes &lt;folder&gt;\AnarchyOnline.exe).</summary>
    private string ClientExe => GameLauncher.NormalizeClientPath(ClientPathBox.Text);

    /// <summary>Save the game path (if it points at an existing file) and the start parameters.</summary>
    private void Commit()
    {
        var exe = ClientExe;
        if (File.Exists(exe)) _config.ClientPath = exe;
        var args = ArgsBox.Text.Trim();
        _config.LaunchArguments = args.Length == 0 ? null : args;
        _vm.Save();
        _vm.RefreshLaunchInfo();
    }

    private void ClientPathBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdatePathNote();

    private void UpdatePathNote()
    {
        if (PathNote is null) return;
        var exe = ClientExe;
        if (exe.Length == 0)
        {
            PathNote.Text = "Not set. Pick AnarchyOnline.exe with Browse, or start the game once and open Tweaks again.";
            PathNote.Foreground = (System.Windows.Media.Brush)FindResource("Danger");
        }
        else if (!File.Exists(exe))
        {
            PathNote.Text = "File not found: " + exe;
            PathNote.Foreground = (System.Windows.Media.Brush)FindResource("Danger");
        }
        else
        {
            bool unchanged = string.Equals(exe, _config.ClientPath, StringComparison.OrdinalIgnoreCase);
            PathNote.Text = "Game folder: " + Path.GetDirectoryName(exe)
                            + (unchanged ? "  (saved)" : _detected ? "  (found automatically; saved when you close this window)"
                                                                   : "  (saved when you close this window)");
            PathNote.Foreground = (System.Windows.Media.Brush)FindResource("SubtleFg");
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Locate AnarchyOnline.exe",
            Filter = "Anarchy Online client (*.exe)|*.exe|All files (*.*)|*.*"
        };
        var current = ClientExe;
        if (File.Exists(current)) { dlg.InitialDirectory = Path.GetDirectoryName(current); dlg.FileName = Path.GetFileName(current); }
        if (dlg.ShowDialog(this) == true)
        {
            ClientPathBox.Text = dlg.FileName;
            if (!InjectionService.Offline) Commit(); // picked: save right away
            UpdatePathNote();
        }
    }

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        var path = ClientExe;
        if (!File.Exists(path)) { StatusText.Text = "That file does not exist."; return; }
        try
        {
            var state = LargeAddressAwareService.Inspect(File.ReadAllBytes(path));
            StatusText.Text = state switch
            {
                LargeAddressAwareService.State.Applied => "Large Address Aware is already enabled.",
                LargeAddressAwareService.State.NotApplied => "Large Address Aware is NOT enabled yet.",
                _ => "That file is not a valid Windows program (PE)."
            };
        }
        catch (Exception ex) { StatusText.Text = "Could not read the file: " + ex.Message; }
    }

    private void FullTweak_Click(object sender, RoutedEventArgs e)
    {
        var path = ClientPathBox.Text.Trim().Trim('"');
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            StatusText.Text = "Point at AnarchyOnline.exe (or the install folder) first.";
            return;
        }
        try
        {
            new GameTweakService(folder).Run();
            ClientPathBox.Text = Path.Combine(folder, "AnarchyOnline.exe");
            Commit();
            StatusText.Text = "Full tweak applied: integrity check patched in Anarchy.exe and Large Address Aware set in AnarchyOnline.exe (backups kept).";
        }
        catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var path = ClientExe;
        if (!File.Exists(path)) { StatusText.Text = "That file does not exist."; return; }
        try
        {
            var state = LargeAddressAwareService.ApplyToFile(path);
            Commit();
            StatusText.Text = state switch
            {
                LargeAddressAwareService.State.Applied => "Done — Large Address Aware is enabled (a .bak copy was kept).",
                _ => "That file is not a valid Windows program (PE)."
            };
        }
        catch (Exception ex) { StatusText.Text = "Could not write the file: " + ex.Message; }
    }
}
