using BepInEx.Logging;
using System;
using System.Diagnostics;
using System.IO;

namespace AbyssSL;

/// <summary>
/// The pet is a separate WPF process so it can leave the game window, stay on top,
/// and keep running while the game/SL is minimized.
/// </summary>
public static class NinaDesktopPet
{
    public static void Start(string pluginDir, ManualLogSource logger)
    {
        try
        {
            string exe = Path.Combine(pluginDir, "NinaPet.exe");
            if (!File.Exists(exe))
            {
                logger.LogWarning("nina desktop pet exe missing: " + exe);
                return;
            }
            string frames = Path.Combine(pluginDir, "nina");
            string stats = Path.Combine(pluginDir, "drop_stats.json");
            string battleSignal = Path.Combine(pluginDir, "nina_battle.txt");
            string topmostReset = Path.Combine(pluginDir, "nina_topmost_reset.txt");
            string gamePid = Process.GetCurrentProcess().Id.ToString();
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "\"" + frames + "\" \"" + stats + "\" \"" + battleSignal + "\" \"" + topmostReset + "\" " + gamePid,
                WorkingDirectory = pluginDir,
                UseShellExecute = false
            };
            Process.Start(psi);
            logger.LogInfo("nina desktop pet launched: " + exe);
        }
        catch (Exception e)
        {
            logger.LogWarning("nina desktop pet launch failed: " + e.Message);
        }
    }
}
