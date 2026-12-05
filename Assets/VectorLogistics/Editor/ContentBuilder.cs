using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Editor
{
    public static class ContentBuilder
    {
        public const string Root="Assets/VectorLogistics";
        public static void Validate()
        {
            try{CreateM0Content();ValidateContent();Debug.Log("M0_CONTENT_VALIDATED");EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
        public static M0Content CreateM0Content()
        {
            Directory.CreateDirectory(Root+"/Content/Config");Directory.CreateDirectory(Root+"/Scenes");Directory.CreateDirectory(Root+"/Content/Audio");Directory.CreateDirectory(Root+"/Audio/Review");
            foreach(string id in new[]{"m0-test-v1","m0-test-v2","m0-endurance-v1","m0-endurance-v2"})
                File.WriteAllText(Root+"/Content/Config/"+id+".json",StrictJson.Pretty(PresetCatalog.Get(id)),new UTF8Encoding(false));
            AssetDatabase.Refresh();var font=EngineProbeBuilder.PrepareFont();
            var shader=Shader.Find("Universal Render Pipeline/Simple Lit");if(shader==null)throw new InvalidOperationException("URP shader unavailable");
            var palette=M0ArtBuilder.CreatePalette(shader);var models=DetailArtImporter.Build(palette);
            string path=Root+"/Content/M0Content.asset";var content=AssetDatabase.LoadAssetAtPath<M0Content>(path);
            if(content==null){content=ScriptableObject.CreateInstance<M0Content>();AssetDatabase.CreateAsset(content,path);}
            content.Font=font;content.WorldShader=shader;content.Palette=palette;content.Models=models;content.BuildId="m0.20261104.18-fence";content.CheckedOn="Инженерная сборка; требуется визуальная приёмка владельца";
            string terrainPath=Root+"/Art/Materials/VisualTerrain.mat";var terrain=AssetDatabase.LoadAssetAtPath<Material>(terrainPath);if(terrain==null){terrain=new Material(Shader.Find("VectorLogistics/VisualTerrain"));AssetDatabase.CreateAsset(terrain,terrainPath);}terrain.shader=Shader.Find("VectorLogistics/VisualTerrain");terrain.enableInstancing=true;DetailArtImporter.GroundDetail(terrain);palette[6].shader=Shader.Find("VectorLogistics/Water");palette[6].SetTexture("_DetailMap",terrain.GetTexture("_DetailMap"));EditorUtility.SetDirty(palette[6]);content.TerrainMaterial=terrain;EditorUtility.SetDirty(terrain);
            content.LowPipeline=CreatePipeline("M0Low",false);content.MediumPipeline=CreatePipeline("M0Medium",true);
            WorldPresentationBuilder.Build(content);palette[0].shader=Shader.Find("VectorLogistics/Industry");EditorUtility.SetDirty(palette[0]);
            const string weatherPath=Root+"/Art/Materials/WeatherParticles.mat";
            var weatherShader=Shader.Find("VectorLogistics/WeatherParticles");
            if(weatherShader==null)throw new InvalidOperationException("Weather particle shader is missing");
            var weatherMaterial=AssetDatabase.LoadAssetAtPath<Material>(weatherPath);
            if(weatherMaterial==null){weatherMaterial=new Material(weatherShader);AssetDatabase.CreateAsset(weatherMaterial,weatherPath);}
            weatherMaterial.shader=weatherShader;EditorUtility.SetDirty(weatherMaterial);
            content.WeatherMaterial=weatherMaterial;
            SfxContentBuilder.Populate(content);content.ActionIcons=UiKitBuilder.Build(font);
            content.Controls=ControlsBuilder.Build();
            var quality=new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);var levels=quality.FindProperty("m_QualitySettings");
            if(levels.arraySize!=2)throw new InvalidOperationException("M0 requires exactly Low/Medium quality levels");
            for(int i=0;i<2;i++)
            {var level=levels.GetArrayElementAtIndex(i);level.FindPropertyRelative("name").stringValue=i==0?"Low":"Medium";level.FindPropertyRelative("excludedTargetPlatforms").arraySize=0;level.FindPropertyRelative("customRenderPipeline").objectReferenceValue=i==0?content.LowPipeline:content.MediumPipeline;level.FindPropertyRelative("antiAliasing").intValue=0;level.FindPropertyRelative("vSyncCount").intValue=1;}
            quality.FindProperty("m_CurrentQuality").intValue=0;quality.ApplyModifiedPropertiesWithoutUndo();QualitySettings.SetQualityLevel(0,true);
            GraphicsSettings.defaultRenderPipeline=content.LowPipeline;QualitySettings.renderPipeline=content.LowPipeline;
            content.TestConfig=AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"/Content/Config/m0-test-v2.json");content.EnduranceConfig=AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"/Content/Config/m0-endurance-v2.json");content.Russian=AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"/Content/Localization/ru.json");content.English=AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"/Content/Localization/en.json");EditorUtility.SetDirty(content);
            var scenes=new List<EditorBuildSettingsScene>{StartupSplashBuilder.Build(content)};
            foreach(string sceneName in new[]{"Bootstrap","M0Game","M0Benchmark"})
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);var bootstrap=new GameObject("Vector Logistics",typeof(GameBootstrap));bootstrap.GetComponent<GameBootstrap>().Content=content;
                string scenePath=Root+"/Scenes/"+sceneName+".unity";if(!EditorSceneManager.SaveScene(scene,scenePath))throw new IOException("Scene save failed");scenes.Add(new EditorBuildSettingsScene(scenePath,true));
            }
            EditorBuildSettings.scenes=scenes.ToArray();PlayerSettings.companyName="Vector Logistics";PlayerSettings.productName="Vector Logistics";PlayerSettings.defaultScreenWidth=1280;PlayerSettings.defaultScreenHeight=720;PlayerSettings.runInBackground=true;PlayerSettings.resizableWindow=true;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            PlayerSettings.enableFrameTimingStats=true;
            foreach(var target in new[]{BuildTarget.StandaloneWindows64,BuildTarget.StandaloneLinux64}){PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{target==BuildTarget.StandaloneWindows64?GraphicsDeviceType.Direct3D11:GraphicsDeviceType.OpenGLCore});}
            AssetDatabase.SaveAssets();WriteAssetRegister(content);EvidenceBuilder.Export();ArtReportBuilder.Export(content);AssetRightsValidator.Validate(content);return content;
        }
        private static UniversalRenderPipelineAsset CreatePipeline(string name,bool shadows)
        {
            Directory.CreateDirectory(Root+"/Art/Rendering");string rendererPath=Root+"/Art/Rendering/"+name+"Renderer.asset",path=Root+"/Art/Rendering/"+name+".asset";
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if(renderer!=null && !(renderer is M0RendererData)){AssetDatabase.DeleteAsset(rendererPath);AssetDatabase.DeleteAsset(path);renderer=null;}
            if(renderer==null){renderer=ScriptableObject.CreateInstance<M0RendererData>();AssetDatabase.CreateAsset(renderer,rendererPath);}
            // Rendering Debugger/HDR are outside M0; HDRDebugView targets newer GL
            // than the qualified Debian 10 Mesa 3.3 renderer. Do not instantiate it.
            var safeDebugReference=Shader.Find("Universal Render Pipeline/Simple Lit");
            renderer.debugShaders=new ScriptableRendererData.DebugShaderResources{debugReplacementPS=safeDebugReference,hdrDebugViewPS=safeDebugReference};renderer.SetDirty();EditorUtility.SetDirty(renderer);
            var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if(pipeline==null){pipeline=UniversalRenderPipelineAsset.Create(renderer);AssetDatabase.CreateAsset(pipeline,path);}
            pipeline.supportsHDR=false;pipeline.msaaSampleCount=shadows?2:1;pipeline.renderScale=1;pipeline.shadowDistance=shadows?140:0;pipeline.supportsCameraDepthTexture=false;pipeline.supportsCameraOpaqueTexture=false;
            var settings=new SerializedObject(pipeline);settings.FindProperty("m_MainLightShadowsSupported").boolValue=shadows;settings.FindProperty("m_MainLightShadowmapResolution").intValue=2048;settings.FindProperty("m_AdditionalLightShadowsSupported").boolValue=false;settings.FindProperty("m_AdditionalLightsRenderingMode").intValue=0;settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);return pipeline;
        }
        public static void ValidateContent()
        {
            StartupSplashBuilder.Validate();
            if(Resources.Load<Shader>("Effects/ForestFire")==null)throw new InvalidOperationException("Forest fire shader is missing");
            var presentation=AssetDatabase.LoadAssetAtPath<M0Content>(Root+"/Content/M0Content.asset");
            if(presentation==null||presentation.DayNight==null||presentation.BoundaryMaterial==null||presentation.PerimeterMaterial==null||presentation.PreviewMaterial==null||presentation.ApplicationIcon==null||presentation.WeatherMaterial==null)throw new InvalidOperationException("Incomplete world presentation assets");
            if(PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown,IconKind.Any).Length==0)throw new InvalidOperationException("Default app icon is missing");
            foreach(var target in new[]{UnityEditor.Build.NamedBuildTarget.Unknown,UnityEditor.Build.NamedBuildTarget.Standalone})
            {
                var icons=PlayerSettings.GetIcons(target,IconKind.Any);var sizes=PlayerSettings.GetIconSizes(target,IconKind.Any);
                if(icons.Length==0||icons.Any(x=>x==null)||sizes.Length>0&&icons.Length!=sizes.Length)throw new InvalidOperationException("Incomplete desktop icon slots: "+target.TargetName);
            }
            var catalog=SystemJson.ParseStrings(File.ReadAllText(Root+"/Content/Localization/ru.json"));var keys=new HashSet<string>();
            var english=SystemJson.ParseStrings(File.ReadAllText(Root+"/Content/Localization/en.json"));if(!catalog.Keys.OrderBy(x=>x).SequenceEqual(english.Keys.OrderBy(x=>x)))throw new InvalidOperationException("RU/EN keys differ");
            foreach(string file in Directory.GetFiles(Root+"/Runtime","*.cs",SearchOption.AllDirectories))
                foreach(Match match in Regex.Matches(File.ReadAllText(file),"L\\.Text\\(\"([^\"]+)\""))if(!match.Groups[1].Value.EndsWith(".",StringComparison.Ordinal))keys.Add(match.Groups[1].Value);
            foreach(Reason value in Enum.GetValues(typeof(Reason)))keys.Add("reason."+value);
            foreach(BuildingKind value in Enum.GetValues(typeof(BuildingKind)))keys.Add("building."+value);
            foreach(Resource value in Enum.GetValues(typeof(Resource)))keys.Add("resource."+value);
            foreach(Origin value in Enum.GetValues(typeof(Origin)))keys.Add("origin."+value);
            foreach(VehicleStatus value in Enum.GetValues(typeof(VehicleStatus)))keys.Add("vehicleStatus."+value);
            foreach(WorkerTask value in Enum.GetValues(typeof(WorkerTask)))keys.Add("task."+value);
            string[] missing=keys.Where(x=>!catalog.ContainsKey(x)).ToArray();if(missing.Length>0)throw new InvalidOperationException("Missing keys: "+string.Join(", ",missing));
            foreach(string id in new[]{"m0-test-v1","m0-test-v2","m0-endurance-v1","m0-endurance-v2"})
            {var config=StrictJson.Decode<GameConfig>(File.ReadAllBytes(Root+"/Content/Config/"+id+".json"));config.Validate();if(CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config))!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get(id))))throw new InvalidOperationException("Preset changed: "+id);}
            foreach(uint seed in ScenarioCommands.Seeds){var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),seed);InvariantChecker.Validate(sim.Config,sim.Capture().State,true);}
            Directory.CreateDirectory("out/M0/evidence/content");File.WriteAllText("out/M0/evidence/content/localization-validation.json",SystemJson.Write(new{catalogCount=catalog.Count,requiredKeyCount=keys.Count,missing,scriptScan="literal key calls plus dynamic enum families",font="Inter 4.1; additional visual layout/glyph checks required"}));
            File.WriteAllText("out/M0/evidence/content/config-hashes.json",SystemJson.Write(new[]{"m0-test-v1","m0-test-v2","m0-endurance-v1","m0-endurance-v2"}.Select(id=>new{id,logicalConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get(id))),fileSha256=HashFile(Root+"/Content/Config/"+id+".json")})));
        }
        public static string HashFile(string path){using(var sha=SHA256.Create())using(var file=File.OpenRead(path))return CanonicalStateWriter.Hex(sha.ComputeHash(file));}
        private static void WriteAssetRegister(M0Content content)
        {
            Directory.CreateDirectory("licenses");var paths=AssetDatabase.GetDependencies(Root+"/Content/M0Content.asset",true).Concat(Directory.GetFiles(Root+"/UI/AppIcon","*.png")).Concat(StartupSplashBuilder.AssetPaths).Select(x=>x.Replace('\\','/')).Distinct(StringComparer.Ordinal).Where(x=>x.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(x)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var music=AssetRightsValidator.ReadMusicRegister();
            var musicFiles=music["assets"].ToDictionary(row=>(string)row["path"],StringComparer.Ordinal);
            var assets=paths.Select(path=>{
                if(musicFiles.TryGetValue(path,out var track))
                {
                    var source=music["sources"][(string)track["source"]];
                    return new{path,sha256=HashFile(path),author=(string)source["artist"],source=(string)source["page"],
                        license=(string)source["license"],termsUrl=(string)source["terms"],
                        rightsSnapshotReference=AssetRightsValidator.MusicRegister,acquisitionDate=(string)music["checkedOn"],
                        generatorPlan="not applicable",generationDate="not recorded",prompt="not applicable",
                        ownerVisualReview="not applicable",ownerAudioReview="owner-supplied; in-game listening pending",
                        distributionState=(string)source["distribution"]};
                }
                if(path.StartsWith("Assets/sounds/",StringComparison.Ordinal))
                    return new{path,sha256=HashFile(path),author="ElevenLabs SFX v3; supplied by project owner",
                        source="licenses/GAMEPLAY_SFX.json",
                        license="Owner-requested integration; verify plan and historical terms before public distribution",
                        termsUrl="https://elevenlabs.io/creative-terms",rightsSnapshotReference="licenses/GAMEPLAY_SFX.json",
                        acquisitionDate="2026-11-27",generatorPlan="not documented",generationDate="not documented",
                        prompt="docs/GAMEPLAY_SFX_TECH_SPEC.md; generated takes supplied by owner",
                        ownerVisualReview="not applicable",ownerAudioReview="in-game listening pending",
                        distributionState="internal review build"};
                if(path==StartupSplashBuilder.StudioPath)
                    return new{path=path,sha256=HashFile(path),author="ImageGen; variant 09 selected by project owner",
                        source="docs/art/concepts/leocallidus-games-logo-20261127/09-cut-metal.png; OpenVector 0.1.7",license="Owner-approved project use",
                        termsUrl="https://github.com/Microck/openvector/blob/main/LICENSE",rightsSnapshotReference="licenses/startup-splash-originals.md",acquisitionDate="2026-11-27",generatorPlan="built-in ImageGen",
                        generationDate="2026-11-27",prompt="docs/art/concepts/leocallidus-games-logo-20261127/prompts.json; 09-cut-metal",
                        ownerVisualReview="variant approved by owner; in-game appearance subject to review",ownerAudioReview="not applicable",distributionState="internal review build"};
                if(StartupSplashBuilder.AssetPaths.Contains(path))
                {
                    bool owner=path==StartupSplashBuilder.JinglePath;
                    bool audio=path==StartupSplashBuilder.JinglePath;
                    return new{path,sha256=HashFile(path),author=owner?"Owner-supplied asset; original author not documented":"Vector Logistics project; original authored work",
                        source=owner?"Owner supplied local source for startup on 2026-11-04":"art-source/app-icon/icon.json; AppIconBuilder.cs; StartupArtwork.shader",
                        license=owner?"Owner-authorized internal project use; public distribution terms not supplied":"Original project work",
                        termsUrl="not supplied",rightsSnapshotReference="licenses/startup-splash-originals.md",acquisitionDate="2026-11-04",
                        generatorPlan=owner?"not documented":"native authoring",generationDate=owner?"not documented":"2026-11-04",
                        prompt="docs/art/concepts/07-startup-splash-v2.prompt.txt; reference concept",
                        ownerVisualReview=audio?"not applicable":"approved composition; Player review pending",
                        ownerAudioReview=audio?"owner selected supplied jingle 2026-11-04":"not applicable",distributionState="internal review build"};
                }
                if(path.EndsWith("/WeatherParticles.mat",StringComparison.Ordinal)||path.EndsWith("/WeatherParticles.shader",StringComparison.Ordinal))
                    return new{path,sha256=HashFile(path),author="Vector Logistics project; original procedural work",
                        source="WorldWeather.cs; WeatherParticles.shader; ContentBuilder.cs",license="Original project work",
                        termsUrl="not applicable",rightsSnapshotReference="licenses/weather-originals.md",acquisitionDate="2026-11-04",
                        generatorPlan="native authoring",generationDate="2026-11-04",
                        prompt="docs/art/concepts/08-weather-particles.prompt.txt; reference only",
                        ownerVisualReview="approved scope; engineering verification",ownerAudioReview="not applicable",distributionState="internal review build"};
                bool animation=path.Contains("ActivityMist")||path.Contains("VisualFoliage")||new[]{"Worker","Truck","RecruitmentBus","ConstructionMachine","OreMine","Steelworks","Tree","Grass","DryGrass","Clover","Fern","Flowers","Reeds","Shrub"}.Any(name=>path.Contains("/"+name+"_LOD")||path.EndsWith("/"+name+".prefab",StringComparison.Ordinal));
                bool presentation=path.Contains("/Presentation/")||path.Contains("/AppIcon/")||path.EndsWith("WorldOverlay.shader")||path.EndsWith("BuildingSilhouette.shader")||path.EndsWith("VisualIndustry.shader");bool font=path.Contains("/Fonts/")||path.Contains("/Resources/Inter"),shader=path.Contains("/Shaders/"),cue=path.Contains("/Audio/Review/");bool detail=path.Contains("/Art/Prefabs/")||path.Contains("_LOD")||path.EndsWith("VisualFoliage.mat")||path.EndsWith("ground-grain.png")||path.Contains("/Runtime/Views/Visual");
                return new{path,sha256=HashFile(path),author=font?"The Inter Project Authors":shader?"Unity Technologies / TextMeshPro":"Vector Logistics project; original authored procedural work",
                    source=animation?"art-source/detail-pass/generate.py (Blender MCP); DetailArtImporter.cs; WorldObjectAnimation.cs; WorldActivityEffect.cs; original shaders":presentation?"art-source/app-icon/icon.json; AppIconBuilder.cs; WorldPresentationBuilder.cs; original authored shaders":font?"https://github.com/rsms/inter/releases/tag/v4.1":shader?"TextMeshPro essential resources":"art-source/detail-pass/generate.py (Blender MCP); DetailArtImporter.cs; M0ArtBuilder.cs; authored project sources",
                    license=font?"OFL-1.1":shader?"Unity Companion License":"Original project work; no external generation service",
                    termsUrl=font?"https://openfontlicense.org/open-font-license-official-text/":shader?"https://unity.com/legal/licenses/unity-companion-license":"not applicable",
                    rightsSnapshotReference=animation?"licenses/animation-originals.md":presentation?"licenses/world-presentation-originals.md":font?"licenses/Inter-OFL.txt":detail?"licenses/detail-pass-originals.md":"licenses/M0_NOTICES.md",
                    acquisitionDate=presentation||animation?"2026-11-04":font?"2026-11-01":detail?"2026-11-03":"2026-11-02",generatorPlan="none; local native authoring",generationDate=presentation||animation?"2026-11-04":detail?"2026-11-03":"2026-11-02",
                    prompt="not applicable; native geometry/synthesis/code",ownerVisualReview=cue?"not applicable":"pending",
                    ownerAudioReview=cue?"approved by owner 2026-11-01":"not applicable",distributionState="internal review build"};
            });
            File.WriteAllText("licenses/M0_ASSETS.json",SystemJson.Write(new{schemaVersion=1,newPaidCost=0,status="engineering review register; owner acceptance pending",assets}));
        }
    }
}
