using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class Quest2Build
{
    public const string Output = "Builds/Quest2/VRDrivingSimulator.apk";

    [MenuItem("Desert Drive/Build Quest 2 Development APK")]
    public static void Build()
    {
        var module = Path.Combine(EditorApplication.applicationContentsPath,
            "PlaybackEngines/AndroidPlayer/UnityEditor.Android.Extensions.dll");
        if (!File.Exists(module))
            throw new BuildFailedException("Android Build Support is incomplete: " + module);
        // Batch startup may have an untitled empty scene; build only saved scene assets.
        if (!Application.isBatchMode && !UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes())
            throw new BuildFailedException("Could not save open scenes.");
        AssetDatabase.SaveAssets();
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle = false;
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new BuildFailedException("Could not activate Android.");
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0 || scenes[0] != "Assets/Driving/DrivingCity.unity")
            throw new BuildFailedException("Expected DrivingCity as startup scene; inspect Build Settings.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes, locationPathName = Output, target = BuildTarget.Android,
            options = BuildOptions.Development
        });
        var summary = report.summary;
        File.WriteAllText("Builds/Quest2/build-result.txt", string.Format(
            "Result: {0}\nErrors: {1}\nWarnings: {2}\nBytes: {3}\nDuration: {4}\nPackage: {5}\n",
            summary.result, summary.totalErrors, summary.totalWarnings, summary.totalSize,
            summary.totalTime, PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)));
        if (summary.result != BuildResult.Succeeded || !File.Exists(Output))
            throw new BuildFailedException("Quest 2 APK build failed. See Editor log and build-result.txt.");
        Debug.Log("QUEST2_BUILD_SUCCEEDED " + Path.GetFullPath(Output));
    }
}
