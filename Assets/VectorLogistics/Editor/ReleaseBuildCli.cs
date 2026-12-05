using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    public static class ReleaseBuildCli
    {
        public const string BuildId="m6.20261128.forest-fire";
        private const string ContentPath="Assets/VectorLogistics/Content/M0Content.asset";
        private static readonly Regex Argument=new Regex(@"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}(?!\})",RegexOptions.CultureInvariant);

        private static M0Content Content=>AssetDatabase.LoadAssetAtPath<M0Content>(ContentPath);
        public static void Validate()
        {
            try
            {
                ContentBuilder.ValidateContent();
                IndustryBuildCli.WriteDefinitions(true,true);
                ValidateRelease();
                Debug.Log("M6_VALIDATE_SUCCEEDED");
                EditorApplication.Exit(0);
            }
            catch(Exception exception){Debug.LogException(exception);EditorApplication.Exit(1);}
        }

        public static void ExportHighEnvelopes()
        {
            HighDetailSourceExport.Export(Content.WorldShader,"out/M6/art/high-envelopes.json");
            EditorApplication.Exit(0);
        }

        public static void Windows()=>Build(BuildTarget.StandaloneWindows64,"windows","VectorLogistics.exe",GraphicsDeviceType.Direct3D11);
        public static void Linux()=>Build(BuildTarget.StandaloneLinux64,"linux","VectorLogistics.x86_64",GraphicsDeviceType.OpenGLCore);
        public static void MacOS()=>Build(BuildTarget.StandaloneOSX,"macos","VectorLogistics.app",GraphicsDeviceType.Metal);
        public static void Android()=>Build(BuildTarget.Android,"android","VectorLogistics.apk",GraphicsDeviceType.Vulkan);
        public static void IOS()=>Build(BuildTarget.iOS,"ios","xcode",GraphicsDeviceType.Metal);

        private static void Build(BuildTarget target,string platform,string executable,GraphicsDeviceType api)
        {
            try
            {
                bool release=Environment.GetCommandLineArgs().Contains("--m6-release");
                ValidateRelease(release);
                TownBuildCli.Build(target,platform,executable,api,true,true,true,true,release);
            }
            catch(Exception exception){Debug.LogException(exception);EditorApplication.Exit(1);}
        }

        private static JObject ReadDictionary(string path)=>JObject.Parse(File.ReadAllText(path),
            new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});

        internal static void ValidateRelease(bool publicRelease=false)
        {
            var content=Content;
            string root=ContentBuilder.Root+"/Content/Localization/";
            var ru=ReadDictionary(root+"ru.json");
            var en=ReadDictionary(root+"en.json");
            var keys=ru.Properties().Select(p=>p.Name).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            if(!keys.SequenceEqual(en.Properties().Select(p=>p.Name).OrderBy(x=>x,StringComparer.Ordinal)))
                throw new InvalidDataException("RU/EN keys differ");
            var fontCharacters=new HashSet<char>();
            var missingGlyphs=new SortedSet<string>(StringComparer.Ordinal);
            foreach(string key in keys)
            {
                string a=(string)ru[key],b=(string)en[key];
                if(string.IsNullOrWhiteSpace(a)||string.IsNullOrWhiteSpace(b))
                    throw new InvalidDataException("Empty translation: "+key);
                var args=Argument.Matches(a).Cast<Match>().Select(m=>int.Parse(m.Groups[1].Value)).Distinct().OrderBy(x=>x).ToArray();
                var other=Argument.Matches(b).Cast<Match>().Select(m=>int.Parse(m.Groups[1].Value)).Distinct().OrderBy(x=>x);
                if(!args.SequenceEqual(other))throw new InvalidDataException("RU/EN format arguments differ: "+key);
                if(args.Length>0)
                {
                    var sample=new object[args.Last()+1];
                    for(int i=0;i<sample.Length;i++)sample[i]=-1234567890123L-i;
                    string.Format(System.Globalization.CultureInfo.InvariantCulture,a,sample);
                    string.Format(System.Globalization.CultureInfo.InvariantCulture,b,sample);
                }
                foreach(char c in a.Concat(b))
                    if(!char.IsControl(c)&&fontCharacters.Add(c)&&!content.Font.HasCharacter(c,true))
                        missingGlyphs.Add("U+"+((int)c).ToString("X4"));
            }
            if(missingGlyphs.Count!=0)
                throw new InvalidDataException("Missing catalogue glyphs: "+string.Join(", ",missingGlyphs));
            int musicFiles=AssetRightsValidator.Validate(content,publicRelease);
            var art=JObject.Parse(File.ReadAllText("art-source/m6-high/manifest.json"));
            foreach(var record in art["baseModels"].Concat(art["networkModels"]??new JArray()))
            {
                string model=(string)record["model"];
                string path=ContentBuilder.Root+"/Resources/M6High/"+model+".bytes";
                if(AssetDatabase.LoadAssetAtPath<TextAsset>(path)==null || ContentBuilder.HashFile(path)!=(string)record["sha256"])
                    throw new InvalidDataException("High mesh hash mismatch: "+model);
            }
            string motionPath=ContentBuilder.Root+"/Resources/M6High/SecondaryMotion.json";
            var motion=AssetDatabase.LoadAssetAtPath<TextAsset>(motionPath);
            if(motion==null||ContentBuilder.HashFile(motionPath)!=(string)art["motionSha256"])
                throw new InvalidDataException("High secondary motion hash mismatch");
            var tracks=(JArray)JObject.Parse(motion.text)["Tracks"];
            var joints=new HashSet<string>(StringComparer.Ordinal);
            foreach(var track in tracks)
            {
                string joint=(string)track["Joint"];
                var degrees=track["Degrees"].Values<float>().ToArray();
                if(string.IsNullOrWhiteSpace(joint)||!joints.Add(joint)||degrees.Length<2||
                    degrees.Any(value=>float.IsNaN(value)||float.IsInfinity(value))||
                    degrees[0]!=degrees[degrees.Length-1])
                    throw new InvalidDataException("Invalid looping High motion: "+joint);
            }
            if(!joints.SetEquals(new[]{"Torso","Head","LeftForearm","RightForearm","Boom","Stick","Bucket"}))
                throw new InvalidDataException("High secondary motion mapping incomplete");
            Directory.CreateDirectory("out/M6/validation");
            File.WriteAllText("out/M6/validation/content.json",SystemJson.Write(new
            {
                passed=true,localizedKeys=keys.Length,glyphs=fontCharacters.Count,audio=musicFiles,
                highModels=art["baseModels"].Count()+(art["networkModels"]?.Count()??0),motionTracks=tracks.Count
            }));
        }

        public static string LaunchInstructions(string build,string executable)=>
            "Vector Logistics / Вектор Логистики\n"+build+"\n\n"+
            "Распакуйте весь архив и запустите "+executable+". Интернет для игры не нужен.\n"+
            "Extract the full archive and run "+executable+". The game runs offline.\n\n"+
            (build.Contains(".online-staging.") ?
                "Подключение к стенду: Start-Online.cmd (Windows) или bash start-online.sh (Linux).\n"+
                "Connect to the staging server using Start-Online.cmd (Windows) or bash start-online.sh (Linux).\n\n" : "")+
            "Настройки и справка доступны с главного меню. Ошибку можно скопировать через настройки → О программе.\n"+
            "Settings and help are available from the main menu. Copy a report from Settings → About.\n\n"+
            "Windows x64: DirectX 11. Linux x64: OpenGL Core. См. THIRD_PARTY_NOTICES.\n"+
            "Перед сменой сборки закройте игру и скопируйте пользовательскую папку VectorLogistics/Saves.\n"+
            "Before switching builds, exit the game and back up your VectorLogistics/Saves profile folder.\n\n"+
            "Приёмка Windows 10, нативного Debian 10 и минимальных конфигураций остаётся открытой.\n"+
            "Windows 10, native Debian 10 and minimum-spec qualification is pending.\n"+
            "В крупных сетях возможны низкий FPS и задержки движения. См. отчёт приёмки M6.\n"+
            "Large networks can show low frame rates and delayed vehicle movement. See the M6 acceptance report.\n";
    }
}
