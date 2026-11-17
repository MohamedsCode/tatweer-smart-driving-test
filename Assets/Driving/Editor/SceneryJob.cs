using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Runs explicit environment authoring jobs from the shared workspace.
// The request is consumed once and every outcome is written to the review folder.
[InitializeOnLoad]
public static class SceneryJob
{
    private const string RequestPath = "Temp/SceneryJob.request";
    private const string OutputPath = "Artifacts/SceneryReview/job-result.txt";

    static SceneryJob()
    {
        EditorApplication.update += Poll;
    }

    private static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
        string operation = File.ReadAllText(RequestPath).Trim();
        File.Delete(RequestPath);
        Directory.CreateDirectory("Artifacts/SceneryReview");
        try
        {
            if (operation == "recover-editor")
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                File.WriteAllText(OutputPath, "EDITOR PLATFORM RECOVERED");
                return;
            }
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play mode before scenery authoring.");
            if (EditorSceneManager.GetActiveScene().path != "Assets/Driving/DrivingCity.unity")
                throw new InvalidOperationException("DrivingCity must be the active scene.");
            switch (operation)
            {
                case "audit":
                    File.WriteAllText(OutputPath, "READY\n" + EditorSceneManager.GetActiveScene().path
                        + "\nRenderers " + UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length);
                    SceneryEnrichment.CaptureViews("before");
                    break;
                case "build":
                    SceneryEnrichment.Build();
                    File.WriteAllText(OutputPath, "BUILD COMPLETE");
                    break;
                case "capture":
                    SceneryEnrichment.CaptureViews("after");
                    File.WriteAllText(OutputPath, "CAPTURES COMPLETE");
                    break;
                case "validate":
                    File.WriteAllText(OutputPath, SceneryEnrichment.Validate());
                    break;
                default:
                    throw new ArgumentException("Unknown scenery job " + operation);
            }
        }
        catch (Exception exception)
        {
            File.WriteAllText(OutputPath, exception.ToString());
            Debug.LogException(exception);
        }
    }
}
