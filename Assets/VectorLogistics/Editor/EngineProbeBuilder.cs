using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Runtime.Diagnostics;

namespace VectorLogistics.Editor
{
    public static class EngineProbeBuilder
    {
        private const string ScenePath = "Assets/VectorLogistics/Scenes/M0EngineProbe.unity";

        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, "windows", "M0EngineProbe.exe", GraphicsDeviceType.Direct3D11);
        }

        public static void BuildLinux()
        {
            Build(BuildTarget.StandaloneLinux64, "linux", "M0EngineProbe.x86_64", GraphicsDeviceType.OpenGLCore);
        }

        private static void Build(BuildTarget target, string platform, string executable, GraphicsDeviceType api)
        {
            try
            {
                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                    throw new InvalidOperationException("Required build support is not installed: " + target);
                TMP_FontAsset font = PrepareFont();
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var probe = new GameObject("Internal Engine Probe", typeof(EngineProbe)).GetComponent<EngineProbe>();
                probe.probeShader = Shader.Find("Universal Render Pipeline/Simple Lit");
                probe.probeFont = font;
                if (probe.probeShader == null) throw new InvalidOperationException("Pinned URP probe shader is unavailable.");
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save engine probe scene.");
                var namedTarget = UnityEditor.Build.NamedBuildTarget.Standalone;
                PlayerSettings.SetScriptingBackend(namedTarget, ScriptingImplementation.Mono2x);
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { api });
                string output = Path.GetFullPath(Path.Combine("out", "M0", "probe", platform, executable));
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = target,
                    options = BuildOptions.StrictMode
                });
                if (result.summary.result != BuildResult.Succeeded || result.summary.totalErrors != 0)
                    throw new InvalidOperationException("Engine probe build failed: " + result.summary.result);
                Debug.Log("M0_ENGINE_PROBE_BUILD_SUCCEEDED " + platform);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static TMP_FontAsset PrepareFont()
        {
            const string fontPath = "Assets/VectorLogistics/UI/Fonts/Inter-Regular SDF.asset";
            const string settingsPath = "Assets/VectorLogistics/UI/Resources/TMP Settings.asset";
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            AssetDatabase.Refresh();
            TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(settingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<TMP_Settings>();
                AssetDatabase.CreateAsset(settings, settingsPath);
            }
            var serialized = new SerializedObject(settings);
            var assetVersion = serialized.FindProperty("assetVersion");
            if (assetVersion != null) assetVersion.stringValue = "2";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            if (TMP_Settings.LoadDefaultSettings() == null)
                throw new InvalidOperationException("TMP settings could not be loaded before font generation.");
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
            string required = System.IO.File.Exists("Assets/VectorLogistics/Content/Localization/ru.json")
                ? System.IO.File.ReadAllText("Assets/VectorLogistics/Content/Localization/ru.json") + "0123456789%.,:;/+-()[]₽×≥−→·…\u00a0\u202f"
                : "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя₽";
            required += new string(Enumerable.Range(32,95).Select(x=>(char)x).ToArray()) + "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя";
            required = new string(required.Where(c => !char.IsControl(c)).Distinct().ToArray());
            if (font == null || font.material == null || font.atlasTextures.Length == 0 || font.atlasTextures[0] == null || !font.HasCharacters(required))
            {
                if (font != null) AssetDatabase.DeleteAsset(fontPath);
                Font source = AssetDatabase.LoadAssetAtPath<Font>("Assets/VectorLogistics/UI/Fonts/Inter-Regular.ttf");
                if (source == null) throw new InvalidOperationException("Pinned licensed Inter-Regular.ttf is required.");
                font = TMP_FontAsset.CreateFontAsset(source,64,6,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,2048,2048);
                font.name = "Inter-Regular SDF";
                string glyphs = new string(Enumerable.Range(32, 95).Concat(Enumerable.Range(0x400, 256))
                    .Concat(new[] { 0x20BD, 0x2014, 0x2265, 0x00D7 }).Select(value => (char)value).ToArray());
                // Some extended Cyrillic letters may be absent; required Russian coverage is checked below.
                font.TryAddCharacters(required, out string missing);
                if (!string.IsNullOrEmpty(missing)) throw new InvalidOperationException("Missing catalogue glyphs: " + missing);
                if (!font.HasCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя₽"))
                    throw new InvalidOperationException("Font is missing required Latin/Cyrillic glyphs.");
                // CreateAsset invokes TMP editor callbacks. Keep the native subobjects alive
                // across that callback, and freeze the completed atlas before serialization.
                Material material = font.material;
                Texture2D[] atlases = font.atlasTextures.ToArray();
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                AssetDatabase.CreateAsset(font, fontPath);
                if (!AssetDatabase.Contains(material)) AssetDatabase.AddObjectToAsset(material, fontPath);
                foreach (Texture2D texture in atlases)
                    if (texture != null && !AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, fontPath);
                font.material = material;
                font.atlasTextures = atlases;
                EditorUtility.SetDirty(font);
            }
            serialized.Update();
            serialized.FindProperty("m_defaultFontAsset").objectReferenceValue = font;
            serialized.FindProperty("m_defaultFontSize").floatValue = 26;
            serialized.FindProperty("m_defaultAutoSizeMinRatio").floatValue = 0.5f;
            serialized.FindProperty("m_defaultAutoSizeMaxRatio").floatValue = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return font;
        }
    }
}
