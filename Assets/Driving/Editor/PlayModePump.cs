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

    static PlayModePump() { EditorApplication.update += Pump; }

    static void Pump()
    {
        if (!Active || !EditorApplication.isPlaying) return;
        if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < .05f) EditorApplication.Step();
    }
}
