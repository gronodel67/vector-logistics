using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    public static class FreightBuildCli
    {
        public const string BuildId = "m1.20261106.4-contract-report";
        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "windows", "VectorLogistics.exe", GraphicsDeviceType.Direct3D11);
        public static void Linux() => Build(BuildTarget.StandaloneLinux64, "linux", "VectorLogistics.x86_64", GraphicsDeviceType.OpenGLCore);

        private static void Build(BuildTarget target, string platform, string executable, GraphicsDeviceType graphics)
        {
            M0Content content = null;
            string originalId = null;
            try
            {
                if (Application.unityVersion != "2022.3.62f3" || !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                    throw new InvalidOperationException("Pinned Unity toolchain is required");
                ContentBuilder.ValidateContent();
                FreightSchemaExport.Write();
                content = AssetDatabase.LoadAssetAtPath<M0Content>(ContentBuilder.Root + "/Content/M0Content.asset");
                originalId = content.BuildId;
                content.BuildId = BuildId;
                EditorUtility.SetDirty(content);
                AssetDatabase.SaveAssets();
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { graphics });
                const string outputArgument="--m1-build-output=";
                var requestedOutput=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith(outputArgument,StringComparison.Ordinal));
                var root = Path.GetFullPath(requestedOutput==null?Path.Combine("out/M1",platform):requestedOutput.Substring(outputArgument.Length));
                if(!root.StartsWith(Path.GetFullPath("out/M1")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("M1 build output must remain inside this project's out/M1 directory");
                Directory.CreateDirectory(root);
                var staging = Path.Combine(root, "staging-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));
                Directory.CreateDirectory(staging);
                var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray(),
                    locationPathName = Path.Combine(staging, executable), target = target,
                    options = BuildOptions.StrictMode, extraScriptingDefines = new[] { "VL_INTERNAL_BUILD" }
                });
                if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors > 0)
                    throw new InvalidOperationException("M1 build failed: " + build.summary.result);
                foreach(string directory in Directory.GetDirectories(staging).Where(x=>Path.GetFileName(x).IndexOf("DoNotShip",StringComparison.OrdinalIgnoreCase)>=0))
                {
                    string source=Path.GetFullPath(directory);
                    string symbols=Path.GetFullPath(Path.Combine(root,"symbols-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+"-"+Path.GetFileName(directory)));
                    if(!source.StartsWith(Path.GetFullPath(staging)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
                        !symbols.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Invalid symbols directory");
                    Directory.Move(source,symbols);
                }
                var inputs = Directory.GetFiles(ContentBuilder.Root, "*", SearchOption.AllDirectories)
                    .Concat(new[]{"Assets/music","Assets/sounds"}.Where(Directory.Exists).SelectMany(x=>Directory.GetFiles(x,"*",SearchOption.AllDirectories)))
                    .Concat(Directory.GetFiles("Packages", "*.json"))
                    .Concat(Directory.GetFiles("ProjectSettings", "*"))
                    .Where(x => !x.EndsWith(".meta", StringComparison.Ordinal) && !x.EndsWith(".blend1", StringComparison.Ordinal))
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .Select(x => new { path = x.Replace('\\', '/'), sha256 = ContentBuilder.HashFile(x) }).ToArray();
                File.WriteAllText(Path.Combine(staging, "SourceInputs.json"), SystemJson.Write(inputs));
                File.WriteAllText(Path.Combine(staging, "BuildManifest.json"), SystemJson.Write(new
                {
                    buildId = BuildId, builtAtUtc = DateTime.UtcNow.ToString("O"), unity = Application.unityVersion,
                    revision = "96770f904ca7", backend = "Mono", pipeline = "URP 14.0.12", target = target.ToString(),
                    graphics = graphics.ToString(), rules = new[] { "m0.1", FreightRules.Version }, generator = 3,
                    readableSaveFormats = new[] { 3, 4, 5 }, freightFormat = 5, preset = "m1-network-v1",
                    configHash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get("m1-network-v1"))),
                    sourceInputsSha256 = ContentBuilder.HashFile(Path.Combine(staging, "SourceInputs.json")), ownerAcceptance = "pending"
                }));
                File.WriteAllText(Path.Combine(staging, "LAUNCH.txt"),
                    "Vector Logistics M1 internal candidate.\nChoose New Contract and Start Expedition.\n" +
                    "Diagnostics: --m1-demo --m1-fast or --m1-load --m1-fast --m1-output=<directory>\n" +
                    "Windows uses DX11, Linux uses OpenGL Core.\nSee docs/M1_RUNBOOK.md in the source tree for checks and acceptance status.\n");
                var notices = Path.Combine(staging, "THIRD_PARTY_NOTICES");
                Directory.CreateDirectory(notices);
                foreach (string file in Directory.GetFiles("licenses"))
                    File.Copy(file, Path.Combine(notices, Path.GetFileName(file)), true);
                foreach (string package in Directory.GetDirectories("Library/PackageCache"))
                    foreach (string file in Directory.GetFiles(package, "*LICENSE*", SearchOption.TopDirectoryOnly))
                        File.Copy(file, Path.Combine(notices, Path.GetFileName(package) + "-" + Path.GetFileName(file)), true);
                string output = Path.Combine(root, "player");
                if (Directory.Exists(output))
                {
                    if (System.Diagnostics.Process.GetProcesses().Any(x =>
                    {
                        try { return x.MainModule.FileName.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); }
                        catch { return false; }
                    })) throw new InvalidOperationException("Player directory is in use");
                    Directory.Move(output, Path.Combine(root, "previous-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")));
                }
                Directory.Move(staging, output);
                Debug.Log("M1_BUILD_SUCCEEDED " + output);
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
            finally
            {
                if (content != null && originalId != null)
                {
                    content.BuildId = originalId;
                    EditorUtility.SetDirty(content);
                    AssetDatabase.SaveAssets();
                }
            }
        }
    }
}
