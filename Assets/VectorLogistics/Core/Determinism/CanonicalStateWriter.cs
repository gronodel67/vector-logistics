using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace VectorLogistics.Core
{
    // Schema v1 uses public fields in declaration order, fixed-width little-endian
    // scalars and length-prefixed UTF-8/arrays. No CLR type names enter the stream.
    // The checked-in schema/encoding fixture pins this order against later edits.
    public static class CanonicalStateWriter
    {
        private static readonly Dictionary<Type,FieldInfo[]> fieldCache=new Dictionary<Type,FieldInfo[]>();
        private static readonly ConcurrentDictionary<Type,Func<object,object>> copiers=new ConcurrentDictionary<Type,Func<object,object>>();
        public static FieldInfo[] Fields(Type type)
        {
            lock(fieldCache) {if(!fieldCache.TryGetValue(type,out var fields)){fields=type.GetFields(BindingFlags.Public|BindingFlags.Instance).OrderBy(x=>x.MetadataToken).ToArray();fieldCache.Add(type,fields);}return fields;}
        }
        public static bool IsExtension(FieldInfo field) => field.IsDefined(typeof(VersionedExtensionAttribute),false);
        public static byte[] Encode<T>(T value,string prefix="VLM0HASH1")
        {
            using(var stream=new MemoryStream()) using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
            {writer.Write(Encoding.ASCII.GetBytes(prefix));Write(writer,typeof(T),value);writer.Flush();return stream.ToArray();}
        }
        public static byte[] Hash<T>(T value)
        {
            using var sha = SHA256.Create();
            using var digest = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            using (var buffer = new BufferedStream(digest, 65536))
            using (var writer = new BinaryWriter(buffer, Encoding.UTF8))
            {
                writer.Write(Encoding.ASCII.GetBytes("VLM0HASH1"));
                Write(writer, typeof(T), value);
            }
            return sha.Hash;
        }
        public static string Hex(byte[] value) {return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();}
        public static T Clone<T>(T value)
        {
            return (T)Copy(typeof(T),value);
        }
        private static object Copy(Type type,object value)
        {
            if(value==null)throw new InvalidOperationException("SaveInvariantFailed: null "+type.Name);
            if(type.IsValueType || type==typeof(string))return value;
            if(type.IsArray)
            {
                var source=(Array)value;var element=type.GetElementType();var result=(Array)source.Clone();
                if(!element.IsValueType && element!=typeof(string))for(int i=0;i<source.Length;i++)result.SetValue(Copy(element,source.GetValue(i)),i);return result;
            }
            return copiers.GetOrAdd(type,BuildCopier)(value);
        }
        private static object CopyList<T>(object value)
        {
            var source=(List<T>)value;
            if(typeof(T).IsValueType&&Nullable.GetUnderlyingType(typeof(T))==null)return new List<T>(source);
            var result=new List<T>(source.Count);foreach(var item in source)result.Add((T)Copy(typeof(T),item));return result;
        }
        private static Func<object,object> BuildCopier(Type type)
        {
            var input=Expression.Parameter(typeof(object),"source");
            if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(List<>))
            {
                var method=typeof(CanonicalStateWriter).GetMethod(nameof(CopyList),BindingFlags.NonPublic|BindingFlags.Static).MakeGenericMethod(type.GetGenericArguments()[0]);
                return Expression.Lambda<Func<object,object>>(Expression.Call(method,input),input).Compile();
            }
            // Mono is pinned on both target platforms. Compile each schema's field
            // assignments once, preserving the original constructor/null rules.
            // Encoding, field order and the persisted schema are unchanged.
            var source=Expression.Convert(input,type);var result=Expression.Variable(type,"copy");
            var body=new List<Expression>{Expression.Assign(result,Expression.New(type))};
            var copy=typeof(CanonicalStateWriter).GetMethod(nameof(Copy),BindingFlags.NonPublic|BindingFlags.Static);
            foreach(var field in Fields(type))
            {
                var read=Expression.Field(source,field);
                bool nullable=Nullable.GetUnderlyingType(field.FieldType)!=null;
                Expression value=field.FieldType.IsValueType&&!nullable?(Expression)read:
                    Expression.Convert(Expression.Call(copy,Expression.Constant(field.FieldType,typeof(Type)),Expression.Convert(read,typeof(object))),field.FieldType);
                // Ordinary null references must still fail rather than silently
                // becoming an incomplete snapshot. Extension nulls retain defaults.
                Expression assign=Expression.Assign(Expression.Field(result,field),value);
                if(IsExtension(field)&&(!field.FieldType.IsValueType||nullable))assign=Expression.IfThen(Expression.NotEqual(read,Expression.Constant(null,field.FieldType)),Expression.Block(assign,Expression.Empty()));
                body.Add(assign);
            }
            body.Add(Expression.Convert(result,typeof(object)));
            return Expression.Lambda<Func<object,object>>(Expression.Block(new[]{result},body),input).Compile();
        }
        private static void Write(BinaryWriter w,Type t,object v)
        {
            if(v==null)throw new InvalidOperationException("SaveInvariantFailed: null "+t.Name);
            if(t.IsEnum){w.Write(Convert.ToInt32(v));return;}
            if(t==typeof(int)){w.Write((int)v);return;}if(t==typeof(uint)){w.Write((uint)v);return;}
            if(t==typeof(long)){w.Write((long)v);return;}if(t==typeof(ulong)){w.Write((ulong)v);return;}
            if(t==typeof(bool)){w.Write((bool)v);return;}
            if(t==typeof(string)){var b=Encoding.UTF8.GetBytes((string)v);w.Write((uint)b.Length);w.Write(b);return;}
            if(t.IsArray || (t.IsGenericType&&t.GetGenericTypeDefinition()==typeof(List<>)))
            {
                var list=(IList)v;Type element=t.IsArray?t.GetElementType():t.GetGenericArguments()[0];
                w.Write((uint)list.Count);
                var id=Fields(element).FirstOrDefault(x=>x.Name=="Id" && x.FieldType==typeof(long));
                if(element==typeof(CommandReceipt)) foreach(var item in list.Cast<CommandReceipt>().OrderBy(x=>x.SenderId).ThenBy(x=>x.Sequence))Write(w,element,item);
                else if(element==typeof(GameCommand)) foreach(var item in list.Cast<GameCommand>().OrderBy(x=>x.TargetTick).ThenBy(x=>x.SenderId).ThenBy(x=>x.Sequence))Write(w,element,item);
                else if(element==typeof(TownWorker))foreach(var item in list.Cast<TownWorker>().OrderBy(x=>x.WorkerId))Write(w,element,item);
                else if(element==typeof(TownHouse))foreach(var item in list.Cast<TownHouse>().OrderBy(x=>x.HouseId))Write(w,element,item);
                else if(element==typeof(WorkplacePolicy))foreach(var item in list.Cast<WorkplacePolicy>().OrderBy(x=>x.BuildingId))Write(w,element,item);
                else if(element==typeof(DepartedWorker))foreach(var item in list.Cast<DepartedWorker>().OrderBy(x=>x.WorkerId))Write(w,element,item);
                else if(id!=null && element!=typeof(RouteStop)) foreach(var item in list.Cast<object>().OrderBy(x=>(long)id.GetValue(x))) Write(w,element,item);
                else foreach(var item in list)Write(w,element,item);
                return;
            }
            foreach(var f in Fields(t)){var child=f.GetValue(v);if(child!=null || !IsExtension(f))Write(w,f.FieldType,child);}
        }
        private static object Read(BinaryReader r,Type t)
        {
            if(t.IsEnum)return Enum.ToObject(t,r.ReadInt32());
            if(t==typeof(int))return r.ReadInt32();if(t==typeof(uint))return r.ReadUInt32();
            if(t==typeof(long))return r.ReadInt64();if(t==typeof(ulong))return r.ReadUInt64();if(t==typeof(bool))return r.ReadBoolean();
            if(t==typeof(string))return Encoding.UTF8.GetString(r.ReadBytes(checked((int)r.ReadUInt32())));
            if(t.IsArray || (t.IsGenericType&&t.GetGenericTypeDefinition()==typeof(List<>)))
            {
                int count=checked((int)r.ReadUInt32());Type element=t.IsArray?t.GetElementType():t.GetGenericArguments()[0];
                IList result=t.IsArray?(IList)Array.CreateInstance(element,count):(IList)Activator.CreateInstance(t);
                for(int i=0;i<count;i++){var item=Read(r,element);if(t.IsArray)result[i]=item;else result.Add(item);}return result;
            }
            object obj=Activator.CreateInstance(t);foreach(var f in Fields(t))if(!IsExtension(f))f.SetValue(obj,Read(r,f.FieldType));return obj;
        }
    }
}
