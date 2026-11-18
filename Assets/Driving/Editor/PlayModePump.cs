using UnityEditor;
using UnityEngine;

// Advances a paused Play-mode session frame by frame from the editor update loop.
// Used for automated tests when the editor window cannot render (e.g. locked display),
// in which case Unity does not tick the player loop on its own.
[InitializeOnLoad]
public static class PlayModePump
{
    const string Key = "DesertDrive.PlayModePump";
    public static bool Active { get => SessionState.GetBool(Key, false); set => SessionState.SetBool(Key, value); }
    // Real-time pacing: only step when game time has fallen behind the wall clock (audio tests need this).
    public static bool RealTime { get => SessionState.GetBool(Key + ".rt", false); set => SessionState.SetBool(Key + ".rt", value); }
    static float offset = float.NaN;

    static PlayModePump() { EditorApplication.update += Pump; }

    static void Pump()
    {
        if (!Active || !EditorApplication.isPlaying) { offset = float.NaN; return; }
        if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
        float start = Time.realtimeSinceStartup;
        if (RealTime)
        {
            if (float.IsNaN(offset)) offset = Time.realtimeSinceStartup - Time.unscaledTime;
            while (Time.unscaledTime < Time.realtimeSinceStartup - offset && Time.realtimeSinceStartup - start < .05f) EditorApplication.Step();
            return;
        }
        while (Time.realtimeSinceStartup - start < .05f) EditorApplication.Step();
    }
}
