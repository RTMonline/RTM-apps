using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RTMsharp.Infra;

/// <summary>
/// --screenshot mode: open the launcher window WITHOUT stealing focus, let it draw ~120 frames,
/// render the client area to a PNG, then exit. ShowActivated=false keeps it from grabbing focus,
/// so running a check never interrupts what the person is doing.
/// </summary>
public static class Screenshotter
{
    /// <param name="which">"tweaks" renders the Tweaks window; anything else the main window.</param>
    public static void Capture(Application app, string outputPath, string? which = null)
    {
        Window window = string.Equals(which, "tweaks", StringComparison.OrdinalIgnoreCase)
            ? new TweaksWindow(new ViewModels.MainViewModel())
            : new MainWindow();
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Topmost = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 0;
        window.Top = 0;
        window.Show();

        int frames = 0;
        EventHandler? onRender = null;
        onRender = (_, _) =>
        {
            frames++;
            if (frames < 120) return;
            CompositionTarget.Rendering -= onRender;
            try { Save(window, outputPath); }
            catch { /* never let a screenshot failure hang the process */ }
            finally { app.Shutdown(0); }
        };
        CompositionTarget.Rendering += onRender;
    }

    private static void Save(Window window, string outputPath)
    {
        window.UpdateLayout();

        // The window template's root (client area with the window background, no content margin),
        // so windows whose content has a margin or no background of its own render correctly too.
        var root = (VisualTreeHelper.GetChildrenCount(window) > 0 ? VisualTreeHelper.GetChild(window, 0) as FrameworkElement : null)
                   ?? (window.Content as FrameworkElement) ?? window;
        int w = (int)Math.Ceiling(root.ActualWidth > 0 ? root.ActualWidth : window.Width);
        int h = (int)Math.Ceiling(root.ActualHeight > 0 ? root.ActualHeight : window.Height);
        if (w <= 0) w = 1100;
        if (h <= 0) h = 700;

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));

        var full = Path.GetFullPath(outputPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = File.Create(full);
        encoder.Save(fs);
    }
}
