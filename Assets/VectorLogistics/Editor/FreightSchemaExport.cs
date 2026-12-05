using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Editor
{
    internal static class FreightSchemaExport
    {
        public static void Write()
        {
            const string root = "docs/schemas";
            Directory.CreateDirectory(root);
            var definitions = new Dictionary<string, object>();
            var types = new HashSet<Type>();
            EvidenceBuilder.Shape(typeof(SnapshotDto), definitions, types, "", true);
            var defs = JObject.FromObject(definitions);
            defs["SnapshotDto"]["properties"]["SchemaVersion"]["const"] = 5;
            foreach (string type in new[] { "GameState", "GameConfig" })
            {
                defs[type]["properties"]["SchemaVersion"]["const"] = 2;
                defs[type]["properties"]["RulesVersion"]["const"] = FreightRules.Version;
                defs[type]["properties"]["GeneratorVersion"]["const"] = 3;
            }
            defs["FreightRoute"]["properties"]["Stops"]["maxItems"] = FreightRules.MaxStops;
            defs["FreightStop"]["properties"]["Operations"]["maxItems"] = FreightRules.MaxOperations;
            var schema = new JObject { ["$schema"] = "https://json-schema.org/draft/2020-12/schema", ["$ref"] = "#/$defs/SnapshotDto", ["$defs"] = defs };
            File.WriteAllText(root + "/M1Snapshot.schema.json", schema.ToString());
            var fields = types.Where(x => !x.IsPrimitive && !x.IsEnum && x != typeof(string) && !x.IsArray && !x.IsGenericType)
                .OrderBy(x => x.Name).Select(x => new { type = x.Name, fields = CanonicalStateWriter.Fields(x)
                    .Select(f => new { name = f.Name, type = f.FieldType.ToString(), extension = CanonicalStateWriter.IsExtension(f) }) });
            File.WriteAllText(root + "/canonical-fields-m1-v2.json", SystemJson.Write(new
            {
                encoding = "VLM0HASH1; declaration order, fixed width little endian; extension omitted when absent in M0",
                rules = FreightRules.Version, stateSchema = 2, saveFormat = 5, types = fields
            }));
        }
    }
}
