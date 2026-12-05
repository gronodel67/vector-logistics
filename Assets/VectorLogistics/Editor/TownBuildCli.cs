using System;
using System.Collections.Generic;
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
    public static class TownBuildCli
    {
        public const string BuildId = "m2.20261125.117-town-candidate";
        public static void Validate()
        {
            try
            {
                ContentBuilder.ValidateContent();TownSchemaExport.Write();
                foreach(string id in new[]{"m2-town-v1","m2-endurance-v1","m2-load-v1"})
                {var config=PresetCatalog.Get(id);config.Validate();File.WriteAllText(ContentBuilder.Root+"/Content/Config/"+id+".json",StrictJson.Pretty(config));}
                AssetDatabase.Refresh();Debug.Log("M2_VALIDATE_SUCCEEDED");EditorApplication.Exit(0);
            }
            catch(Exception exception){Debug.LogException(exception);EditorApplication.Exit(1);}
        }
        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "windows", "VectorLogistics.exe", GraphicsDeviceType.Direct3D11);
        public static void Linux() => Build(BuildTarget.StandaloneLinux64, "linux", "VectorLogistics.x86_64", GraphicsDeviceType.OpenGLCore);

        internal static void Build(BuildTarget target, string platform, string executable, GraphicsDeviceType graphics, bool industry = false, bool events = false,bool rival=false,bool m6=false,bool publicPlayer=false)
        {
            M0Content content = null;
            string originalId = null;
            string originalStatus = null;
            try
            {
                if (Application.unityVersion != "2022.3.62f3" || !BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
                    throw new InvalidOperationException("Pinned Unity toolchain is required");
                ContentBuilder.ValidateContent();
                if (industry) IndustryBuildCli.WriteDefinitions(events,rival);
                else
                {
                    TownSchemaExport.Write();
                    foreach(string id in new[]{"m2-town-v1","m2-endurance-v1","m2-load-v1"})
                        File.WriteAllText(ContentBuilder.Root+"/Content/Config/"+id+".json",StrictJson.Pretty(PresetCatalog.Get(id)));
                }
                string buildId=m6?ReleaseBuildCli.BuildId:rival?RivalBuildCli.BuildId:events?EventBuildCli.BuildId:industry?IndustryBuildCli.BuildId:BuildId;
                const string buildIdArgument="--m6-build-id=";
                string requestedId=Environment.GetCommandLineArgs().FirstOrDefault(arg=>arg.StartsWith(buildIdArgument,StringComparison.Ordinal));
                if(requestedId!=null)
                {
                    buildId=requestedId.Substring(buildIdArgument.Length);
                    if(!m6||publicPlayer||!System.Text.RegularExpressions.Regex.IsMatch(buildId,@"\Am6\.[A-Za-z0-9._-]{1,80}\z"))
                        throw new InvalidOperationException("Invalid diagnostic M6 build ID");
                }
                string series=m6?"M6":rival?"M5":events?"M4":industry?"M3":"M2";
                string preset=events?EventRules.DefaultPreset:industry?IndustryRules.DefaultPreset:"m2-town-v1";
                AssetDatabase.Refresh();
                content = AssetDatabase.LoadAssetAtPath<M0Content>(ContentBuilder.Root + "/Content/M0Content.asset");
                originalId = content.BuildId;
                originalStatus = content.CheckedOn;
                content.BuildId = buildId;
                if(m6)content.CheckedOn="m6";
                EditorUtility.SetDirty(content);
                AssetDatabase.SaveAssets();
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { graphics });
                string outputArgument="--"+series.ToLowerInvariant()+"-build-output=";
                var requestedOutput=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith(outputArgument,StringComparison.Ordinal));
                var root = Path.GetFullPath(requestedOutput==null?
                    publicPlayer?Path.Combine("out",series,"release",platform):Path.Combine("out",series,platform):
                    requestedOutput.Substring(outputArgument.Length));
                if(!root.StartsWith(Path.GetFullPath(Path.Combine("out",series))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Build output escaped the project output directory");
                Directory.CreateDirectory(root);
                var staging = Path.Combine(root, "staging-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));
                Directory.CreateDirectory(staging);
                const string ultraArgument="--m6-ultra-source=";
                var ultraSource=Environment.GetCommandLineArgs().FirstOrDefault(arg=>arg.StartsWith(ultraArgument,StringComparison.Ordinal));
                string ultraBuild=null;
                UltraManifest ultraManifest=null;
                if(ultraSource!=null)
                {
                    if(!m6||publicPlayer)throw new InvalidOperationException("Ultra pilot is available in engineering builds");
                    ultraBuild=Path.Combine(root,Path.GetFileName(staging)+"-ultra");
                    UltraPackageBuilder.Build(Path.GetFullPath(ultraSource.Substring(ultraArgument.Length)),ultraBuild,target);
                    ultraManifest=StrictJson.Decode<UltraManifest>(File.ReadAllBytes(Path.Combine(ultraBuild,UltraManifest.FileName)));
                }
                bool tailnet=Environment.GetCommandLineArgs().Contains("--m6-tailnet-staging");
                if(tailnet&&(!m6||publicPlayer))throw new InvalidOperationException("Tailnet HTTP is restricted to closed M6 builds");
                var defines=new List<string>();
                if(!publicPlayer)defines.Add("VL_INTERNAL_BUILD");
                if(tailnet)defines.Add("VL_TAILNET_STAGING");
                if (Environment.GetCommandLineArgs().Contains("--m6-leaderboard"))
                {
                    if (!m6 || publicPlayer) throw new InvalidOperationException("Leaderboard is restricted to closed M6 builds");
                    defines.Add("VL_LEADERBOARD_BUILD");
                }
                var build = ReleasePlatformSettings.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray(),
                    locationPathName = Path.Combine(staging, executable), target = target,
                    options = BuildOptions.StrictMode, extraScriptingDefines = defines.ToArray(),
                    assetBundleManifestPath=ultraBuild==null?null:Path.Combine(ultraBuild,Path.GetFileName(ultraBuild)+".manifest"),
                }, ultraBuild, ultraManifest);
                if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors > 0)
                    throw new InvalidOperationException("Build failed: " + build.summary.result);
                foreach(string directory in Directory.GetDirectories(staging).Where(x=>Path.GetFileName(x).IndexOf("DoNotShip",StringComparison.OrdinalIgnoreCase)>=0))
                {
                    string source=Path.GetFullPath(directory);
                    string symbols=Path.GetFullPath(Path.Combine(root,"symbols-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+"-"+Path.GetFileName(directory)));
                    if(!source.StartsWith(Path.GetFullPath(staging)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
                        !symbols.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Invalid symbols directory");
                    Directory.Move(source,symbols);
                }
                var inputs = Directory.GetFiles(ContentBuilder.Root, "*", SearchOption.AllDirectories)
                    .Concat(AssetDatabase.GetDependencies(EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).Concat(new[]{ContentBuilder.Root+"/Content/M0Content.asset"}).ToArray(),true).Where(x=>x.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(x)))
                    .Concat(new[]{"Assets/music","Assets/sounds"}.Where(Directory.Exists).SelectMany(x=>Directory.GetFiles(x,"*",SearchOption.AllDirectories)))
                    .Concat(Directory.GetFiles("Packages", "*.json"))
                    .Concat(Directory.GetFiles("ProjectSettings", "*"))
                    .Where(x => (industry || !x.EndsWith(".meta", StringComparison.Ordinal)) && !x.EndsWith(".blend1", StringComparison.Ordinal))
                    .Select(x=>x.Replace('\\','/')).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)
                    .Select(x => new { path = x.Replace('\\', '/'), sha256 = ContentBuilder.HashFile(x) }).ToArray();
                File.WriteAllText(Path.Combine(staging, "SourceInputs.json"), SystemJson.Write(inputs));
                File.WriteAllText(Path.Combine(staging, "BuildManifest.json"), SystemJson.Write(new
                {
                    buildId, builtAtUtc = DateTime.UtcNow.ToString("O"), unity = Application.unityVersion,
                    revision = "96770f904ca7", backend = target == BuildTarget.Android || target == BuildTarget.iOS ? "IL2CPP" : "Mono",
                    pipeline = "URP 14.0.12", target = target.ToString(),
                    graphics = graphics.ToString(), rules = events?new[] { "m0.1",FreightRules.Version,TownRules.Version,IndustryRules.Version,EventRules.Version }:industry?new[] { "m0.1",FreightRules.Version,TownRules.Version,IndustryRules.Version }:new[] { "m0.1",FreightRules.Version,TownRules.Version }, generator = industry?4:3,
                    readableSaveFormats = rival?new[]{3,4,5,6,7,8,9}:events?new[] {3,4,5,6,7,8}:industry?new[] {3,4,5,6,7}:new[] {3,4,5,6}, freightFormat = 5, townFormat = 6, preset,
                    rivalStrategy=rival?RivalSnapshot.CurrentStrategy:null, rivalSessionSchema=rival?(int?)RivalSnapshot.CurrentSchema:null,
                    configHash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get(preset))),
                    sourceInputsSha256 = ContentBuilder.HashFile(Path.Combine(staging, "SourceInputs.json")), ownerAcceptance = "pending",
                    playerProfile=publicPlayer?"public":"diagnostics",ultraCatalogVersion=ultraManifest?.CatalogVersion,
                    tailnetHttp=tailnet
                }));
                File.WriteAllText(Path.Combine(staging, "LAUNCH.txt"),m6 ? ReleasePlatformSettings.LaunchInstructions(target,buildId,executable) : rival ? "Вектор Логистики. Внутренний кандидат M5. Новый контракт с соперником запускается из меню. Руководство docs/M5_RUNBOOK.md.\n" : events ? "Вектор Логистики. Внутренний кандидат M4. Новый контракт запускается из меню. Руководство docs/M4_RUNBOOK.md.\n" : industry ? "Вектор Логистики. Внутренний кандидат M3. Новый контракт запускается из меню. Руководство docs/M3_RUNBOOK.md.\n" :
                    "Вектор Логистики: внутренний кандидат M2.\nВыберите «Новый контракт» и «Начать экспедицию».\n" +
                    "Диагностика: --m2-demo --m2-fast либо --m2-load --m2-fast --m2-output=<каталог>\n" +
                    "Windows использует DX11, Linux — OpenGL Core.\nКоманды проверок и статус приёмки: docs/M2_RUNBOOK.md в исходниках проекта.\n");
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
                Debug.Log(series+"_BUILD_SUCCEEDED " + output);
                content=AssetDatabase.LoadAssetAtPath<M0Content>(ContentBuilder.Root+"/Content/M0Content.asset");
                content.BuildId=originalId;content.CheckedOn=originalStatus;EditorUtility.SetDirty(content);AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                content=AssetDatabase.LoadAssetAtPath<M0Content>(ContentBuilder.Root+"/Content/M0Content.asset");
                if(content!=null&&originalId!=null){content.BuildId=originalId;content.CheckedOn=originalStatus;EditorUtility.SetDirty(content);AssetDatabase.SaveAssets();}
                Debug.LogException(exception);EditorApplication.Exit(1);
            }
            finally
            {
                content=AssetDatabase.LoadAssetAtPath<M0Content>(ContentBuilder.Root+"/Content/M0Content.asset");
                if (content != null && originalId != null)
                {
                    content.BuildId = originalId;
                    content.CheckedOn = originalStatus;
                    EditorUtility.SetDirty(content);
                    AssetDatabase.SaveAssets();
                }
            }
        }
    }
}
