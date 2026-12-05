using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Editor
{
    public static class EvidenceBuilder
    {
        public static void Export()
        {
            string root="docs/schemas";Directory.CreateDirectory(root);var types=new HashSet<Type>();
            foreach(var type in new[]{typeof(SnapshotDto),typeof(GameConfig),typeof(ReplayDto)})
            {
                var definitions=new Dictionary<string,object>();var schema=Shape(type,definitions,types);var doc=new Dictionary<string,object>{{"$schema","https://json-schema.org/draft/2020-12/schema"},{"$ref","#/$defs/"+type.Name},{"$defs",definitions}};
                File.WriteAllText(root+"/"+type.Name+".schema.json",SystemJson.Write(doc).Replace("\r\n","\n"));
            }
            File.WriteAllText(root+"/canonical-fields-v4.json",SystemJson.Write(types.Where(x=>!x.IsPrimitive&&!x.IsEnum&&x!=typeof(string)&&!x.IsArray&&!x.IsGenericType).OrderBy(x=>x.Name).Select(x=>new{type=x.Name,fields=CanonicalStateWriter.Fields(x).Where(f=>!CanonicalStateWriter.IsExtension(f)).Select(f=>new{name=f.Name,type=f.FieldType.ToString()})})));
            string content=ContentBuilder.Root+"/Content";Directory.CreateDirectory(content+"/Schema");Directory.CreateDirectory(ContentBuilder.Root+"/Tests/Fixtures");
            File.Copy(root+"/SnapshotDto.schema.json",content+"/Schema/m0-save-v4.schema.json",true);File.Copy(root+"/GameConfig.schema.json",content+"/Config/m0-config.schema.json",true);
            var simulation=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(simulation.CurrentTick<129)simulation.Step();
            var dto=new SnapshotDto{Config=simulation.Config,State=simulation.Capture().State,LogicalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash())};
            File.WriteAllText(ContentBuilder.Root+"/Tests/Fixtures/valid-state-v4.json",StrictJson.Pretty(dto));
            byte[] fixture=SaveValidator.Envelope(dto);SaveValidator.Validate(fixture,simulation.Config);File.WriteAllBytes(root+"/valid-arrival-v4.vlsave",fixture);
            File.WriteAllText(root+"/golden-v4.json",SystemJson.Write(new{encoding="VLM0HASH1; logical state encoding unchanged from canonical-fields-v1; host DTO shape in canonical-fields-v4",arrivalTick=129,logicalHash=dto.LogicalHash,envelopeSha256=ContentBuilder.HashFile(root+"/valid-arrival-v4.vlsave"),scalarFixture=CanonicalStateWriter.Hex(CanonicalStateWriter.Encode(new CellPos(1,-2)))}));
        }
        internal static object Shape(Type type,Dictionary<string,object> definitions,HashSet<Type> types,string propertyName="",bool freight=false,bool rival=false)
        {
            types.Add(type);
            if(type==typeof(string))return new{type="string",maxLength=256};if(type==typeof(bool))return new{type="boolean"};
            if(type.IsEnum){var values=Enum.GetValues(type).Cast<object>().Select(Convert.ToInt32);
                if(!freight){if(type==typeof(BuildingKind))values=values.Where(x=>x<=7);if(type==typeof(CommandKind))values=values.Where(x=>x<=10);if(type==typeof(TransportMode))values=values.Where(x=>x==0);if(type==typeof(Reason))values=values.Where(x=>x<=36);}
                return new Dictionary<string,object>{{"type","integer"},{"enum",values}};}
            if(type.IsPrimitive)return new{type="integer",minimum=type==typeof(ulong)||type==typeof(uint)?0m:type==typeof(int)?int.MinValue:long.MinValue,maximum=type==typeof(ulong)?(decimal)ulong.MaxValue:type==typeof(uint)?uint.MaxValue:type==typeof(int)?int.MaxValue:long.MaxValue};
            if(type.IsArray || type.IsGenericType)return new{type="array",maxItems=StrictJson.Limit(propertyName),items=Shape(type.IsArray?type.GetElementType():type.GetGenericArguments()[0],definitions,types,"",freight,rival)};
            if(!definitions.ContainsKey(type.Name))
            {definitions[type.Name]=null;var fields=CanonicalStateWriter.Fields(type).Where(x=>(freight || !CanonicalStateWriter.IsExtension(x)) &&
                (rival || type!=typeof(SnapshotDto) || x.Name!=nameof(SnapshotDto.Rival))).ToArray();var props=fields.ToDictionary(x=>x.Name,x=>Shape(x.FieldType,definitions,types,x.Name,freight,rival));definitions[type.Name]=new{type="object",additionalProperties=false,required=fields.Where(x=>!CanonicalStateWriter.IsExtension(x)||type==typeof(GameState)).Select(x=>x.Name),properties=props};}
            return new Dictionary<string,object>{{"$ref","#/$defs/"+type.Name}};
        }
    }
}
