using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using RTMsharp.Infra;

namespace RTMsharp;

/// <summary>
/// Entry point. Supports three modes, like the task requires:
///   (normal)                 -> open the launcher window
///   --screenshot &lt;file&gt; -> render ~120 frames offscreen, save a PNG, exit
///                             (add --window tweaks to render the Tweaks window instead;
///                              add --fresh to show a first run's empty config instead of the sample)
///   --self-test   &lt;file&gt; -> drive the core loop with scripted input, write JSON, exit
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? selfTest = GetOption(e.Args, "--self-test");
        string? screenshot = GetOption(e.Args, "--screenshot");

        // Headless modes must never touch a real game client, even if one is running.
        if (selfTest is not null || screenshot is not null)
        {
            RTMsharp.Services.InjectionService.Offline = true;
            // Headless checks need something to show and switch between; a real first run starts empty.
            // --fresh renders the screenshot the way a real first run looks (no config.json -> empty).
            RTMsharp.Services.ConfigService.SampleWhenMissing = Array.IndexOf(e.Args, "--fresh") < 0;
        }

        if (selfTest is not null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            SelfTestRunner.Run(selfTest);
            Shutdown(0);
            return;
        }

        if (screenshot is not null)
        {
            // Screenshotter opens the window without stealing focus, draws, saves, then shuts down.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Screenshotter.Capture(this, screenshot, GetOption(e.Args, "--window"));
            return;
        }

        // One launcher at a time (any build): two would each inject and auto-inject the same clients.
        _singleInstance = new Mutex(true, @"Local\RTMsharp.Launcher.SingleInstance", out bool first);
        if (!first)
        {
            ActivateOtherInstance();
            MessageBox.Show("RTMsharp is already running (possibly another build of it). Use that window.\n\n"
                            + "Two launchers would fight over the same game clients.",
                            "RTMsharp", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        var window = new MainWindow();
        window.Show();
    }

    private static Mutex? _singleInstance;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private static void ActivateOtherInstance()
    {
        try
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("RTMsharp"))
            {
                if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                ShowWindow(p.MainWindowHandle, 9 /* SW_RESTORE */);
                SetForegroundWindow(p.MainWindowHandle);
                return;
            }
        }
        catch { /* best effort */ }
    }

    /// <summary>Returns the value after a flag, or null if the flag is absent.</summary>
    private static string? GetOption(string[] args, string flag)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], flag, System.StringComparison.OrdinalIgnoreCase))
                return i + 1 < args.Length ? args[i + 1] : string.Empty;

            if (args[i].StartsWith(flag + "=", System.StringComparison.OrdinalIgnoreCase))
                return args[i].Substring(flag.Length + 1);
        }
        return null;
    }
}
