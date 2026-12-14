#if UNITY_EDITOR
using System.IO;
using F1ManagerPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BuildScript
{
    private const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("F1 Manager/Create Main Scene")]
    public static void CreateMainScene()
    {
        Scene scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject bootstrap = new GameObject("F1 Manager Bootstrap");
        bootstrap.AddComponent<RaceManager>();
        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true)
        };
        AssetDatabase.SaveAssets();
        Debug.Log("[F1 Manager] Main scene created at " + ScenePath);
    }

    [MenuItem("F1 Manager/Build WebGL")]
    public static void BuildWebGLMenu()
    {
        BuildWebGL();
    }

    /// <summary>Entry point for CI: -executeMethod BuildScript.BuildWebGL</summary>
    public static void BuildWebGL()
    {
        CreateMainScene();

        PlayerSettings.companyName = "Eric";
        PlayerSettings.productName = "F1 Manager Prototype";
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.runInBackground = true;
        PlayerSettings.WebGL.template = "PROJECT:F1Full";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

        string output = Path.Combine("build", "WebGL");
        Directory.CreateDirectory(output);
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = output,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };
        UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            throw new System.Exception("WebGL build failed: " + report.summary.result);
        }
        Debug.Log("[F1 Manager] WebGL build succeeded: " + output);
    }
}
#endif
