using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static class PetLauncher
{
    private static readonly int Session = Process.GetCurrentProcess().SessionId;
    private static readonly string PetPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RonaldoPet.exe");

    private const string PetWindowTitle = "C 罗 · Codex 桌宠";
    private const uint WmClose = 0x0010;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string windowName);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--test-close") {
            Environment.ExitCode = ClosePet() ? 0 : 1;
            return;
        }

        using (var singleton = new Mutex(false, @"Local\RonaldoPetFollowChatGPT"))
        {
            if (!singleton.WaitOne(0)) return;
            try {
                bool handled = false;
                int closedChecks = 0;
                while (true) {
                    bool open = IsRunning("ChatGPT", true) || IsRunning("Codex", true);
                    if (open) {
                        closedChecks = 0;
                        if (!handled) handled = IsRunning("RonaldoPet", false) || LaunchPet();
                    }
                    else if (++closedChecks >= 2) {
                        if (handled) ClosePet();
                        handled = false;
                        closedChecks = 2;
                    }
                    Thread.Sleep(open ? 1500 : 1000);
                }
            }
            finally { singleton.ReleaseMutex(); }
        }
    }

    private static bool IsRunning(string name, bool needsWindow)
    {
        bool found = false;
        foreach (Process process in Process.GetProcessesByName(name)) {
            using (process) {
                try {
                    if (process.SessionId == Session && (!needsWindow || process.MainWindowHandle != IntPtr.Zero))
                        found = true;
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        return found;
    }

    private static bool ClosePet()
    {
        // The transparent pet is hidden from the taskbar, so MainWindowHandle can be zero.
        IntPtr window = FindWindow(null, PetWindowTitle);
        uint processId;
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out processId) == 0)
            return false;
        try {
            using (var process = Process.GetProcessById((int)processId)) {
                if (process.SessionId != Session ||
                    !string.Equals(process.MainModule.FileName, PetPath, StringComparison.OrdinalIgnoreCase))
                    return false;
                return PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private static bool LaunchPet()
    {
        try {
            var settings = new ProcessStartInfo(PetPath) {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(PetPath)
            };
            using (Process pet = Process.Start(settings)) return pet != null;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
        catch (InvalidOperationException) { return false; }
    }
}

