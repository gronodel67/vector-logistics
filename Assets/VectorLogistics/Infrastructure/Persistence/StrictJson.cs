using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public static class StrictJson
    {
        private static readonly FieldContract Contract = new FieldContract();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly ConcurrentDictionary<Type, ReadShape> Shapes = new ConcurrentDictionary<Type, ReadShape>();
        public const int MaximumPayload=24*1024*1024;
        public const int MaximumLegacyTokens=2000000,MaximumTownTokens=4000000;
        public const int MaximumIndustryPayload=64*1024*1024,MaximumIndustryTokens=10000000;
        public const int MaximumRivalPayload=2*MaximumIndustryPayload+2*1024*1024;
        public static int PayloadLimit(int version) => version==SaveValidator.RivalFormatVersion?MaximumRivalPayload:
            SaveValidator.IndustrialFormat(version)?MaximumIndustryPayload:MaximumPayload;
        private sealed class FieldContract : DefaultContractResolver
        {
            protected override IList<JsonProperty> CreateProperties(Type type,MemberSerialization serialization)
            {
                return CanonicalStateWriter.Fields(type).Select(field=>{
                    var property=base.CreateProperty(field,MemberSerialization.Fields);
                    bool extension=CanonicalStateWriter.IsExtension(field);
                    property.Required=extension?Required.DisallowNull:Required.Always;
                    if(extension)property.NullValueHandling=NullValueHandling.Ignore;property.Readable=true;property.Writable=true;return property;
                }).ToList();
            }
        }
        private static JsonSerializerSettings Settings {get {return new JsonSerializerSettings{
            ContractResolver=Contract,TypeNameHandling=TypeNameHandling.None,MissingMemberHandling=MissingMemberHandling.Error,
            MetadataPropertyHandling=MetadataPropertyHandling.Ignore,DateParseHandling=DateParseHandling.None,
            MaxDepth=32,Formatting=Formatting.None,CheckAdditionalContent=true,Culture=System.Globalization.CultureInfo.InvariantCulture
        };}}
        public static byte[] Encode<T>(T value)
        {
            using var bytes = new MemoryStream();
            Encode(bytes,value);
            return bytes.ToArray();
        }
        internal static void Encode<T>(Stream bytes,T value)
        {
            using (var text = new StreamWriter(bytes, Utf8, 16384, true))
            using (var writer = new JsonTextWriter(text))
                JsonSerializer.Create(Settings).Serialize(writer, value);
        }
        public static T Decode<T>(byte[] bytes,int saveVersion=0)
            => Decode<T>(bytes, 0, bytes?.Length ?? 0, saveVersion);

        internal static T Decode<T>(byte[] bytes, int offset, int length, int saveVersion)
            => (T)ReadPayload(bytes, offset, length, saveVersion, typeof(T), true);

        internal static void ValidateEncoding<T>(byte[] bytes, int offset, int length, int saveVersion)
            => ReadPayload(bytes, offset, length, saveVersion, typeof(T), false);

        private static object ReadPayload(byte[] bytes, int offset, int length, int saveVersion, Type type, bool bind)
        {
            if (bytes == null || length <= 0 || length > PayloadLimit(saveVersion))
                throw new InvalidDataException("SaveLimitsExceeded");
            try
            {
                if (saveVersion == 0)
                {
                    string json = Utf8.GetString(bytes, offset, length);
                    bool legacyTown = System.Text.RegularExpressions.Regex.IsMatch(json, "\"RulesVersion\"\\s*:\\s*\"m2\\.1\"");
                    using var legacy = new StringReader(json);
                    return new TypedReader(legacy, legacyTown, false, bind).Read(type);
                }
                using var stream = new MemoryStream(bytes, offset, length, false);
                return ReadStream(stream, saveVersion, type, bind);
            }
            catch (JsonReaderException error)
            {
                throw new InvalidDataException("SaveInvariantFailed", error);
            }
            catch (DecoderFallbackException error)
            {
                throw new InvalidDataException("SaveInvariantFailed", error);
            }
        }

        internal static T Decode<T>(Stream stream,int saveVersion) => (T)ReadStream(stream,saveVersion,typeof(T),true);
        internal static void ValidateEncoding<T>(Stream stream,int saveVersion) => ReadStream(stream,saveVersion,typeof(T),false);

        private static object ReadStream(Stream stream,int saveVersion,Type type,bool bind)
        {
            bool industry = SaveValidator.IndustrialFormat(saveVersion);
            try
            {
                using var input = new StreamReader(stream, Utf8, false, 16384, true);
                return new TypedReader(input,industry || saveVersion==6,industry,bind,saveVersion==SaveValidator.RivalFormatVersion).Read(type);
            }
            catch(JsonReaderException error){throw new InvalidDataException("SaveInvariantFailed",error);}
            catch(DecoderFallbackException error){throw new InvalidDataException("SaveInvariantFailed",error);}
        }

        private sealed class ReadShape
        {
            public FieldInfo[] Fields { get; }
            public readonly Dictionary<string, int> Ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            public int RequiredCount { get; }
            public readonly bool[] Required;

            public ReadShape(Type type)
            {
                Fields = CanonicalStateWriter.Fields(type);
                Required = new bool[Fields.Length];
                for (int index = 0; index < Fields.Length; index++)
                {
                    var field = Fields[index];
                    Ordinals.Add(field.Name, index);
                    Required[index] = !CanonicalStateWriter.IsExtension(field);
                    if (Required[index]) RequiredCount++;
                }
            }
        }

        // Bind only fields in the declared type. Bound reads and collections before
        // allocating their next value, without retaining a second tree of the file.
        private sealed class TypedReader
        {
            private readonly JsonTextReader reader;
            private readonly bool town, industry, bind, rival;
            private readonly int tokenLimit;
            private int tokens, sectionLimit=int.MaxValue;

            public TypedReader(TextReader text, bool town, bool industry, bool bind, bool rival=false)
            {
                reader = new JsonTextReader(text) { MaxDepth = 32, DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal, Culture = CultureInfo.InvariantCulture };
                this.town = town;
                this.industry = industry;
                this.bind = bind;
                this.rival = rival;
                tokenLimit = rival ? 2*MaximumIndustryTokens+65536 : industry ? MaximumIndustryTokens : town ? MaximumTownTokens : MaximumLegacyTokens;
            }

            public object Read(Type type)
            {
                using (reader)
                {
                    if (!Next()) throw new InvalidDataException("SaveInvariantFailed");
                    var value = ReadValue(type, "");
                    if (Next()) throw new InvalidDataException("SaveInvariantFailed");
                    return value;
                }
            }

            private bool Next()
            {
                if (!reader.Read()) return false;
                if (++tokens > tokenLimit || tokens > sectionLimit) throw new InvalidDataException("SaveLimitsExceeded");
                return true;
            }

            private object ReadValue(Type type, string name, int limit = 0)
            {
                if (type == typeof(string))
                {
                    if (reader.TokenType != JsonToken.String) throw new InvalidDataException("SaveInvariantFailed");
                    if (Utf8.GetByteCount((string)reader.Value) > 256) throw new InvalidDataException("SaveLimitsExceeded");
                    return reader.Value;
                }
                if (type == typeof(bool) && reader.TokenType == JsonToken.Boolean) return reader.Value;
                if (type.IsEnum || type.IsPrimitive) return ReadNumber(type);
                if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
                    return ReadList(type, limit == 0 ? ReadLimit(name, town, industry) : limit);
                if (reader.TokenType != JsonToken.StartObject) throw new InvalidDataException("SaveInvariantFailed");
                var shape = Shapes.GetOrAdd(type, key => new ReadShape(key));
                var value = bind ? Activator.CreateInstance(type, true) : null;
                // Current schema objects have at most 64 fields. Keep larger
                // objects supported without allocating a set for every cell.
                ulong seen = 0;
                var overflow = shape.Fields.Length > 64 ? new bool[shape.Fields.Length] : null;
                int required = 0;
                while (Next())
                {
                    if (reader.TokenType == JsonToken.EndObject && required == shape.RequiredCount) return value;
                    if (reader.TokenType != JsonToken.PropertyName) break;
                    string property = (string)reader.Value;
                    if (Utf8.GetByteCount(property) > 256) throw new InvalidDataException("SaveLimitsExceeded");
                    if (!shape.Ordinals.TryGetValue(property, out int ordinal)) break;
                    ulong mask = 1UL << ordinal;
                    if (overflow == null ? (seen & mask) != 0 : overflow[ordinal]) break;
                    if (overflow == null) seen |= mask;
                    else overflow[ordinal] = true;
                    if (!Next()) break;
                    var field = shape.Fields[ordinal];
                    int tighterLimit = type == typeof(GameCommand) && property == nameof(GameCommand.Cells) ? (industry ? 511 : 257) : 0;
                    int priorLimit=sectionLimit;
                    if(rival && field.FieldType==typeof(GameState))sectionLimit=Math.Min(priorLimit,tokens+MaximumIndustryTokens);
                    var member = ReadValue(field.FieldType, property, tighterLimit);
                    sectionLimit=priorLimit;
                    if (bind) field.SetValue(value, member);
                    if (shape.Required[ordinal]) required++;
                }
                throw new InvalidDataException("SaveInvariantFailed");
            }

            private object ReadList(Type type, int limit)
            {
                if (reader.TokenType != JsonToken.StartArray) throw new InvalidDataException("SaveInvariantFailed");
                bool array = type.IsArray;
                var element = array ? type.GetElementType() : type.GetGenericArguments()[0];
                var list = bind ? (IList)Activator.CreateInstance(array ? typeof(List<>).MakeGenericType(element) : type) : null;
                int count = 0;
                while (Next())
                {
                    if (reader.TokenType == JsonToken.EndArray)
                    {
                        if (!bind || !array) return list;
                        var result = Array.CreateInstance(element, list.Count);
                        list.CopyTo(result, 0);
                        return result;
                    }
                    if (count++ == limit) throw new InvalidDataException("SaveLimitsExceeded");
                    var item = ReadValue(element, "");
                    if (bind) list.Add(item);
                }
                throw new InvalidDataException("SaveInvariantFailed");
            }

            private object ReadNumber(Type type)
            {
                if (reader.TokenType != JsonToken.Integer) throw new InvalidDataException("SaveInvariantFailed");
                if (reader.Value is long n)
                {
                    if (type == typeof(long)) return reader.Value;
                    if (type == typeof(int) && n >= int.MinValue && n <= int.MaxValue) return bind ? (object)(int)n : null;
                    if (type == typeof(uint) && n >= 0 && n <= uint.MaxValue) return bind ? (object)(uint)n : null;
                    if (type == typeof(ulong) && n >= 0) return bind ? (object)(ulong)n : null;
                    if (type == typeof(byte) && n >= 0 && n <= byte.MaxValue) return bind ? (object)(byte)n : null;
                    if (type.IsEnum && n >= int.MinValue && n <= int.MaxValue && Enum.IsDefined(type, (int)n))
                        return bind ? Enum.ToObject(type, (int)n) : null;
                }
                if (type == typeof(ulong) && reader.Value is BigInteger large && large >= 0 && large <= ulong.MaxValue)
                    return bind ? (object)(ulong)large : null;
                throw new InvalidDataException("SaveInvariantFailed");
            }
        }
        public static int Limit(string name)
        {
            switch(name)
            {
                case "Workers":case "People":return 300;case "Vehicles":return 7;case "Lots":case "Cells":return 16384;
                case "Buildings":return 512;case "Roads":case "Pending":case "Reservations":return 4096;
                case "Orders":return 128;case "Stops":return 256;case "Operations":return 16;
                case "Ledger":case "Obligations":case "Receipts":case "Production":case "Handovers":return 65536;
                case "Inventories":return 4096;case "Path":return 16384;case "Inputs":return 3;
                case "ResourceCaps":case "Resources":case "ImportPrices":case "Goods":return 6;
                case "Carriers":return 70;case "Routes":return 96;case "Links":return 2048;case "Sidings":return 64;
                case "Recruitment":return 1024;case "Passengers":case "Departed":return 4096;case "Houses":case "Workplaces":return 512;case "Seats":return 300;case "ResidentSlots":case "Slots":return 1000;case "BuildingsConfig":return 6;default:return 65536;
            }
        }
        public static int IndustryLimit(string name)
        {
            switch(name)
            {
                case "Cells": case "Path": return IndustryRules.WorldSize*IndustryRules.WorldSize;
                case "ResourceCaps": case "Resources": case "SaleBase": case "SaleFloor": case "Pressure": return IndustryRules.ResourceCount;
                case "Ledger": case "Obligations": case "Receipts": case "Batches": case "Sales": case "Commands": return IndustryRules.HistoryLimit;
                case "Sectors": return 16; case "Pads": return 2; case "Surveys": case "Products": return 3;
                case "Deposits": return 4; case "Recipes": return 10; case "Portions": return 128;
                case "Strikes": return EventRules.MaxStrikes; case "StrikeRisks": return IndustryRules.IndustrialLimit;
                case "Participants": return 2; case "StockLosses": return 4; case "Materials": return 64;
                case "Retries": return 160;
                case "Decisions": return IndustryRules.HistoryLimit;
                default: return Limit(name);
            }
        }
        private static int ReadLimit(string name,bool town,bool industry)
        {
            if(industry)return IndustryLimit(name);
            if(town)return Limit(name);
            if(name=="Workers")return 20;if(name=="Buildings")return 256;if(name=="Inventories")return 512;
            if(name=="ResourceCaps"||name=="Resources"||name=="ImportPrices"||name=="Goods")return 4;
            return Limit(name);
        }
        public static string Pretty<T>(T value) {return JsonConvert.SerializeObject(value,Formatting.Indented,Settings);}
    }
}
