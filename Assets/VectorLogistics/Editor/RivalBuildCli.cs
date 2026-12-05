using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Editor
{
    public static class RivalBuildCli
    {
        public const string BuildId = "m5.20261126.4-rival-candidate";

        public static void Validate()
        {
            try
            {
                ContentBuilder.ValidateContent();
                IndustryBuildCli.WriteDefinitions(true,true);
                AssetDatabase.Refresh();
                Debug.Log("M5_VALIDATE_SUCCEEDED");
                EditorApplication.Exit(0);
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        public static void Windows() => TownBuildCli.Build(BuildTarget.StandaloneWindows64,
            "windows","VectorLogistics.exe",GraphicsDeviceType.Direct3D11,true,true,true);
        public static void Linux() => TownBuildCli.Build(BuildTarget.StandaloneLinux64,
            "linux","VectorLogistics.x86_64",GraphicsDeviceType.OpenGLCore,true,true,true);
    }
}
