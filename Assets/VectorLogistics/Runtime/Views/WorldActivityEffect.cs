using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    // Fixed billboard pool; no particle package, textures or per-frame managed allocation.
    public sealed class WorldActivityEffect : MonoBehaviour
    {
        private struct Puff {public Vector3 Position;public float Age,Life,Size;}
        private Puff[] puffs;private Vector3[] vertices;private Color[] colors;private Mesh mesh;
        private Camera view;private MeshRenderer draw;private bool steam;private float emission;private uint random;
        public static WorldActivityEffect Create(Transform parent,string model,long id,Material material)
        {
            var obj=new GameObject(model=="Steelworks"?"Process vapour":"Activity dust");obj.transform.SetParent(parent,false);
            obj.transform.localPosition=model=="Steelworks"?new Vector3(-.4f,11.6f,8):model=="OreMine"?new Vector3(6.5f,3.6f,5.8f):model=="ConstructionMachine"?new Vector3(.48f,.65f,2.55f):new Vector3(-.5f,.7f,-1.1f);
            var effect=obj.AddComponent<WorldActivityEffect>();effect.Initialize(model=="Steelworks",(uint)(id%100000+1),material);return effect;
        }
        private void Initialize(bool vapour,uint seed,Material material)
        {
            steam=vapour;random=seed;view=Camera.main;puffs=new Puff[steam?20:10];vertices=new Vector3[puffs.Length*4];colors=new Color[vertices.Length];
            var uv=new Vector2[vertices.Length];var indices=new int[puffs.Length*6];
            for(int i=0;i<puffs.Length;i++){int v=i*4,t=i*6;uv[v]=Vector2.zero;uv[v+1]=Vector2.right;uv[v+2]=Vector2.one;uv[v+3]=Vector2.up;indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;}
            mesh=new Mesh{name="Activity billboard pool"};mesh.MarkDynamic();mesh.vertices=vertices;mesh.uv=uv;mesh.colors=colors;mesh.triangles=indices;
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;draw=gameObject.AddComponent<MeshRenderer>();draw.sharedMaterial=material;draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;draw.lightProbeUsage=LightProbeUsage.Off;draw.enabled=false;
        }
        private float Random01(){random^=random<<13;random^=random>>17;random^=random<<5;return (random&65535)/65535f;}
        public void Step(float dt,bool active,float decoration)
        {
            if(puffs==null)return;
            active&=view!=null&&(view.transform.position-transform.position).sqrMagnitude<180*180;
            if(decoration==0){for(int i=0;i<puffs.Length;i++)puffs[i].Life=0;emission=0;return;}
            for(int i=0;i<puffs.Length;i++)if(puffs[i].Life>0)
            {
                puffs[i].Age+=dt;if(puffs[i].Age>=puffs[i].Life){puffs[i].Life=0;continue;}
                puffs[i].Position+=new Vector3(.25f,steam ? .7f : .2f,.12f)*dt;
            }
            emission=active?Mathf.Min(2,emission+dt*(steam?5:7)*decoration):0;
            for(int i=0;i<puffs.Length&&emission>=1;i++)if(puffs[i].Life==0)
            {
                emission-=1;puffs[i]=new Puff{Position=transform.position+new Vector3(Random01()-.5f,0,Random01()-.5f)*.15f,Life=steam?2.2f+Random01():.5f+Random01()*.7f,Size=steam ? .5f+Random01()*.35f : .18f+Random01()*.17f};
            }
        }
        private void LateUpdate()
        {
            if(mesh==null||view==null)return;var matrix=transform.worldToLocalMatrix;var right=matrix.MultiplyVector(view.transform.right);var up=matrix.MultiplyVector(view.transform.up);
            bool any=false;for(int i=0;i<puffs.Length;i++)
            {
                var puff=puffs[i];any|=puff.Life>0;float t=puff.Life==0?1:puff.Age/puff.Life;var c=puff.Life==0?Vector3.zero:matrix.MultiplyPoint3x4(puff.Position);float size=puff.Life==0?0:puff.Size*(.35f+t*1.65f)*.5f;
                int v=i*4;vertices[v]=c+(-right-up)*size;vertices[v+1]=c+(right-up)*size;vertices[v+2]=c+(right+up)*size;vertices[v+3]=c+(-right+up)*size;
                var color=steam?new Color(.8f,.87f,.88f):new Color(.53f,.46f,.35f);color.a=puff.Life==0?0:Mathf.Min(1,t*7)*(1-t)*(steam ? .25f : .16f);
                colors[v]=colors[v+1]=colors[v+2]=colors[v+3]=color;
            }
            draw.enabled=any;if(any){mesh.vertices=vertices;mesh.colors=colors;mesh.RecalculateBounds();}
        }
        private void OnDestroy(){if(mesh!=null)Destroy(mesh);}
    }
}
