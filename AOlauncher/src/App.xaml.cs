using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AoLauncher
{
    // Command line:
    //   (none)                         normal start
    //   --self-test [--out <file>]     run the logic checks, exit 0 (pass) or 1 (fail)
    //   --screenshot <file.png> [--window main|settings] [--expand]
    //                                  render a window to PNG with demo data, then exit.
    //                                  Uses a throwaway data folder and made-up accounts:
    //                                  never reads Credential Manager or your real data.
    //   --data-dir <folder>            use this folder instead of %AppData%\AoLauncher
    public partial class App : Application
    {
        // When set, MainWindow shows these account labels instead of reading Credential Manager.
        public static List<string> DemoAccounts;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int pid);

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var args = e.Args.ToList();

            string dataDir = Arg(args, "--data-dir");
            if (dataDir != null) AppPaths.DataDir = Path.GetFullPath(dataDir);

            if (args.Contains("--self-test"))
            {
                string report;
                int code = SelfTest.Run(out report);
                string outFile = Arg(args, "--out");
                if (outFile != null) File.WriteAllText(outFile, report + Environment.NewLine);
                if (AttachConsole(-1)) { Console.WriteLine(); Console.WriteLine(report); }
                Shutdown(code);
                return;
            }

            string shot = Arg(args, "--screenshot");
            if (shot != null)
            {
                RunScreenshot(Path.GetFullPath(shot), Arg(args, "--window") ?? "main",
                              args.Contains("--expand"), dataDir != null);
                return;
            }

            // Normal start.
            DispatcherUnhandledException += OnUiException;
            AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
                AppPaths.LogError("Unhandled (background)", ev.ExceptionObject as Exception);
            new SplashScreen("ao_cover.png").Show(true);
            new MainWindow().Show();
        }

        private static string Arg(List<string> args, string name)
        {
            int i = args.IndexOf(name);
            return i >= 0 && i + 1 < args.Count ? args[i + 1] : null;
        }

        // Last-resort handler: log it, tell the user, keep running.
        private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppPaths.LogError("Unhandled (UI)", e.Exception);
            MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message +
                            "\n\nDetails were written to:\n" + AppPaths.ErrorLog,
                            "AO Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }

        // ---------------- --screenshot ----------------
        private void RunScreenshot(string file, string which, bool expand, bool ownDataDir)
        {
            string tmp = null;
            try
            {
                if (!ownDataDir)
                {
                    tmp = Path.Combine(Path.GetTempPath(), "AoLauncher-shot-" + Guid.NewGuid().ToString("N"));
                    AppPaths.DataDir = tmp;
                    WriteDemoData();
                }
                DemoAccounts = new List<string> { "main", "alt", "bank" };

                Window w;
                if (which == "settings") w = new SettingsWindow(AppSettings.Load());
                else
                {
                    var mw = new MainWindow();
                    var demo = mw.AllLoadouts.FirstOrDefault();
                    if (demo != null) mw.CurrentLoadout = demo;
                    w = mw;
                }
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -32000; w.Top = 0;
                w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show();
                if (expand)
                    foreach (var x in FindAll<Expander>(w)) x.IsExpanded = true;

                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
                {
                    int code = 0;
                    try { Render(w, file); }
                    catch (Exception ex) { AppPaths.LogError("Screenshot", ex); code = 1; }
                    TryDelete(tmp);
                    Shutdown(code);   // closes the window; setting the code first keeps it
                }));
            }
            catch (Exception ex)
            {
                AppPaths.LogError("Screenshot", ex);
                TryDelete(tmp);
                Shutdown(1);
            }
        }

        private static void WriteDemoData()
        {
            var s = Store.Load();
            s.Loadouts.Add(new Loadout
            {
                Name = "Raid team", LayoutName = "Clientx3", Pinned = true,
                Assignments = new List<Assignment>
                {
                    new Assignment { CredentialTarget = "main", CharacterSlot = 1 },
                    new Assignment { CredentialTarget = "alt", CharacterSlot = 3 },
                    new Assignment { CredentialTarget = "deleted-acct", CharacterSlot = 2 }
                }
            });
            s.Loadouts.Add(new Loadout { Name = "Duo", LayoutName = "Clientx2", Pinned = true });
            s.Save();
        }

        private static void Render(Window w, string file)
        {
            w.UpdateLayout();
            // The window template's root border covers the client area and paints the background.
            var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight),
                                             96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var f = File.Create(file)) enc.Save(f);
        }

        private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T t) yield return t;
                foreach (var d in FindAll<T>(c)) yield return d;
            }
        }

        private static void TryDelete(string dir)
        {
            try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
