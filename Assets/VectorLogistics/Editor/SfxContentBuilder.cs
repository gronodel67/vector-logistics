using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    public static class SfxContentBuilder
    {
        internal const string Register = "licenses/GAMEPLAY_SFX.json";
        internal const string ContentPath = ContentBuilder.Root + "/Content/M0Content.asset";
        internal const string MusicPath = "Assets/music/mus_work_01.ogg";

        public static void Install()
        {
            var content = AssetDatabase.LoadAssetAtPath<M0Content>(ContentPath);
            Populate(content);
            var startup = EditorSceneManager.OpenScene(StartupSplashBuilder.ScenePath);
            var splash = UnityEngine.Object.FindFirstObjectByType<StartupSplash>();
            splash.Jingle = AssetDatabase.LoadAssetAtPath<AudioClip>(StartupSplashBuilder.JinglePath);
            splash.Mixer = content.Mixer;
            EditorSceneManager.MarkSceneDirty(startup);
            if (!EditorSceneManager.SaveScene(startup)) throw new IOException("Cannot update startup audio.");
            AssetRightsValidator.Validate(content);
            Debug.Log("GAMEPLAY_SFX_VALIDATED " + content.GameplaySfx.Length);
        }

        internal static void Populate(M0Content content)
        {
            if (content == null) throw new InvalidOperationException("Missing M0Content.");
            var rows = JArray.Parse(JObject.Parse(File.ReadAllText(Register))["assets"].ToString());
            var expected = Enum.GetValues(typeof(SfxId)).Cast<SfxId>().Where(x => x != SfxId.None).ToArray();
            var groups = rows.GroupBy(x => (string)x["id"]).ToDictionary(x => x.Key, x => x.ToArray());
            if (rows.Count != 171 + expected.Sum(SfxClipSet.WildlifeTakeCount) || groups.Count != expected.Length)
                throw new InvalidOperationException("Incomplete SFX bank.");

            var bank = expected.Select(id =>
            {
                var takes = groups[id.ToString()].OrderBy(x => (string)x["path"], StringComparer.Ordinal).ToArray();
                int wildlifeTakes = SfxClipSet.WildlifeTakeCount(id);
                if (wildlifeTakes > 0 && takes.Length != wildlifeTakes)
                    throw new InvalidOperationException("Unexpected wildlife take count: " + id);
                var clips = takes.Select(take =>
                {
                    var path = (string)take["path"];
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip == null) throw new InvalidOperationException("Missing SFX: " + path);
                    if (wildlifeTakes > 0 && (clip.channels != 1 || clip.frequency != 48000 || clip.length <= 0))
                        throw new InvalidOperationException("Invalid wildlife audio import: " + path);
                    return clip;
                }).ToArray();
                return SfxClipSet.Describe(id, clips);
            }).Where(entry => !SfxClipSet.LibraryOnly(entry.Id)).ToArray();

            var aliases = new[]{SfxId.ui_select,SfxId.ui_queue,SfxId.ui_denied,SfxId.build_complete,
                SfxId.industry_start,SfxId.trade_complete};
            var music = AssetDatabase.LoadAssetAtPath<AudioClip>(MusicPath);
            if (music == null) throw new InvalidOperationException("Missing work score.");
            content.ReviewAudio = aliases.Select(id => bank.Single(entry => entry.Id == id).Clips[0]).Append(music).ToArray();
            content.GameplaySfx = bank;
            content.AudioApproved = true;
            content.Mixer = AudioMixerBuilder.Build();
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssets();
        }
    }
}
