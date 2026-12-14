#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Forces the F1Full WebGL template (canvas fills the whole browser
/// viewport, which is as close to fullscreen as iPhone Safari allows)
/// for every WebGL build, no matter how the build is started.
///
/// Why this exists: the repo has no ProjectSettings/ProjectSettings.asset,
/// so a fresh clone (e.g. Unity Build Automation) starts from Unity's
/// default PlayerSettings, whose WebGL template is the built-in Default
/// page with a small fixed-size canvas. BuildScript.BuildWebGL sets the
/// template, but cloud builds do not run that method, so the selection
/// has to happen in code Unity itself invokes:
///
/// 1. [InitializeOnLoad] + EditorApplication.delayCall: applies and saves
///    the setting once the editor has finished importing. Deferred on
///    purpose: in a fresh clone the static constructor can run before
///    Assets/WebGLTemplates has been imported, and assigning a template
///    Unity does not know about yet does not stick.
/// 2. IPreprocessBuildWithReport with a very early callbackOrder: runs at
///    the start of every Player build (menu, command line, or Unity
///    Build Automation), after import, and re-applies the template in
///    memory before Unity generates index.html from it. It logs the
///    before/after value and fails the build loudly if the template did
///    not stick, instead of silently shipping the small default canvas.
/// </summary>
[InitializeOnLoad]
public class TemplateSetup : IPreprocessBuildWithReport
{
    /// <summary>PlayerSettings value for Assets/WebGLTemplates/F1Full.</summary>
    public const string TemplateName = "PROJECT:F1Full";

    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 720;

    static TemplateSetup()
    {
        EditorApplication.delayCall += ApplyAndSave;
    }

    // Run before any other preprocess callback so nothing else can
    // observe or override the default template.
    public int callbackOrder { get { return -10000; } }

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL)
        {
            return;
        }

        string before = PlayerSettings.WebGL.template;
        Apply();
        string after = PlayerSettings.WebGL.template;
        Debug.Log("[F1 Manager] WebGL template before build: '" + before +
                  "' -> '" + after + "'");

        if (after != TemplateName)
        {
            throw new BuildFailedException(
                "[F1 Manager] WebGL template did not stick: expected '" +
                TemplateName + "' but PlayerSettings.WebGL.template is '" +
                after + "'. Check that " +
                "Assets/WebGLTemplates/F1Full/index.html is in the repo.");
        }
    }

    /// <summary>
    /// Applies the template (and the matching default resolution) to the
    /// in-memory PlayerSettings. This is what the current build uses when
    /// it generates index.html; no save is needed for the build itself.
    /// </summary>
    public static void Apply()
    {
        PlayerSettings.WebGL.template = TemplateName;
        PlayerSettings.defaultScreenWidth = DefaultWidth;
        PlayerSettings.defaultScreenHeight = DefaultHeight;
        PlayerSettings.runInBackground = true;
    }

    private static void ApplyAndSave()
    {
        bool changed = PlayerSettings.WebGL.template != TemplateName
            || PlayerSettings.defaultScreenWidth != DefaultWidth
            || PlayerSettings.defaultScreenHeight != DefaultHeight
            || !PlayerSettings.runInBackground;
        if (!changed)
        {
            return;
        }

        Apply();
        AssetDatabase.SaveAssets();
        Debug.Log("[F1 Manager] WebGL template set to " + TemplateName);
    }
}
#endif
