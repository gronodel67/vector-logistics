using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    internal sealed class ForestFireView : MonoBehaviour
    {
        internal const string ShaderPath = "Effects/ForestFire";
        private static readonly int Mode = Shader.PropertyToID("_FireMode");
        private static readonly int Fire = Shader.PropertyToID("_Fire");
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly Material[] materials = new Material[4];
        private readonly List<Vector3> positions = new List<Vector3>(924);
        private readonly List<Vector2> corners = new List<Vector2>(924);
        private readonly List<Vector4> data = new List<Vector4>(924);
        private Mesh mesh;
        private MeshRenderer display;
        private float clock;
        internal int Sources {get; private set;}
        internal int Sparks {get; private set;}

        internal bool Initialize()
        {
            var shader=Resources.Load<Shader>(ShaderPath);
            if(shader==null||!shader.isSupported)return false;
            mesh=new Mesh {name="Forest fire layers"};
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            display=gameObject.AddComponent<MeshRenderer>();
            display.shadowCastingMode=ShadowCastingMode.Off;
            display.receiveShadows=false;
            display.lightProbeUsage=LightProbeUsage.Off;
            display.reflectionProbeUsage=ReflectionProbeUsage.Off;
            for(int i=0;i<materials.Length;i++)
            {
                var material=new Material(shader) {name="Forest fire layer "+i, renderQueue=3000+i};
                material.SetFloat(Mode,i);
                materials[i]=material;
            }
            return true;
        }

        internal void SetSources(IReadOnlyList<Vector3> sources,int quality,bool embers,int seed)
        {
            int limit=quality==0?5:quality==1?8:11;
            Sources=Math.Min(sources.Count,limit);
            int flames=quality==0?3:quality==3?5:4, smoke=quality==0?5:quality==1?7:quality==3?12:9;
            int sparks=embers?(quality==1?4:7):0;
            Sparks=Sources*sparks;
            positions.Clear();corners.Clear();data.Clear();
            mesh.Clear();
            mesh.subMeshCount=sparks==0?3:4;
            display.sharedMaterials=sparks==0?new[]{materials[0],materials[1],materials[2]}:materials;
            var tiles=new List<int>[mesh.subMeshCount];
            for(int layer=0;layer<tiles.Length;layer++)tiles[layer]=new List<int>();

            for(int i=0;i<Sources;i++)
            {
                var basePosition=transform.InverseTransformPoint(sources[i]);
                float variation=Noise(unchecked((uint)(seed+i*161)));
                float width=Mathf.Lerp(1.5f,2.3f,variation);
                float height=Mathf.Lerp(3.1f,5.4f,variation);
                Add(0,basePosition+Vector3.up*.16f,width*1.2f,height,variation,0);
                for(int j=0;j<flames;j++)
                {
                    float phase=Noise(unchecked((uint)(seed+i*191+j*859)));
                    float angle=j*2.39996f+i;
                    var offset=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(j==0?0:.58f+phase*.59f);
                    Add(1,basePosition+offset,width*(j==0?.86f:.43f+phase*.27f),
                        height*(j==0?1:.50f+phase*.26f),phase,j);
                }
                for(int j=0;j<smoke;j++)
                {
                    float phase=Noise(unchecked((uint)(seed+i*43+j*883)));
                    Add(2,basePosition,width,height,phase,(j+.5f)/smoke);
                }
                for(int j=0;j<sparks;j++)
                {
                    float phase=Noise(unchecked((uint)(seed+i*733+j*167)));
                    Add(3,basePosition,width,height,phase,(j+.5f)/sparks);
                }
            }

            mesh.SetVertices(positions);
            mesh.SetUVs(0,corners);
            mesh.SetUVs(1,data);
            for(int i=0;i<tiles.Length;i++)mesh.SetTriangles(tiles[i],i,false);
            mesh.RecalculateBounds();
            var bounds=mesh.bounds;
            bounds.Expand(new Vector3(58,60,58)); // Wind, smoke rise and billboard expansion happen on the GPU.
            mesh.bounds=bounds;

            void Add(int layer,Vector3 center,float width,float height,float phase,float item)
            {
                int n=positions.Count;
                var parameters=new Vector4(width,height,phase,item);
                for(int corner=0;corner<4;corner++)
                {
                    positions.Add(center);
                    corners.Add(new Vector2(corner>=2?1:0,(corner&1)==1?1:0));
                    data.Add(parameters);
                }
                var indices=tiles[layer];
                indices.Add(n);indices.Add(n+1);indices.Add(n+2);
                indices.Add(n+2);indices.Add(n+1);indices.Add(n+3);
            }
        }

        internal void Frame(float flames,float smoke,float motion)
        {
            clock+=Mathf.Min(.1f,Time.unscaledDeltaTime)*motion;
            properties.SetVector(Fire,new Vector4(clock,flames,smoke,1));
            display.SetPropertyBlock(properties);
        }

        internal static float Noise(uint number)
        {
            unchecked
            {
                number^=number>>16;number*=0x7feb352du;
                number^=number>>15;number*=0x846ca68bu;
                return ((number^(number>>16))&0xffffff)/16777216f;
            }
        }

        private void OnDestroy()
        {
            if(mesh!=null)Destroy(mesh);
            foreach(var material in materials)
                if(material!=null)Destroy(material);
        }
    }
}
