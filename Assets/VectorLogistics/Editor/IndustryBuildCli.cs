using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Editor
{
    public static class IndustryBuildCli
    {
        public const string BuildId = "m3.20261125.17-industry-load";

        public static void Validate()
        {
            try
            {
                ContentBuilder.ValidateContent();
                WriteDefinitions();
                AssetDatabase.Refresh();
                Debug.Log("M3_VALIDATE_SUCCEEDED");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void Windows() => TownBuildCli.Build(BuildTarget.StandaloneWindows64, "windows", "VectorLogistics.exe", GraphicsDeviceType.Direct3D11, true);
        public static void Linux() => TownBuildCli.Build(BuildTarget.StandaloneLinux64, "linux", "VectorLogistics.x86_64", GraphicsDeviceType.OpenGLCore, true);

        internal static void WriteDefinitions(bool events=false,bool rival=false)
        {
            var difficulties = Enum.GetValues(typeof(IndustryDifficulty)).Cast<IndustryDifficulty>();
            var presets = events ? difficulties.Select(d => EventRules.Config(d))
                .Append(PresetCatalog.Get(EventRules.LoadPreset)).Append(PresetCatalog.Get(EventRules.ControlPreset))
                .Append(PresetCatalog.Get(EventRules.MarketPreset)) :
                difficulties.Select(IndustryRules.Config).Append(IndustryRules.LoadConfig());
            int format = rival ? SaveValidator.RivalFormatVersion : events ? SaveValidator.EventFormatVersion : SaveValidator.IndustryFormatVersion;
            int stateSchema = events ? EventRules.StateSchema : 4;
            string version = events ? EventRules.Version : IndustryRules.Version;
            string series = rival ? "M5" : events ? "M4" : "M3";
            foreach (var config in presets)
            {
                config.Validate();
                string path = ContentBuilder.Root + "/Content/Config/" + config.PresetId + ".json";
                File.WriteAllText(path, StrictJson.Pretty(config));
            }

            const string root = "docs/schemas";
            Directory.CreateDirectory(root);
            var definitions = new Dictionary<string, object>();
            var types = new HashSet<Type>();
            EvidenceBuilder.Shape(typeof(SnapshotDto), definitions, types, "", true,rival);
            string replayType = rival ? nameof(RivalReplay) : nameof(ReplayDto);
            EvidenceBuilder.Shape(rival?typeof(RivalReplay):typeof(ReplayDto), definitions, types, "", true,rival);
            var defs = JObject.FromObject(definitions);
            Set("SnapshotDto", "SchemaVersion", format);
            Set(replayType, "SchemaVersion", rival ? RivalReplay.CurrentSchema : events ? 3 : 2);
            foreach (string type in new[] { "GameState", "GameConfig" })
            {
                Set(type, "SchemaVersion", stateSchema);
                Set(type, "RulesVersion", version);
                if(events) Require(type, "Events");
                Set(type, "GeneratorVersion", 4);
                Require(type, "Industry");
                Require(type, "Town");
            }
            Require("GameState", "Freight");
            if(rival)
            {
                Require("SnapshotDto",nameof(SnapshotDto.Rival));
                Set(nameof(RivalSnapshot),nameof(RivalSnapshot.SessionSchema),RivalSnapshot.CurrentSchema);
                Set(nameof(RivalSnapshot),nameof(RivalSnapshot.Strategy),RivalSnapshot.CurrentStrategy);
                Set(nameof(RivalReplay),nameof(RivalReplay.SessionSchema),RivalSnapshot.CurrentSchema);
                Set(nameof(RivalReplay),nameof(RivalReplay.Strategy),RivalSnapshot.CurrentStrategy);
            }
            else Require("ReplayDto", "Industry");
            foreach (var definition in defs.Properties())
                if (definition.Value["properties"] is JObject properties)
                    foreach (var field in properties.Properties())
                        if ((string)field.Value["type"] == "array")
                            field.Value["maxItems"] = StrictJson.IndustryLimit(field.Name);
            defs["FreightRoute"]["properties"]["Stops"]["maxItems"] = FreightRules.MaxStops;
            defs["FreightStop"]["properties"]["Operations"]["maxItems"] = FreightRules.MaxOperations;
            defs["GameCommand"]["properties"]["Cells"]["maxItems"] = 511;
            defs["GameState"]["properties"]["Cells"]["minItems"] = IndustryRules.WorldSize * IndustryRules.WorldSize;
            File.WriteAllText(root + "/" + series + "Snapshot.schema.json", Schema("SnapshotDto").ToString());
            File.WriteAllText(root + "/" + series + "Replay.schema.json", Schema(replayType).ToString());
            var fields = types.Where(x => !x.IsPrimitive && !x.IsEnum && x != typeof(string) && !x.IsArray && !x.IsGenericType)
                .OrderBy(x => x.Name).Select(x => new { type = x.Name, fields = CanonicalStateWriter.Fields(x)
                    .Where(f=>rival || x!=typeof(SnapshotDto) || f.Name!=nameof(SnapshotDto.Rival))
                    .Select(f => new { name = f.Name, type = f.FieldType.ToString(), extension = CanonicalStateWriter.IsExtension(f) }) });
            File.WriteAllText(root + "/canonical-fields-" + series.ToLowerInvariant() + "-v" + stateSchema + ".json", SystemJson.Write(new {
                encoding = "VLM0HASH1; declaration order, fixed width little endian; absent extensions omitted",
                rules = version, generator = 4, stateSchema, saveFormat = format, types = fields
            }));

            void Set(string type, string field, JToken value) => defs[type]["properties"][field]["const"] = value;
            void Require(string type, string field)
            {
                var required = (JArray)defs[type]["required"];
                if (!required.Any(x => (string)x == field)) required.Add(field);
            }
            JObject Schema(string name) => new JObject {
                ["$schema"] = "https://json-schema.org/draft/2020-12/schema", ["$ref"] = "#/$defs/" + name, ["$defs"] = defs.DeepClone()
            };
        }
    }
}
