using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AoLauncher
{
    // Everything OS-level lives here so the rest of the app never sees a P/Invoke.
    //
    // Two input paths, because the AO client uses two:
    //   * Login dialog  -> standard window messages -> PostMessage works on a BACKGROUND window.
    //   * Char-select   -> engine reads DirectInput/raw input -> needs FOREGROUND SendInput.
    public static class Native
    {
        // ---- Virtual-key codes we use ----
        public const int VK_BACK = 0x08;
        public const int VK_TAB = 0x09;
        public const int VK_RETURN = 0x0D;
        public const int VK_END = 0x23;
        public const int VK_HOME = 0x24;
        public const int VK_DELETE = 0x2E;
        public const int VK_UP = 0x26;
        public const int VK_DOWN = 0x28;

        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;
        private const uint WM_NULL = 0x0000;
        private const uint MAPVK_VK_TO_VSC = 0x00;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern short VkKeyScan(char ch);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint attach, uint attachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        // ===================== SendInput plumbing (foreground char-select) =====================
        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion U; }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL, wParamH; }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] inputs, int size);

        // ===================== Window helpers =====================
        public static string GetTitle(IntPtr hWnd)
        {
            var sb = new StringBuilder(256);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        // Place a window so its CLIENT area (what AO renders into) becomes clientW x clientH,
        // with the outer window's top-left at (x, y). We add the window's non-client size
        // (borders + title bar), measured live, so the client area is exact on any DPI/theme.
        public static void PlaceWindow(IntPtr hWnd, int x, int y, int clientW, int clientH)
        {
            RECT wr, cr;
            GetWindowRect(hWnd, out wr);
            GetClientRect(hWnd, out cr);
            int outerW, outerH;
            OuterSize(wr, cr, clientW, clientH, out outerW, out outerH);
            const uint SWP_NOZORDER = 0x0004;
            const uint SWP_NOACTIVATE = 0x0010;
            SetWindowPos(hWnd, IntPtr.Zero, x, y, outerW, outerH, SWP_NOZORDER | SWP_NOACTIVATE);
        }

        // Outer window size that gives a client area of clientW x clientH, given the window's
        // current outer rect (wr) and client rect (cr). Pure maths, covered by --self-test.
        public static void OuterSize(RECT wr, RECT cr, int clientW, int clientH, out int outerW, out int outerH)
        {
            int ncW = (wr.Right - wr.Left) - (cr.Right - cr.Left); // left+right borders
            int ncH = (wr.Bottom - wr.Top) - (cr.Bottom - cr.Top); // borders + title bar
            outerW = clientW + ncW;
            outerH = clientH + ncH;
        }

        public static RECT GetRect(IntPtr hWnd)
        {
            RECT r;
            GetWindowRect(hWnd, out r);
            return r;
        }

        // Client (drawable) size of a window, i.e. its AO resolution.
        public static void GetClientSize(IntPtr hWnd, out int w, out int h)
        {
            RECT cr;
            GetClientRect(hWnd, out cr);
            w = cr.Right - cr.Left;
            h = cr.Bottom - cr.Top;
        }

        public static IntPtr GetForeground() { return GetForegroundWindow(); }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        // Primary monitor width in physical pixels (the app is DPI aware, so this is not scaled).
        public static int PrimaryScreenWidth() { return GetSystemMetrics(0 /*SM_CXSCREEN*/); }

        // Robust foreground: attach to the current foreground thread so SetForegroundWindow
        // is allowed to succeed, restore if minimised, then detach.
        public static void ForceForeground(IntPtr hWnd)
        {
            const int SW_RESTORE = 9;
            uint dummy;
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out dummy);
            uint thisThread = GetCurrentThreadId();
            bool attached = false;
            if (fgThread != thisThread) attached = AttachThreadInput(fgThread, thisThread, true);
            ShowWindow(hWnd, SW_RESTORE);
            BringWindowToTop(hWnd);
            SetForegroundWindow(hWnd);
            if (attached) AttachThreadInput(fgThread, thisThread, false);
        }

        // Force hWnd to the foreground and VERIFY it actually landed before any keys are sent.
        // SetForegroundWindow can fail silently under Windows' foreground-lock rules even with
        // the AttachThreadInput trick, and the char-select burst (arrows + Enter) must never go
        // to the wrong window. Retries a few times; returns true only once GetForegroundWindow()
        // == hWnd, false if focus never took (the caller should then skip the burst entirely).
        public static bool EnsureForeground(IntPtr hWnd, int attempts = 10, int delayMs = 80)
        {
            for (int i = 0; i < attempts; i++)
            {
                ForceForeground(hWnd);
                Thread.Sleep(delayMs);
                if (GetForegroundWindow() == hWnd) return true;
            }
            return false;
        }

        // ===================== Readiness (timer-light) =====================
        // True once the window exists, the message loop is pumping, and it is responsive.
        public static bool IsResponsive(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            if (IsHungAppWindow(hWnd)) return false;
            IntPtr res;
            IntPtr ok = SendMessageTimeout(hWnd, WM_NULL, IntPtr.Zero, IntPtr.Zero, 0 /*SMTO_NORMAL*/, 200, out res);
            return ok != IntPtr.Zero;
        }

        // Wait until the window is responsive and STAYS responsive for settleMs, or give up.
        // This replaces fixed sleeps. The network transitions (login->charselect->ingame) are
        // the soft spot: there is no perfect external signal, so settleMs is your tuning knob.
        // Throws OperationCanceledException if `ct` is cancelled while waiting.
        public static bool WaitResponsive(IntPtr hWnd, int settleMs, int timeoutMs, CancellationToken ct, int pollMs = 100)
        {
            var sw = Stopwatch.StartNew();
            int stable = 0;
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                ct.ThrowIfCancellationRequested();
                if (IsResponsive(hWnd))
                {
                    stable += pollMs;
                    if (stable >= settleMs) return true;
                }
                else
                {
                    stable = 0;
                }
                ct.WaitHandle.WaitOne(pollMs);
            }
            return false;
        }

        // ===================== Login input: PostMessage (background) =====================
        private static IntPtr KeyLParam(int vk, bool keyUp, bool extended)
        {
            uint scan = MapVirtualKey((uint)vk, MAPVK_VK_TO_VSC);
            uint lp = 1u;
            lp |= (scan & 0xFFu) << 16;
            if (extended) lp |= 1u << 24;
            if (keyUp) lp |= (1u << 30) | (1u << 31);
            return new IntPtr(unchecked((int)lp));
        }

        // Printable text: WM_CHAR only. We must NOT also send WM_KEYDOWN here, because the
        // field runs its own key->char translation on WM_KEYDOWN and (with no Shift state)
        // produces a second, lowercase copy of each letter. WM_CHAR carries the exact char.
        public static void PostChar(IntPtr hWnd, char c)
        {
            PostMessage(hWnd, WM_CHAR, (IntPtr)c, IntPtr.Zero);
            Thread.Sleep(12);
        }

        public static void PostText(IntPtr hWnd, string text)
        {
            foreach (char c in text) PostChar(hWnd, c);
        }

        // Navigation/control keys (Tab/Del/Home/End/Enter): key down/up only. The field acts
        // on WM_KEYDOWN directly (and generates any control WM_CHAR itself via translation),
        // so adding our own WM_CHAR here would double the action (e.g. submit twice on Enter).
        public static void PostVk(IntPtr hWnd, int vk)
        {
            PostMessage(hWnd, WM_KEYDOWN, (IntPtr)vk, KeyLParam(vk, false, false));
            PostMessage(hWnd, WM_KEYUP, (IntPtr)vk, KeyLParam(vk, true, false));
            Thread.Sleep(12);
        }

        // ===================== Char-select input: SendInput scancode (foreground) =====================
        private static bool IsExtended(int vk)
        {
            return vk == VK_UP || vk == VK_DOWN; // arrow keys are extended
        }

        public static void SendKey(int vk)
        {
            ushort scan = (ushort)MapVirtualKey((uint)vk, MAPVK_VK_TO_VSC);
            uint extFlag = IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0;

            var down = new INPUT { type = INPUT_KEYBOARD };
            down.U.ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = KEYEVENTF_SCANCODE | extFlag };

            var up = new INPUT { type = INPUT_KEYBOARD };
            up.U.ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = KEYEVENTF_SCANCODE | extFlag | KEYEVENTF_KEYUP };

            SendInput(1, new[] { down }, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(25);
            SendInput(1, new[] { up }, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(25);
        }

        public static void SendKeyRepeat(int vk, int times)
        {
            for (int i = 0; i < times; i++) SendKey(vk);
        }
    }
}
