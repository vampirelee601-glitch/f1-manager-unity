#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Selects the F1Full WebGL template (canvas fills the browser viewport,
/// which is as close to fullscreen as iPhone Safari allows) as soon as
/// the editor loads the project, including in Unity Build Automation.
/// </summary>
[InitializeOnLoad]
public static class TemplateSetup
{
    static TemplateSetup()
    {
        if (PlayerSettings.WebGL.template != "PROJECT:F1Full")
        {
            PlayerSettings.WebGL.template = "PROJECT:F1Full";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[F1 Manager] WebGL template set to PROJECT:F1Full");
        }
    }
}
#endif
