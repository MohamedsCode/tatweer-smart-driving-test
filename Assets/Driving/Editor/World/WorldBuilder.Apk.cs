using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// op qa-apk: release (non-development) Quest 2 APK - IL2CPP, ARM64, startup scene DrivingCity - plus a size report
// (the 25 largest packed assets) written to Builds/Quest2/release-build.txt.
public static partial class WorldBuilder
{
    const string ReleaseApk = "Builds/Quest2/TatweerSmartDrivingTest.apk";

    static string QaApk()
    {
        var sb = new StringBuilder();
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle = false;
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            return "Could not switch to Android.";
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0 || scenes[0] != "Assets/Driving/DrivingCity.unity") return "Startup scene is not DrivingCity.";
        Directory.CreateDirectory(Path.GetDirectoryName(ReleaseApk));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = ReleaseApk, target = BuildTarget.Android, options = BuildOptions.None });
        var s = report.summary;
        long apk = File.Exists(ReleaseApk) ? new FileInfo(ReleaseApk).Length : 0;
        sb.AppendLine($"Result {s.result}, errors {s.totalErrors}, warnings {s.totalWarnings}, time {s.totalTime}");
        sb.AppendLine($"APK {Path.GetFullPath(ReleaseApk)}: {apk / (1024f * 1024f):0.0} MB (build report total {s.totalSize / (1024f * 1024f):0.0} MB)");
        sb.AppendLine($"Package {PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)}, version {PlayerSettings.bundleVersion} ({PlayerSettings.Android.bundleVersionCode})");
        var sizes = report.packedAssets.SelectMany(p => p.contents).GroupBy(c => c.sourceAssetPath).Select(g => (path: g.Key, bytes: g.Sum(x => (long)x.packedSize))).OrderByDescending(x => x.bytes).Take(25);
        sb.AppendLine("Largest packed assets:");
        foreach (var (path, bytes) in sizes) sb.AppendLine($"  {bytes / (1024f * 1024f),7:0.0} MB  {path}");
        var byType = report.packedAssets.SelectMany(p => p.contents).GroupBy(c => Path.GetExtension(c.sourceAssetPath)).Select(g => (ext: g.Key, bytes: g.Sum(x => (long)x.packedSize))).OrderByDescending(x => x.bytes).Take(10);
        sb.AppendLine("By type:");
        foreach (var (ext, bytes) in byType) sb.AppendLine($"  {bytes / (1024f * 1024f),7:0.0} MB  {ext}");
        File.WriteAllText("Builds/Quest2/release-build.txt", sb.ToString());
        return sb.ToString();
    }
}
