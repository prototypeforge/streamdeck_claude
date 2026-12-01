using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ClaudeAgents
{
    /// <summary>Brings the Claude desktop app to the foreground, or launches it.</summary>
    static class Focus
    {
        const string StoreAppId = "Claude_pzs8sxrjxfjjc!Claude";

        delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        static string ClassOf(IntPtr h)
        {
            var cls = new StringBuilder(64);
            GetClassName(h, cls, 64);
            return cls.ToString();
        }

        static string ProcessOf(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; }
        }

        static bool IsDesktopApp(IntPtr h)
        {
            return ClassOf(h).StartsWith("Chrome_WidgetWin") && string.Equals(ProcessOf(h), "claude", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The window the user is typing in right now. Called when a console session receives a prompt:
        /// at that moment the foreground window is the terminal hosting that session.
        /// </summary>
        public static long CaptureTerminal()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero || IsDesktopApp(h)) return 0;
                string proc = ProcessOf(h);
                if (string.Equals(proc, "StreamDeck", StringComparison.OrdinalIgnoreCase) || string.Equals(proc, "explorer", StringComparison.OrdinalIgnoreCase)) return 0;
                return h.ToInt64();
            }
            catch { return 0; }
        }

        /// <summary>Focuses the terminal window of a console session; falls back to any terminal, then the desktop app.</summary>
        public static void ActivateTerminal(long hwnd)
        {
            try
            {
                IntPtr h = new IntPtr(hwnd);
                if (hwnd != 0 && IsWindow(h)) { Bring(h); return; }
                foreach (string cls in new[] { "CASCADIA_HOSTING_WINDOW_CLASS", "ConsoleWindowClass" })
                {
                    IntPtr found = IntPtr.Zero;
                    string want = cls;
                    EnumWindows(delegate(IntPtr w, IntPtr l)
                    {
                        if (IsWindowVisible(w) && ClassOf(w) == want) { found = w; return false; }
                        return true;
                    }, IntPtr.Zero);
                    if (found != IntPtr.Zero) { Bring(found); return; }
                }
            }
            catch (Exception e) { Program.Log("focus terminal: " + e.Message); }
            Activate();
        }

        public static void Activate()
        {
            try
            {
                IntPtr h = FindWindow();
                if (h != IntPtr.Zero) { Bring(h); return; }
                Launch();
                // A freshly launched app normally takes focus itself; nudge it if it did not.
                for (int i = 0; i < 20; i++)
                {
                    Thread.Sleep(300);
                    h = FindWindow();
                    if (h != IntPtr.Zero) { Bring(h); return; }
                }
            }
            catch (Exception e) { Program.Log("focus: " + e.Message); }
        }

        static IntPtr FindWindow()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0) return true;
                if (IsDesktopApp(h)) { found = h; return false; }   // Electron main window
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static void Bring(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
            uint dummy;
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out dummy);
            uint me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(me, fgThread, false);
            if (GetForegroundWindow() != h)
            {
                // Windows refuses focus changes from background processes unless input was just seen.
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                keybd_event(0x12, 0, 2, UIntPtr.Zero);
                SetForegroundWindow(h);
            }
        }

        static void Launch()
        {
            string classic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnthropicClaude", "claude.exe");
            if (File.Exists(classic)) { Process.Start(classic); return; }
            Process.Start("explorer.exe", "shell:AppsFolder\\" + StoreAppId);
        }
    }
}
