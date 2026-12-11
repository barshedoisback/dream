using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Runs a menu command by itself when MuseumAutoRun.flag appears in the project folder. The flag is looked for after
/// every script reload and every two seconds while the editor is idle, so Unity does not need to be clicked.
/// "all" = backup, then the full build and bakes. "all+playtest" = the same, then the game's self-test once the bakes are done.
/// "retune" = bake only the night again. "playtest" = play the game's self-test. The flag is deleted first, so it runs once.
/// </summary>
[InitializeOnLoad]
public static class MuseumCuteAutoRun
{
    const string Flag = "MuseumAutoRun.flag";
    const string Then = "MuseumAutoRun.next";
    const string BakeLog = "Logs/MuseumCuteTimeOfDay.log";
    static double nextLook;

    static MuseumCuteAutoRun()
    {
        EditorApplication.delayCall += Check;
        EditorApplication.update += Poll;
    }

    static bool Busy()
    {
        return EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || Lightmapping.isRunning;
    }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextLook) return;
        nextLook = EditorApplication.timeSinceStartup + 2.0;
        if (Busy()) return;
        // a queued follow-up waits for the bakes to finish
        if (File.Exists(Then) && File.Exists(BakeLog) && File.ReadAllText(BakeLog).Contains("TOD_DONE"))
        {
            string mode = File.ReadAllText(Then).Trim();
            File.Delete(Then);
            File.WriteAllText(Flag, mode);
        }
        if (File.Exists(Flag)) Check();
    }

    static void Check()
    {
        if (!File.Exists(Flag) || Busy()) return;
        AssetDatabase.Refresh();                     // pick up new files without the editor needing focus
        if (EditorApplication.isCompiling) return;   // scripts changed: this runs again after the reload
        string mode = File.ReadAllText(Flag).Trim();
        File.Delete(Flag);
        Debug.Log("MUSEUM_AUTORUN " + mode);
        if (mode == "all+playtest") { File.WriteAllText(BakeLog, "AUTORUN_PENDING\n"); File.WriteAllText(Then, "playtest"); mode = "all"; }
        if (mode == "all") { MuseumCuteFinal.BackupNow(); MuseumCuteTimeBake.All(); }
        else if (mode == "retune") MuseumCuteTimeBake.RetuneNight();
        else if (mode == "playtest") { File.WriteAllText("MuseumGameTest.flag", "1"); EditorApplication.isPlaying = true; }
    }
}
