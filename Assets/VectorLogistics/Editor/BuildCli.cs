using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Editor
{
    public static class BuildCli
    {
        private static string SourceHash(string folder){return CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(Directory.GetFiles(folder,"*.cs",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal).Select(x=>x.Replace('\\','/')+":"+ContentBuilder.HashFile(x)).ToArray()));}
        public static void BuildWindows(){Build(BuildTarget.StandaloneWindows64,"windows","VectorLogistics.exe",GraphicsDeviceType.Direct3D11);}
        public static void BuildLinux(){Build(BuildTarget.StandaloneLinux64,"linux","VectorLogistics.x86_64",GraphicsDeviceType.OpenGLCore);}
        private static void Build(BuildTarget target,string folder,string executable,GraphicsDeviceType api)
        {
            try
            {
                if(Application.unityVersion!="2022.3.62f3")throw new InvalidOperationException("Pinned Unity 2022.3.62f3 is required");
                if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,target))throw new InvalidOperationException("Required free Unity build module not installed: "+target);
                var content=ContentBuilder.CreateM0Content();ContentBuilder.ValidateContent();
                PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{api});
                string targetRoot=Path.GetFullPath(Path.Combine("out/M0",folder));Directory.CreateDirectory(targetRoot);string finalOutput=Path.Combine(targetRoot,"player");
                string output=Path.Combine(targetRoot,"staging-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(output);
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray(),locationPathName=Path.Combine(output,executable),target=target,options=BuildOptions.StrictMode,extraScriptingDefines=new[]{"VL_INTERNAL_BUILD"}});
                if(report.summary.result!=BuildResult.Succeeded || report.summary.totalErrors>0)throw new InvalidOperationException("Build failed: "+report.summary.result);
                string[] sourcePaths=Directory.GetFiles(ContentBuilder.Root,"*.cs",SearchOption.AllDirectories).Concat(Directory.GetFiles(ContentBuilder.Root,"*.asmdef",SearchOption.AllDirectories)).Concat(Directory.GetFiles(ContentBuilder.Root+"/Runtime","*.shader",SearchOption.AllDirectories)).Concat(Directory.GetFiles(ContentBuilder.Root+"/Content","*.json",SearchOption.AllDirectories)).Concat(Directory.GetFiles(ContentBuilder.Root+"/Audio/Review","*.wav")).Concat(Directory.GetFiles(ContentBuilder.Root+"/UI/Shaders","*",SearchOption.AllDirectories).Where(x=>!x.EndsWith(".meta",StringComparison.Ordinal))).Concat(Directory.GetFiles("licenses","*")).Concat(Directory.GetFiles("Packages","*.json")).Concat(Directory.GetFiles("ProjectSettings","*.asset").Where(x=>!x.EndsWith("EditorUserBuildSettings.asset",StringComparison.Ordinal))).Concat(new[]{"ProjectSettings/ProjectVersion.txt","tests/CoreHarness/Program.cs","tests/CoreHarness/CoreHarness.csproj",ContentBuilder.Root+"/UI/Fonts/Inter-Regular.ttf","Assets/music/mus_work_01.ogg"}).Concat(Directory.GetFiles("scripts","*")).Concat(Directory.GetFiles(ContentBuilder.Root+"/Art/DetailModels","*.json")).Concat(Directory.GetFiles("art-source/detail-pass","*.py")).Concat(Directory.GetFiles("art-source/app-icon","*")).Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                var manifest=new{buildId=content.BuildId,sourceTreeHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(sourcePaths.Select(x=>x.Replace('\\','/')+":"+ContentBuilder.HashFile(x)).ToArray())),simulationSourceHash=SourceHash("Assets/VectorLogistics/Core"),infrastructureSourceHash=SourceHash("Assets/VectorLogistics/Infrastructure"),presentationSourceHash=SourceHash("Assets/VectorLogistics/Runtime"),unityVersion=Application.unityVersion,unityRevision="96770f904ca7",backend="Mono",host=SystemInfo.operatingSystem,buildTarget=target.ToString(),graphicsApis=new[]{api.ToString()},packageLockSha256=ContentBuilder.HashFile("Packages/packages-lock.json"),rulesVersion="m0.1",generatorVersion=3,schemaVersion=4,calendarVersion=1,readableSaveVersions=new[]{3,4},presetId="m0-test-v2",configHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get("m0-test-v2"))),pipeline="URP 14.0.12",pipelineSettings=new{hdr=false,renderScale=1,lowMsaa=1,mediumMsaa=2,vSync=1,lowShadows=false,mediumHardShadows=true,shadowDistance=140,defaultFrameLimit=60,frameLimitAppliesWithVSyncOff=true},approvedAssetIds=content.ReviewAudio.Select(UnityEditor.AssetDatabase.GetAssetPath).ToArray(),sourceFingerprintScope="authored code/data/config/tooling/rights and source font/music/cues; generated meshes/scenes/atlases are pinned through the asset register",assetRegisterSha256=ContentBuilder.HashFile("licenses/M0_ASSETS.json"),checkedPlatforms=new[]{"Windows 11 / DX11", "Debian 13 WSL / OpenGL llvmpipe", "Debian 10 stock userspace / WSLg XWayland / OpenGL 3.3 llvmpipe"},uncheckedPlatforms=new[]{"Windows 10 / DX11","Debian 10 / X11 / OpenGL","Debian 10 native / XWayland / old physical GPU","Arch / XWayland / OpenGL"},ownerApproval="pending",mode="internal review and qualification"};
                File.WriteAllText(Path.Combine(output,"BuildManifest.json"),SystemJson.Write(manifest));File.WriteAllText(Path.Combine(output,"SourceInputs.json"),SystemJson.Write(sourcePaths.Select(x=>new{path=x.Replace('\\','/'),sha256=ContentBuilder.HashFile(x)})));File.Copy("licenses/M0_ASSETS.json",Path.Combine(output,"M0_ASSETS.json"),true);File.Copy("licenses/Inter-OFL.txt",Path.Combine(output,"Inter-OFL.txt"),true);File.Copy("licenses/M0_NOTICES.md",Path.Combine(output,"M0_NOTICES.md"),true);
                string notices=Path.Combine(output,"THIRD_PARTY_NOTICES");Directory.CreateDirectory(notices);
                foreach(string file in new[]{AssetRightsValidator.MusicRegister,"licenses/GAMEPLAY_MUSIC_NOTICES.md"})
                    File.Copy(file,Path.Combine(notices,Path.GetFileName(file)),true);
                foreach(string package in Directory.GetDirectories("Library/PackageCache"))foreach(string license in Directory.GetFiles(package,"*LICENSE*",SearchOption.TopDirectoryOnly))File.Copy(license,Path.Combine(notices,Path.GetFileName(package)+"-"+Path.GetFileName(license)),true);
                File.WriteAllText(Path.Combine(output,"LAUNCH.txt"),"Vector Logistics M0 internal review.\nWindows: VectorLogistics.exe -force-d3d11\nLinux: ./VectorLogistics.x86_64 -force-glcore\nNo Vulkan requirement. If native graphics startup fails, keep Player.log. Required physical older OS/minimum hardware and owner visual/gameplay reviews remain unverified.\nMusic credits and permissions are in THIRD_PARTY_NOTICES/GAMEPLAY_MUSIC_NOTICES.md.\n");
                File.Copy("Assets/VectorLogistics/UI/AppIcon/vector-logistics-256.png",Path.Combine(output,"VectorLogistics.png"),true);
                if(folder=="linux")File.Copy("art-source/app-icon/create-launcher.sh",Path.Combine(output,"create-launcher.sh"),true);
                if(Directory.Exists(finalOutput))Directory.Move(finalOutput,Path.Combine(targetRoot,"previous-player-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")));
                if(folder=="linux")File.WriteAllText(Path.Combine(output,"launch.sh"),"#!/usr/bin/env sh\nset -eu\ncd \"$(dirname \"$0\")\"\nexec ./VectorLogistics.x86_64 -force-glcore -logFile ./Player.log \"$@\"\n");
                else File.WriteAllText(Path.Combine(output,"launch.cmd"),"@echo off\r\ncd /d \"%~dp0\"\r\nVectorLogistics.exe -force-d3d11 %*\r\n");
                Directory.Move(output,finalOutput);
                Debug.Log("M0_BUILD_SUCCEEDED "+target);EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
    }
}
