using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Logging;

namespace AbyssSL;

internal static class BepConsoleBridge
{
    private const string CommandFile = "nina_bep_console_cmd.txt";
    private const string StateFile = "nina_bep_console_state.txt";

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private static string CommandPath => Path.Combine(Plugin.Dir, CommandFile);
    private static string StatePath => Path.Combine(Plugin.Dir, StateFile);

    internal static void Initialize()
    {
        try
        {
            WriteState(IsConsoleVisible());
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("bep console state: " + e.Message);
        }
    }

    internal static void Poll()
    {
        try
        {
            string path = CommandPath;
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path);
            try { File.Delete(path); } catch { }
            if (lines.Length < 2) return;
            if (!int.TryParse(lines[1].Trim(), out int pid)
                || pid != Process.GetCurrentProcess().Id)
                return;
            string command = lines[0].Trim().ToLowerInvariant();
            if (command == "on") SetVisible(true);
            else if (command == "off") SetVisible(false);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("bep console command: " + e.Message);
        }
    }

    private static bool IsConsoleVisible()
    {
        IntPtr handle = GetConsoleWindow();
        return handle != IntPtr.Zero && IsWindowVisible(handle);
    }

    private static void WriteState(bool visible)
    {
        File.WriteAllText(StatePath, visible ? "1" : "0", new UTF8Encoding(false));
    }

    private static void SetVisible(bool visible)
    {
        try
        {
            if (visible)
            {
                if (!BepInEx.ConsoleManager.ConsoleActive)
                    BepInEx.ConsoleManager.CreateConsole();
                if (!BepInEx.Logging.Logger.Listeners.OfType<ConsoleLogListener>().Any())
                    BepInEx.Logging.Logger.Listeners.Add(new ConsoleLogListener());
                IntPtr handle = GetConsoleWindow();
                if (handle != IntPtr.Zero)
                    ShowWindow(handle, 5);
            }
            else
            {
                IntPtr handle = GetConsoleWindow();
                if (handle != IntPtr.Zero)
                    ShowWindow(handle, 0);
            }
            bool actual = IsConsoleVisible();
            WriteState(actual);
            Plugin.WriteLog("BEP_CONSOLE " + (actual ? "on" : "off"));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("bep console toggle: " + e.Message);
        }
    }
}
