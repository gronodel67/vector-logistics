using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Editor
{
    public static class AssetRightsValidator
    {
        internal const string MusicRegister="licenses/GAMEPLAY_MUSIC.json";
        internal const string MusicResources=ContentBuilder.Root+"/Resources/M6Audio";

        public static int Validate(M0Content content,bool publicRelease=false)
        {
            var bank=JObject.Parse(File.ReadAllText(SfxContentBuilder.Register))["assets"];
            var effects=bank.ToDictionary(x=>(string)x["path"],x=>(string)x["sha256"],StringComparer.Ordinal);
            foreach(var pair in effects)
                if(!File.Exists(pair.Key)||ContentBuilder.HashFile(pair.Key)!=pair.Value)
                    throw new InvalidOperationException("SFX hash mismatch: "+pair.Key);
            var gameplay=Enum.GetValues(typeof(SfxId)).Cast<SfxId>()
                .Where(id=>id!=SfxId.None&&!SfxClipSet.LibraryOnly(id)).ToHashSet();
            if(content.ReviewAudio.Length!=7||!content.AudioApproved||content.GameplaySfx.Length!=gameplay.Count||
                !gameplay.SetEquals(content.GameplaySfx.Select(x=>x.Id)))
                throw new InvalidOperationException("Incomplete gameplay audio catalog");
            var music=ReadMusicRegister();
            var entries=music["assets"].ToDictionary(row=>(string)row["path"],StringComparer.Ordinal);
            var disk=Directory.GetFiles("Assets/music","*.ogg").Concat(Directory.GetFiles(MusicResources,"*.ogg"))
                .Select(path=>path.Replace('\\','/')).ToHashSet(StringComparer.Ordinal);
            if(!disk.SetEquals(entries.Keys))
                throw new InvalidOperationException("Music register does not match the project files.");
            var score=new[]{MusicResources+"/Menu.ogg",SfxContentBuilder.MusicPath,
                MusicResources+"/Tension.ogg",MusicResources+"/Critical.ogg",MusicResources+"/Result.ogg"};
            if(!entries.Values.Where(row=>(bool)row["active"]).Select(row=>(string)row["path"]).ToHashSet(StringComparer.Ordinal)
                .SetEquals(score)||AssetDatabase.GetAssetPath(content.ReviewAudio[6])!=SfxContentBuilder.MusicPath)
                throw new InvalidOperationException("Music register does not match the gameplay score.");
            foreach(var entry in entries)
            {
                var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(entry.Key);
                if(clip==null||clip.length<=0||clip.channels!=2||clip.frequency!=48000||
                    clip.loadType!=AudioClipLoadType.Streaming||ContentBuilder.HashFile(entry.Key)!=(string)entry.Value["sha256"])
                    throw new InvalidOperationException("Unverified music: "+entry.Key);
            }
            var pending=score.Select(path=>(string)entries[path]["source"]).Distinct()
                .Where(id=>(bool?)music["sources"][id]["publicReleaseCleared"]!=true).ToArray();
            if(publicRelease&&pending.Length!=0)
                throw new InvalidOperationException("Desktop distribution permission needed for music: "+string.Join(", ",pending));
            var audioPaths=content.GameplaySfx.SelectMany(x=>x.Clips).Select(AssetDatabase.GetAssetPath)
                .Append(StartupSplashBuilder.JinglePath).Distinct(StringComparer.Ordinal).ToArray();
            foreach(string path in audioPaths)
                if(!effects.ContainsKey(path))throw new InvalidOperationException("Unregistered gameplay SFX: "+path);
            Directory.CreateDirectory("out/M0/evidence/content");
            File.WriteAllText("out/M0/evidence/content/asset-validation.json",SystemJson.Write(new{
                includedAudio=audioPaths.Concat(score),hashAllowlistMatched=true,libraryClips=effects.Count,
                musicFiles=entries.Count,musicReleasePending=pending,sfxCommercialTermsConfirmed=false,
                musicRightsDocumentsComplete=pending.Length==0,ownerVisualAcceptance="pending"}));
            return entries.Count;
        }

        internal static JObject ReadMusicRegister()=>JObject.Parse(File.ReadAllText(MusicRegister));
    }
}
