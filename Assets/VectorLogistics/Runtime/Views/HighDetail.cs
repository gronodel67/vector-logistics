using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    /// <summary>Close-range replacement meshes. Physics, motion and far geometry use the original assets.</summary>
    internal sealed class HighDetail : IDisposable
    {
        private const string Lod = "_LOD0_";
        private readonly Dictionary<string, Dictionary<string, Mesh>> models =
            new Dictionary<string, Dictionary<string, Mesh>>(StringComparer.Ordinal);
        private readonly Dictionary<Mesh, Mesh> replacements = new Dictionary<Mesh, Mesh>();
        private readonly Dictionary<string,float[]> motion = new Dictionary<string,float[]>(StringComparer.Ordinal);

        [Serializable] private sealed class PoseFile { public PoseTrack[] Tracks; }
        [Serializable] private sealed class PoseTrack { public string Joint; public float[] Degrees; }

        public HighDetail()
        {
            var asset=Resources.Load<TextAsset>("M6High/SecondaryMotion");
            if(asset==null)return;
            var data=JsonUtility.FromJson<PoseFile>(asset.text);
            foreach(var track in data.Tracks)
                if(track.Degrees.Length>=2)motion.Add(track.Joint,track.Degrees);
            Resources.UnloadAsset(asset);
        }

        public float SecondaryPitch(string joint,float cycle)
        {
            if(!motion.TryGetValue(joint,out var values))return 0;
            float position=Mathf.Repeat(cycle,1)*(values.Length-1);
            int index=Mathf.Min((int)position,values.Length-2);
            return Mathf.LerpUnclamped(values[index],values[index+1],position-index);
        }

        public Mesh Select(Mesh original)
        {
            if (original == null) return null;
            if (replacements.TryGetValue(original,out var cached)) return cached;
            string name=original.name;
            int separator=name.IndexOf(Lod,StringComparison.Ordinal);
            string model=separator>0 ? name.Substring(0,separator) : name.Replace(' ','_');
            string part=separator>0 ? name.Substring(separator+Lod.Length) : "Body";
            if (!models.TryGetValue(model,out var parts))
            {
                var data=Resources.Load<TextAsset>("M6High/"+model);
                parts=data==null ? null : Read(data.bytes,model);
                models.Add(model,parts);
                if (data!=null) Resources.UnloadAsset(data);
            }
            Mesh mesh=parts!=null&&parts.TryGetValue(part,out var high) ? high : original;
            replacements.Add(original,mesh);
            return mesh;
        }

        private static Dictionary<string,Mesh> Read(byte[] bytes,string model)
        {
            using (var input=new BinaryReader(new MemoryStream(bytes,false)))
            {
                if (input.ReadUInt32()!=0x31484c56) throw new InvalidDataException(model);
                int partCount=input.ReadInt32();
                if (partCount<1||partCount>64) throw new InvalidDataException(model);
                var result=new Dictionary<string,Mesh>(StringComparer.Ordinal);
                try
                {
                    for (int part=0;part<partCount;part++)
                    {
                        string name=input.ReadString();
                        int vertexCount=input.ReadInt32(),indexCount=input.ReadInt32();
                        if (vertexCount<3||vertexCount>262144||indexCount<3||indexCount>786432||
                            indexCount%3!=0||48L*vertexCount+4L*indexCount>input.BaseStream.Length-input.BaseStream.Position)
                            throw new InvalidDataException(model);
                        var vertices=new Vector3[vertexCount];
                        var normals=new Vector3[vertexCount];
                        var uv=new Vector2[vertexCount];
                        var colors=new Color[vertexCount];
                        var indices=new int[indexCount];
                        for (int i=0;i<vertexCount;i++)
                        {
                            vertices[i]=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                            normals[i]=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                            uv[i]=new Vector2(input.ReadSingle(),input.ReadSingle());
                            colors[i]=new Color(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                        }
                        for (int i=0;i<indexCount;i++)
                        {
                            indices[i]=input.ReadInt32();
                            if ((uint)indices[i]>=vertexCount) throw new InvalidDataException(model);
                        }
                        var mesh=new Mesh{name=model+" High "+name,indexFormat=vertexCount>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                        result.Add(name,mesh);
                        mesh.vertices=vertices;
                        mesh.normals=normals;
                        mesh.uv=uv;
                        mesh.colors=colors;
                        mesh.triangles=indices;
                        mesh.UploadMeshData(true);
                    }
                    return result;
                }
                catch
                {
                    foreach (Mesh mesh in result.Values) UnityEngine.Object.Destroy(mesh);
                    throw;
                }
            }
        }

        public void Dispose()
        {
            foreach (var parts in models.Values)
                if (parts!=null)
                    foreach (var mesh in parts.Values) UnityEngine.Object.Destroy(mesh);
            models.Clear();
            replacements.Clear();
        }
    }
}
