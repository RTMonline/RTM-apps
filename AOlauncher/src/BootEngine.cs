using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AoLauncher
{
    public class LaunchSettings
    {
        public string ExePath = AppPaths.DefaultExePath; // overwritten from Settings at launch

        // Parameters that point the client straight at the login server, skipping the
        // EULA + settings screens (what the launcher's Play button passes).
        // IA = server address, IP = port (7505 = live Rubi-Ka), DU = direct-launch flag.
        public string LaunchArgs = "IA700453413 IP7505 DU";

        // Timer-light readiness knobs. The network transitions have no perfect external
        // signal, so these settle/timeout values are where stability is dialled in.
        public int LoginSettleMs = 600;
        public int LoginTimeoutMs = 60000;
        public int CharSelectSettleMs = 800;
        public int CharSelectTimeoutMs = 60000;
        public int InGameSettleMs = 1500;
        public int InGameTimeoutMs = 120000;

        public int CharClampPresses = 12;     // Up x this to clamp to top of the list (no wrap, confirmed)
        public int UsernameClearPresses = 17; // DEL x this to clear the prefilled name (16 max + 1)

        // Gap between client starts. AO briefly locks files in its folder at startup, so
        // launching clients simultaneously makes them collide ("No write access to the main
        // AO folder"). Spacing the starts recreates the natural delay a manual launch has.
        // Increase if a 3-up launch still collides; decrease if you want a faster boot.
        public int LaunchStaggerMs = 3000;

        // Optional helper programs launched ONCE per session, independent of client count.
        // Paths come from the Settings store; the on/off flags come from the main-window
        // checkboxes (a deliberate per-session choice).
        public string AhkScriptPath = "";
        public bool LaunchAhk = false;
        public string AoSharpPath = "";
        public bool LaunchAoSharp = false;
    }

    // Checks done before anything is started, so a bad team never half-launches.
    public static class LaunchCheck
    {
        // Highest character row the Up-clamp can reach (see LaunchSettings.CharClampPresses).
        public static readonly int MaxSlot = new LaunchSettings().CharClampPresses;

        public static List<string> Problems(string exePath, IList<PositionRow> rows, ICollection<string> accounts)
        {
            var p = new List<string>();
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                p.Add("Game client not found: '" + exePath + "'. Set it in Settings.");
            foreach (var r in rows)
            {
                if (string.IsNullOrEmpty(r.CredentialTarget))
                    p.Add(r.Label + ": no account selected.");
                else if (!accounts.Contains(r.CredentialTarget))
                    p.Add(r.Label + ": account '" + r.CredentialTarget + "' is not saved.");
                if (r.CharacterSlot < 1 || r.CharacterSlot > MaxSlot)
                    p.Add(r.Label + ": character number must be 1 to " + MaxSlot + ".");
            }
            return p;
        }
    }

    public class BootEngine
    {
        private readonly LaunchSettings _s;
        // Only ONE client may hold the foreground for its char-select burst at a time.
        private readonly SemaphoreSlim _charSelectGate = new SemaphoreSlim(1, 1);

        public BootEngine(LaunchSettings settings) { _s = settings; }

        // Launch a team: each position+row becomes an independent client task. Login runs in
        // parallel (background PostMessage); the foreground char-select burst is serialized.
        // Cancelling `ct` stops every client at its next step. A key burst that has started is
        // always finished (so no key is left half-sent), and game clients already started are
        // left running: the launcher never closes a game window.
        public async Task LaunchTeam(Layout layout, IList<PositionRow> rows,
                                     Action<string> log, Action<PositionRow, string> status,
                                     CancellationToken ct)
        {
            int n = Math.Min(layout.Positions.Count, rows.Count);

            // Optional helpers fire once, up front, so they're already running by the time the
            // characters are in (AOSharp plugins are loaded by hand afterward).
            StartHelpers(log);

            var tasks = new Task[n];
            for (int i = 0; i < n; i++)
            {
                var pos = layout.Positions[i];
                var row = rows[i];
                int startDelayMs = i * _s.LaunchStaggerMs;
                tasks[i] = Task.Run(() => LaunchOne(pos, row, startDelayMs, log, status, ct));
            }
            await Task.WhenAll(tasks);
            log(ct.IsCancellationRequested ? "Launch stopped." : "All clients finished.");
        }

        private void LaunchOne(Position pos, PositionRow row, int startDelayMs, Action<string> log,
                               Action<PositionRow, string> status, CancellationToken ct)
        {
            void Status(string s) { status(row, s); }

            try
            {
                // 0) Stagger the start so simultaneous launches don't collide on AO's startup
                //    file locks (the "No write access to the main AO folder" error on 3-up).
                if (startDelayMs > 0)
                {
                    Status("Waiting to stagger launch...");
                    if (ct.WaitHandle.WaitOne(startDelayMs)) ct.ThrowIfCancellationRequested();
                }
                ct.ThrowIfCancellationRequested();

                // 1) Resolve credentials at launch time (never stored in the loadout).
                var acct = Credentials.Read(Credentials.Prefix + row.CredentialTarget);
                if (acct == null) { Status("No saved credential for '" + row.CredentialTarget + "'"); return; }

                // 2) Launch the client straight to login (AO is multi-launch friendly).
                Status("Launching...");
                var psi = new ProcessStartInfo(_s.ExePath)
                {
                    Arguments = _s.LaunchArgs,
                    WorkingDirectory = Path.GetDirectoryName(_s.ExePath),
                    UseShellExecute = true
                };
                var proc = Process.Start(psi);
                if (proc == null) { Status("Process.Start returned null"); return; }

                // 3) Wait for the login window to exist and be responsive (bounded waits only:
                //    an unbounded WaitForInputIdle could hang this slot forever).
                try { proc.WaitForInputIdle(_s.LoginTimeoutMs); } catch (InvalidOperationException) { }
                IntPtr hWnd = WaitForWindow(proc, _s.LoginTimeoutMs, ct);
                if (hWnd == IntPtr.Zero) { Status("No window appeared"); return; }
                if (!Native.WaitResponsive(hWnd, _s.LoginSettleMs, _s.LoginTimeoutMs, ct))
                { Status("Login screen never settled"); return; }

                // 4) Login via background PostMessage. Tab lands at the START of the username
                //    field, so forward-delete (DEL) the prefilled name, then type.
                ct.ThrowIfCancellationRequested();
                Status("Logging in...");
                Native.PostVk(hWnd, Native.VK_TAB);
                for (int i = 0; i < _s.UsernameClearPresses; i++) Native.PostVk(hWnd, Native.VK_DELETE);
                Native.PostText(hWnd, acct.Username);
                Native.PostVk(hWnd, Native.VK_TAB);          // -> password (blank by default)
                Native.PostText(hWnd, acct.Password);
                Native.PostVk(hWnd, Native.VK_RETURN);       // submit

                // 5) Wait for character select (network round-trip; settle-based heuristic).
                Status("Waiting for character select...");
                if (!Native.WaitResponsive(hWnd, _s.CharSelectSettleMs, _s.CharSelectTimeoutMs, ct))
                { Status("Character select never settled"); return; }

                // 6) Char-select is engine input -> foreground SendInput, serialized.
                _charSelectGate.Wait(ct);
                try
                {
                    ct.ThrowIfCancellationRequested();   // last exit before any key is sent
                    Status("Selecting character...");
                    // Verify this client actually owns the foreground BEFORE sending anything.
                    // If focus never takes, abort this client's burst rather than risk firing
                    // arrows + Enter into whatever window happens to be focused.
                    if (!Native.EnsureForeground(hWnd))
                    {
                        Status("Could not focus client - skipped char-select (no keys sent).");
                        return;
                    }
                    Thread.Sleep(120);                                           // settle once focus is confirmed
                    Native.SendKeyRepeat(Native.VK_UP, _s.CharClampPresses);      // clamp to top (slot 1)
                    Native.SendKeyRepeat(Native.VK_DOWN, row.CharacterSlot - 1);  // down to slot N (1-based)
                    Native.SendKey(Native.VK_RETURN);                            // log in
                }
                finally { _charSelectGate.Release(); }

                // 7) Wait for in-game, then place the window at this position's rectangle.
                Status("Loading into game...");
                if (!Native.WaitResponsive(hWnd, _s.InGameSettleMs, _s.InGameTimeoutMs, ct))
                { Status("In-game never settled (placing anyway)"); }

                Native.PlaceWindow(hWnd, pos.X, pos.Y, pos.W, pos.H);
                Status("Ready.");
            }
            catch (OperationCanceledException)
            {
                status(row, "Stopped.");
            }
            catch (Exception ex)
            {
                status(row, "Error: " + ex.Message);
                log(pos.Label + ": ERROR " + ex);
            }
        }

        // Launch the enabled helper programs once. UseShellExecute lets a .ahk run via its
        // file association and an .exe start normally. Failures are logged, never fatal.
        private void StartHelpers(Action<string> log)
        {
            if (_s.LaunchAhk && !string.IsNullOrWhiteSpace(_s.AhkScriptPath))
                StartExternal(_s.AhkScriptPath, "AutoHotkey script", log);
            if (_s.LaunchAoSharp && !string.IsNullOrWhiteSpace(_s.AoSharpPath))
                StartExternal(_s.AoSharpPath, "AOSharp", log);
        }

        private static void StartExternal(string path, string label, Action<string> log)
        {
            try
            {
                if (!File.Exists(path)) { log(label + ": not found at " + path); return; }
                var psi = new ProcessStartInfo(path)
                {
                    WorkingDirectory = Path.GetDirectoryName(path),
                    UseShellExecute = true
                };
                Process.Start(psi);
                log(label + ": launched.");
            }
            catch (Exception ex)
            {
                log(label + ": failed to launch - " + ex.Message);
            }
        }

        private static IntPtr WaitForWindow(Process proc, int timeoutMs, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                ct.ThrowIfCancellationRequested();
                proc.Refresh();
                if (proc.HasExited) return IntPtr.Zero;
                if (proc.MainWindowHandle != IntPtr.Zero) return proc.MainWindowHandle;
                ct.WaitHandle.WaitOne(100);
            }
            return IntPtr.Zero;
        }
    }
}