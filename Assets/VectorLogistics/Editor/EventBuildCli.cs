using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Editor
{
    public static class EventBuildCli
    {
        public const string BuildId = "m4.20261126.5-events-candidate";

        public static void Validate()
        {
            try
            {
                ContentBuilder.ValidateContent();
                IndustryBuildCli.WriteDefinitions(true);
                AssetDatabase.Refresh();
                Debug.Log("M4_VALIDATE_SUCCEEDED");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Windows() => TownBuildCli.Build(BuildTarget.StandaloneWindows64,
            "windows", "VectorLogistics.exe", GraphicsDeviceType.Direct3D11, true, true);
        public static void Linux() => TownBuildCli.Build(BuildTarget.StandaloneLinux64,
            "linux", "VectorLogistics.x86_64", GraphicsDeviceType.OpenGLCore, true, true);
    }
}
