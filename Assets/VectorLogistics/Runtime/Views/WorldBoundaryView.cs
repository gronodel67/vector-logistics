using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed class WorldBoundaryView : MonoBehaviour
    {
        public const float RailHeight=1.18f;
        private const int CellsPerChunk=32;
        private static readonly Color Steel=UiTheme.Hex("535D60").linear;
        private static readonly Color Rail=UiTheme.Hex("757E80").linear;
        private static readonly Color MeshSteel=UiTheme.Hex("4B5658").linear;
        private static readonly Color Concrete=UiTheme.Hex("A9A18D").linear;
        private static readonly Color Amber=UiTheme.Hex("E6AB50").linear;
        private static readonly Vector3[] Directions={Vector3.forward,Vector3.right,Vector3.back,Vector3.left};
        private static readonly int EmphasisId=Shader.PropertyToID("_FenceEmphasis");
        private readonly List<Mesh> meshes=new List<Mesh>();
        private Material material;
        private bool emphasis;
        public float Minimum {get;private set;}
        public float Maximum {get;private set;}
        public int TriangleCount {get;private set;}

        public void Initialize(WorldView world,Material source,GameConfig config,CellPos? access)
        {
            float step=config.CellMillimeters/1000f;
            int size=config.WorldSize;
            Minimum=-step*.5f;
            Maximum=(size-.5f)*step;
            float span=size*step;
            material=new Material(source){name="Perimeter fence instance"};
            material.SetFloat("_FenceWaterRail",WaterLandscape.Level+.185f);
            var starts=new[]{
                new Vector3(Minimum,0,Minimum),new Vector3(Minimum,0,Maximum),
                new Vector3(Maximum,0,Maximum),new Vector3(Maximum,0,Minimum)
            };
            int gateSide=-1;
            float gateCenter=0;
            if(access.HasValue)
            {
                var cell=access.Value;
                if(cell.X==0){gateSide=0;gateCenter=cell.Y*step-Minimum;}
                else if(cell.Y==size-1){gateSide=1;gateCenter=cell.X*step-Minimum;}
                else if(cell.X==size-1){gateSide=2;gateCenter=Maximum-cell.Y*step;}
                else if(cell.Y==0){gateSide=3;gateCenter=Maximum-cell.X*step;}
            }
            for(int side=0;side<Directions.Length;side++)
            {
                float gateA=side==gateSide?Mathf.Max(0,gateCenter-1.6f*step):-2;
                float gateB=side==gateSide?Mathf.Min(span,gateCenter+1.6f*step):-1;
                BuildSide(world,starts[side],Directions[side],step,size,gateA,gateB,side);
            }
        }

        private void BuildSide(WorldView world,Vector3 start,Vector3 along,float step,int size,float gateA,float gateB,int side)
        {
            Vector3 inward=new Vector3(along.z,0,-along.x);
            float span=size*step;
            float Ground(Vector3 p)=>world.GroundHeight(world.LocalPoint(p));
            float Height(float distance)=>Ground(start+along*distance);
            bool InGate(float distance)=>distance>gateA+.001f&&distance<gateB-.001f;
            bool GateEnd(float distance)=>Mathf.Abs(distance-gateA)<.002f||Mathf.Abs(distance-gateB)<.002f;
            bool Regular(float distance)=>Mathf.Abs(distance-Mathf.Round(distance/(2*step))*2*step)<.002f;
            var stations=new List<float>(size+12);
            var extraPiers=new HashSet<float>();
            for(int i=0;i<size;i++)
            {
                float a=i*step,b=(i+1)*step;
                stations.Add(a);
                float da=Height(a)-WaterLandscape.Level,db=Height(b)-WaterLandscape.Level;
                if(da*db<0)
                {
                    float crossing=a+(b-a)*da/(da-db);
                    if(crossing-a>.002f&&b-crossing>.002f)stations.Add(crossing);
                }
            }
            stations.Add(span);
            // A narrow crossing still gets a pier in its bed when the normal post
            // spacing happens to place both posts on dry land.
            for(int i=0;i<stations.Count-1;)
            {
                if(Height((stations[i]+stations[i+1])*.5f)>=WaterLandscape.Level){i++;continue;}
                int first=i;
                do{i++;}while(i<stations.Count-1&&Height((stations[i]+stations[i+1])*.5f)<WaterLandscape.Level);
                bool supported=false;
                for(int j=first;j<=i;j++)
                    supported|=Regular(stations[j])&&Height(stations[j])<WaterLandscape.Level-.045f;
                if(!supported&&stations[i]-stations[first]>.4f)
                    extraPiers.Add((stations[first]+stations[i])*.5f);
            }
            stations.AddRange(extraPiers);
            if(gateA>0&&gateA<span)stations.Add(gateA);
            if(gateB>0&&gateB<span)stations.Add(gateB);
            stations.Sort();
            for(int i=stations.Count-1;i>0;i--)
                if(stations[i]-stations[i-1]<.001f)stations.RemoveAt(i);

            int chunkSize=Mathf.CeilToInt(size/(float)CellsPerChunk);
            var chunks=new FenceMesh[chunkSize];
            for(int i=0;i<chunks.Length;i++)chunks[i]=new FenceMesh();
            FenceMesh Chunk(float distance)=>chunks[Mathf.Min(chunks.Length-1,Mathf.FloorToInt(distance/(step*CellsPerChunk)))];
            for(int i=0;i<stations.Count-1;i++)
            {
                float a=stations[i],b=stations[i+1],mid=(a+b)*.5f;
                Vector3 pa=start+along*a,pb=start+along*b;
                float groundA=Ground(pa),groundB=Ground(pb);
                if(!InGate(mid))
                {
                    var mesh=Chunk(mid);
                    bool river=Height(mid)<WaterLandscape.Level;
                    mesh.Bay(pa,pb,inward,groundA,groundB,a,b,river);
                }
                if(InGate(a))continue;
                bool gateway=GateEnd(a);
                bool shore=Mathf.Abs(groundA-WaterLandscape.Level)<.003f;
                if(!Regular(a)&&!gateway&&!shore&&!extraPiers.Contains(a))continue;
                if(shore&&!Regular(a)&&!gateway&&Mathf.Abs(a-Mathf.Round(a/(2*step))*2*step)<.42f)continue;
                bool corner=a<.002f;
                bool marked=corner||gateway||shore||Mathf.Abs(a-Mathf.Round(a/(8*step))*8*step)<.002f;
                float footingWidth=gateway||corner ? .72f : groundA<WaterLandscape.Level ? .57f : .48f;
                float half=footingWidth*.5f;
                float foot=groundA;
                for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                    foot=Mathf.Min(foot,Ground(pa+new Vector3(x*half,0,z*half)));
                Chunk(a).Post(pa,along,inward,foot,groundA,footingWidth,gateway||corner,marked);
            }

            for(int i=0;i<chunks.Length;i++)
            {
                var mesh=chunks[i].Build($"Fence {side}.{i}");
                meshes.Add(mesh);
                TriangleCount+=(int)mesh.GetIndexCount(0)/3;
                var section=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
                section.transform.SetParent(transform,false);
                section.GetComponent<MeshFilter>().sharedMesh=mesh;
                section.GetComponent<MeshRenderer>().sharedMaterial=material;
            }
        }

        public void SetLow(bool low)
        {
            if(material!=null)CoreUtils.SetKeyword(material,"_FENCE_DETAIL",!low);
        }

        public void SetEmphasis(bool selected)
        {
            if(material==null||selected==emphasis)return;
            emphasis=selected;
            material.SetFloat(EmphasisId,selected?1:0);
        }

        private void OnDestroy()
        {
            foreach(var mesh in meshes)Destroy(mesh);
            if(material!=null)Destroy(material);
        }

        private sealed class FenceMesh
        {
            private readonly List<Vector3> vertices=new List<Vector3>();
            private readonly List<Vector3> normals=new List<Vector3>();
            private readonly List<Color> colors=new List<Color>();
            private readonly List<Vector4> surface=new List<Vector4>();
            private readonly List<Vector2> flags=new List<Vector2>();
            private readonly List<int> indices=new List<int>();

            private static Vector3 At(Vector3 position,float height)=>new Vector3(position.x,height,position.z);
            private static float Top(float ground)=>Mathf.Max(ground,WaterLandscape.Level)+RailHeight;

            private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,float part=0,
                float mode=0,float u=0,float v=0,float lengthA=0,float lengthB=0)
            {
                Vector3 normal=Vector3.Cross(b-a,c-a).normalized;
                int start=vertices.Count;
                Add(a,normal,color,new Vector4(u,a.y,0,0),mode,part);
                Add(b,normal,color,new Vector4(u,b.y,lengthA,0),mode,part);
                Add(c,normal,color,new Vector4(v,c.y,lengthB,0),mode,part);
                Add(d,normal,color,new Vector4(v,d.y,0,0),mode,part);
                indices.Add(start);indices.Add(start+1);indices.Add(start+2);
                indices.Add(start);indices.Add(start+2);indices.Add(start+3);
            }

            private void Add(Vector3 position,Vector3 normal,Color color,Vector4 uv,float mode,float part)
            {
                vertices.Add(position);
                normals.Add(normal);
                colors.Add(color);
                surface.Add(uv);
                flags.Add(new Vector2(mode,part));
            }

            public void Bay(Vector3 a,Vector3 b,Vector3 inward,float groundA,float groundB,float from,float to,bool river)
            {
                Vector3 ta=At(a,Top(groundA)),tb=At(b,Top(groundB));
                Vector3 ba=At(a,groundA-.12f),bb=At(b,groundB-.12f);
                Quad(ba,ta,tb,bb,MeshSteel,0,river?2:1,from,to,ta.y-ba.y,tb.y-bb.y);
                Vector3 width=inward*.094f,thickness=Vector3.up*.105f;
                Quad(ta-width,tb-width,tb+width,ta+width,Rail);
                Quad(ta-width-thickness,tb-width-thickness,tb-width,ta-width,Steel);
                Quad(tb+width-thickness,ta+width-thickness,ta+width,tb+width,Steel);
            }

            public void Post(Vector3 point,Vector3 along,Vector3 inward,float foot,float ground,float baseWidth,bool heavy,bool marked)
            {
                float footTop=ground+.17f,top=Top(ground)+.10f;
                float width=heavy?.40f:.25f;
                Box(point,baseWidth,foot-.32f,footTop,Concrete,2);
                Box(point,width,footTop-.07f,top,Steel,3);
                if(marked)
                {
                    Box(point,width+.055f,top-.035f,top+.035f,Rail,3);
                    Vector3 badge=At(point,top-.31f),offset=along*(width*.28f),height=Vector3.up*.20f;
                    Vector3 front=inward*(width*.5f+.006f);
                    Quad(badge+front-offset,badge+front-offset+height,badge+front+offset+height,badge+front+offset,Amber,1);
                    Quad(badge-front+offset,badge-front+offset+height,badge-front-offset+height,badge-front-offset,Amber,1);
                }
            }

            private void Box(Vector3 center,float width,float bottom,float top,Color color,float part)
            {
                float r=width*.5f;
                Vector3 a=At(center+new Vector3(-r,0,-r),bottom),b=At(center+new Vector3(-r,0,r),bottom);
                Vector3 e=At(center+new Vector3(r,0,-r),bottom),f=At(center+new Vector3(r,0,r),bottom);
                Vector3 c=At(a,top),d=At(b,top),g=At(e,top),h=At(f,top);
                Quad(a,b,d,c,color,part);Quad(e,g,h,f,color,part);
                Quad(a,c,g,e,color,part);Quad(b,f,h,d,color,part);
                Quad(c,d,h,g,color,part);
            }

            public Mesh Build(string name)
            {
                var mesh=new Mesh{name=name};
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0,surface);
                mesh.SetUVs(1,flags);
                mesh.SetTriangles(indices,0);
                return mesh;
            }
        }
    }
}
