using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
namespace VectorLogistics.Editor
{
    public static class M0ArtBuilder
    {
        private const string Folder="Assets/VectorLogistics/Art";
        public static readonly string[] Swatches={"202C36","EE785C","E6E9E5","788B92","B1C2C7","7F9B8C","3F9EAE","788B92","326A63","414D55","E6E9E5","675C54","255B54","55917A","B8BAA2","C7C7AF","596D77","D1D4C5","4B6470","263F4C","1D2A30","D9B89B","A98D71","FFAC69","859586","A2B29E","8B9D87","9EAAA8","6BB9BF","42BFC1","BDCAC7","7E5950"};
        private sealed class ModelMesh
        {
            public readonly List<Vector3> Vertices=new List<Vector3>();private readonly List<Vector2> uv=new List<Vector2>();private readonly List<int> triangles=new List<int>();
            private Vector2 ColorUV(int color){return new Vector2((color%8+.5f)/8,(color/8+.5f)/4);}
            public void Tri(Vector3 a,Vector3 b,Vector3 c,int color){int n=Vertices.Count;Vertices.AddRange(new[]{a,b,c});uv.AddRange(Enumerable.Repeat(ColorUV(color),3));triangles.AddRange(new[]{n,n+1,n+2});}
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int color){Tri(a,b,c,color);Tri(a,c,d,color);}
            public void Box(Vector3 center,Vector3 size,int color=2,Quaternion? rotation=null)
            {
                var q=rotation??Quaternion.identity;Vector3 P(float x,float y,float z)=>center+q*Vector3.Scale(new Vector3(x,y,z),size)*.5f;
                Quad(P(-1,-1,-1),P(-1,1,-1),P(1,1,-1),P(1,-1,-1),color);Quad(P(1,-1,1),P(1,1,1),P(-1,1,1),P(-1,-1,1),color);
                Quad(P(-1,-1,1),P(-1,1,1),P(-1,1,-1),P(-1,-1,-1),color);Quad(P(1,-1,-1),P(1,1,-1),P(1,1,1),P(1,-1,1),color);
                Quad(P(-1,1,-1),P(-1,1,1),P(1,1,1),P(1,1,-1),color);Quad(P(-1,-1,1),P(-1,-1,-1),P(1,-1,-1),P(1,-1,1),color);
            }
            public void Beam(Vector3 a,Vector3 b,float width,int color=0){Box((a+b)/2,new Vector3(width,(b-a).magnitude,width),color,Quaternion.FromToRotation(Vector3.up,b-a));}
            public void Cylinder(Vector3 center,float radius,float height,int color=0,int sides=8,Quaternion? rotation=null,float topRatio=1)
            {
                var q=rotation??Quaternion.identity;
                for(int i=0;i<sides;i++){float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;var p=new Vector3(Mathf.Cos(a)*radius,-height/2,Mathf.Sin(a)*radius);var r=new Vector3(Mathf.Cos(b)*radius,-height/2,Mathf.Sin(b)*radius);var t=new Vector3(p.x*topRatio,height/2,p.z*topRatio);var u=new Vector3(r.x*topRatio,height/2,r.z*topRatio);Quad(center+q*p,center+q*t,center+q*u,center+q*r,color);Tri(center+q*new Vector3(0,height/2,0),center+q*u,center+q*t,color);Tri(center+q*new Vector3(0,-height/2,0),center+q*p,center+q*r,color);}
            }
            public void Boulder(Vector3 center,Vector3 radius,int color,Quaternion? rotation=null)
            {
                float t=(1+Mathf.Sqrt(5))/2;Vector3[] v={new Vector3(-1,t,0),new Vector3(1,t,0),new Vector3(-1,-t,0),new Vector3(1,-t,0),new Vector3(0,-1,t),new Vector3(0,1,t),new Vector3(0,-1,-t),new Vector3(0,1,-t),new Vector3(t,0,-1),new Vector3(t,0,1),new Vector3(-t,0,-1),new Vector3(-t,0,1)};int[] f={0,11,5,0,5,1,0,1,7,0,7,10,0,10,11,1,5,9,5,11,4,11,10,2,10,7,6,7,1,8,3,9,4,3,4,2,3,2,6,3,6,8,3,8,9,4,9,5,2,4,11,6,2,10,8,6,7,9,8,1};var q=rotation??Quaternion.identity;for(int i=0;i<f.Length;i+=3)Tri(center+q*Vector3.Scale(v[f[i]].normalized,radius),center+q*Vector3.Scale(v[f[i+1]].normalized,radius),center+q*Vector3.Scale(v[f[i+2]].normalized,radius),color);
            }
            public Mesh Mesh(string name){var m=new Mesh{name=name};m.SetVertices(Vertices);m.SetUVs(0,uv);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();return m;}
        }
        public static Material[] CreatePalette(Shader shader)
        {
            Directory.CreateDirectory(Folder+"/Materials");Directory.CreateDirectory(Folder+"/Textures");var texture=new Texture2D(64,32,TextureFormat.RGBA32,false);
            for(int i=0;i<Swatches.Length;i++){ColorUtility.TryParseHtmlString("#"+Swatches[i],out var color);for(int y=0;y<8;y++)for(int x=0;x<8;x++)texture.SetPixel(i%8*8+x,i/8*8+y,color);}texture.Apply();string texturePath=Folder+"/Textures/visual-a-palette.png";File.WriteAllBytes(texturePath,texture.EncodeToPNG());UnityEngine.Object.DestroyImmediate(texture);AssetDatabase.ImportAsset(texturePath);var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);importer.mipmapEnabled=false;importer.filterMode=FilterMode.Point;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
            Material Material(string name,float smoothness){string path=Folder+"/Materials/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,path);}material.shader=shader;material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));material.SetColor("_BaseColor",Color.white);material.SetFloat("_Smoothness",smoothness);material.SetColor("_SpecColor",Color.black);material.enableInstancing=true;EditorUtility.SetDirty(material);return material;}
            var atlas=Material("VisualAAtlas",.05f);var water=Material("VisualAWater",.25f);return Enumerable.Range(0,11).Select(i=>i==6?water:atlas).ToArray();
        }
        private static Mesh SaveMesh(Mesh mesh,string name){string path=Folder+"/Meshes/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);return existing;}AssetDatabase.CreateAsset(mesh,path);return mesh;}
        private static void Limb(GameObject root,string name,Vector3 position,Vector3 size,Material material,int color)
        {var limb=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));limb.transform.SetParent(root.transform,false);limb.transform.localPosition=position;var mesh=new ModelMesh();mesh.Box(new Vector3(0,-size.y/2,0),size,color);limb.GetComponent<MeshFilter>().sharedMesh=SaveMesh(mesh.Mesh(name),name);limb.GetComponent<MeshRenderer>().sharedMaterial=material;}
        private static void Windows(ModelMesh m,float left,float bottom,float front,int count,int floors,float spacing=1.8f){for(int f=0;f<floors;f++)for(int k=0;k<count;k++){m.Box(new Vector3(left+k*spacing,bottom+f*2.3f,front),new Vector3(1.0f,1.0f,.08f),19);m.Box(new Vector3(left+k*spacing,bottom+f*2.3f-.56f,front-.03f),new Vector3(1.12f,.08f,.14f),4);}}
        private static void Wheels(ModelMesh m,int count=2){foreach(float x in new[]{-1.08f,1.08f})for(int k=0;k<count;k++){float z=count==2?-1.65f+k*3.3f:-1.8f+k*1.7f;m.Cylinder(new Vector3(x,.48f,z),.48f,.25f,20,8,Quaternion.Euler(0,0,90));m.Cylinder(new Vector3(x*1.02f,.48f,z),.22f,.27f,4,6,Quaternion.Euler(0,0,90));}}
        public static GameObject[] Build(Material[] palette)
        {
            Directory.CreateDirectory(Folder+"/Meshes");Directory.CreateDirectory(Folder+"/Prefabs");
            string[] names={"Camp","Warehouse","Bunkhouse","OreMine","Steelworks","Truck","ConstructionMachine","Worker","RecruitmentBus","Road","CargoMarker","Tree","Site","Frame","ExternalGate","OreMarker","CoalMarker","SteelMarker","BoardsMarker","TreeBroad","TreePine","RockA","RockB","RockC"};
            var result=new GameObject[names.Length];
            for(int i=0;i<names.Length;i++)
            {
                var m=new ModelMesh();var root=new GameObject(names[i]);
                if(i==0){foreach(float x in new[]{0f,5f}){m.Box(new Vector3(x,1.4f,4),new Vector3(4,2.8f,6));m.Box(new Vector3(x,2.88f,4),new Vector3(4.3f,.22f,6.25f),0);m.Box(new Vector3(x,1.2f,.94f),new Vector3(.9f,2.2f,.1f),1);Windows(m,x-1.1f,1.7f,.89f,1,1);}m.Box(new Vector3(4,.5f,-.5f),new Vector3(2,1,1.4f),22);}
                if(i==1)
                {
                    m.Box(new Vector3(2,2.3f,2),new Vector3(7.6f,4.6f,7.6f),2);m.Box(new Vector3(2,4.65f,2),new Vector3(8,.2f,8),0);
                    for(int k=0;k<3;k++){float x=-.45f+k*2.45f;m.Box(new Vector3(x,1.65f,-1.84f),new Vector3(1.9f,3.1f,.1f),19);m.Box(new Vector3(x,3.3f,-2.1f),new Vector3(2.2f,.2f,.8f),1);m.Box(new Vector3(x,.2f,-2.1f),new Vector3(2.2f,.35f,.8f),4);}
                    m.Box(new Vector3(2,4.9f,3.5f),new Vector3(3.8f,.25f,1),18);m.Box(new Vector3(5.9f,1.5f,3),new Vector3(.1f,2.7f,1),1);m.Box(new Vector3(6.4f,.6f,-.3f),new Vector3(.9f,1.2f,1),22);
                }
                if(i==2)
                {
                    m.Box(new Vector3(2,3.7f,2),new Vector3(7.6f,7.4f,7.6f),2);m.Box(new Vector3(2,7.5f,2),new Vector3(8,.25f,8),0);Windows(m,-.5f,1.6f,-1.84f,3,3,2.3f);
                    for(int f=0;f<3;f++){m.Box(new Vector3(2,2.4f*f+.22f,2),new Vector3(7.7f,.18f,7.7f),4);for(int s=0;s<7;s++)m.Box(new Vector3(5.95f,.18f+f*2.35f+s*.31f,4.8f-s*.65f),new Vector3(.8f,.15f,.7f),18);}m.Box(new Vector3(-1.8f,3.7f,2),new Vector3(.15f,7.2f,.4f),1);
                }
                if(i==3)
                {
                    m.Box(new Vector3(7,2.6f,6),new Vector3(4,5.2f,4),2);m.Box(new Vector3(7,5.3f,6),new Vector3(4.3f,.25f,4.3f),0);m.Cylinder(new Vector3(7,1.8f,6),1.6f,2.5f,18,6,null,.45f);
                    m.Beam(new Vector3(-1,1.1f,1),new Vector3(7,4.8f,6),1.15f,0);m.Beam(new Vector3(-1,1.7f,1),new Vector3(7,5.4f,6),.85f,18);
                    for(int n=0;n<4;n++){float t=n/3f;var p=Vector3.Lerp(new Vector3(-1,1.1f,1),new Vector3(7,4.8f,6),t);m.Beam(new Vector3(p.x,0,p.z),p,.22f,4);m.Box(p+new Vector3(0,.6f,0),new Vector3(1.3f,.1f,.12f),1);}
                    m.Boulder(new Vector3(2,.8f,7),new Vector3(3,1.8f,2.6f),3);m.Box(new Vector3(9.2f,1.3f,1.4f),new Vector3(2.2f,2.6f,3.8f),2);m.Box(new Vector3(9.2f,2.7f,1.4f),new Vector3(2.4f,.2f,4),0);Windows(m,9.2f,1.65f,-.54f,1,1);m.Box(new Vector3(7,4.2f,3.96f),new Vector3(2.5f,.35f,.12f),1);
                }
                if(i==4)
                {
                    m.Box(new Vector3(5,2.5f,5),new Vector3(8,5,7),2);m.Box(new Vector3(5,5.15f,5),new Vector3(8.4f,.35f,7.4f),0);m.Box(new Vector3(5,1.65f,1.45f),new Vector3(3.4f,3,.15f),0);m.Box(new Vector3(5,1.4f,1.3f),new Vector3(2.3f,1.8f,.12f),23);
                    foreach(float x in new[]{-.2f,2.2f}){m.Cylinder(new Vector3(x,5.8f,8.4f),.6f,11.6f,18,8);m.Cylinder(new Vector3(x,10.5f,8.4f),.62f,.8f,1,8);m.Cylinder(new Vector3(x,11.65f,8.4f),.74f,.25f,0,8);}
                    m.Cylinder(new Vector3(0,2.6f,2.2f),1.4f,4.8f,4,8);m.Cylinder(new Vector3(0,5.05f,2.2f),1.2f,.35f,18,8,null,.45f);
                    m.Beam(new Vector3(0,4.8f,2.2f),new Vector3(2.8f,4.8f,2.2f),.55f,18);m.Beam(new Vector3(2.8f,4.8f,2.2f),new Vector3(2.8f,3,2.2f),.55f,18);
                    for(int k=0;k<4;k++)m.Box(new Vector3(7.8f,1.8f+k*.65f,1.4f),new Vector3(1.4f,.3f,.12f),19);m.Box(new Vector3(5,4.5f,1.45f),new Vector3(7.5f,.35f,.15f),1);
                }
                if(i==5)
                {
                    m.Box(new Vector3(0,.8f,0),new Vector3(2.05f,.4f,5),0);m.Box(new Vector3(0,1.7f,1.55f),new Vector3(2.1f,1.9f,1.75f),2);m.Box(new Vector3(0,2.05f,2.44f),new Vector3(1.75f,.72f,.08f),19);m.Box(new Vector3(0,1.42f,2.48f),new Vector3(1.7f,.25f,.1f),0);foreach(float x in new[]{-.75f,.75f})m.Box(new Vector3(x,1.03f,2.5f),new Vector3(.35f,.18f,.1f),30);
                    m.Box(new Vector3(0,1.1f,-1.05f),new Vector3(2.12f,.25f,3.1f),18);foreach(float x in new[]{-1f,1f})m.Box(new Vector3(x,1.55f,-1.05f),new Vector3(.15f,.8f,3.1f),1);m.Box(new Vector3(0,1.55f,-2.55f),new Vector3(2,.8f,.15f),1);Wheels(m);
                }
                if(i==6)
                {
                    foreach(float x in new[]{-.95f,.95f})m.Box(new Vector3(x,.4f,0),new Vector3(.55f,.75f,3.6f),20);m.Box(new Vector3(0,1.1f,0),new Vector3(2.4f,.65f,2.7f),1);m.Box(new Vector3(-.55f,1.9f,.2f),new Vector3(1.2f,1.5f,1.5f),2);m.Box(new Vector3(-.55f,2.1f,1),new Vector3(.95f,.75f,.1f),19);m.Beam(new Vector3(.7f,1.3f,.5f),new Vector3(.7f,3.7f,2.2f),.4f,1);m.Beam(new Vector3(.7f,3.7f,2.2f),new Vector3(.7f,1.4f,3.5f),.3f,1);m.Box(new Vector3(.7f,.8f,3.6f),new Vector3(1.3f,.7f,.9f),0);
                }
                if(i==7)
                {
                    m.Box(new Vector3(0,1.1f,0),new Vector3(.52f,.64f,.34f),1);m.Box(new Vector3(0,1.6f,0),new Vector3(.32f,.34f,.32f),21);m.Cylinder(new Vector3(0,1.81f,0),.23f,.12f,2,8,null,.8f);m.Box(new Vector3(0,1.1f,.18f),new Vector3(.46f,.08f,.03f),30);
                    Limb(root,"LeftLeg",new Vector3(-.15f,.78f,0),new Vector3(.2f,.72f,.23f),palette[0],0);Limb(root,"RightLeg",new Vector3(.15f,.78f,0),new Vector3(.2f,.72f,.23f),palette[0],0);Limb(root,"LeftArm",new Vector3(-.34f,1.36f,0),new Vector3(.16f,.58f,.2f),palette[0],18);Limb(root,"RightArm",new Vector3(.34f,1.36f,0),new Vector3(.16f,.58f,.2f),palette[0],18);
                }
                if(i==8){m.Box(new Vector3(0,1.55f,0),new Vector3(2.1f,2.2f,6.2f),2);m.Box(new Vector3(0,2.8f,0),new Vector3(2.18f,.2f,6.3f),0);foreach(float x in new[]{-1.06f,1.06f})for(int k=0;k<5;k++)m.Box(new Vector3(x,1.9f,-2.25f+k*1.05f),new Vector3(.05f,.8f,.85f),19);m.Box(new Vector3(0,2,3.14f),new Vector3(1.8f,.9f,.05f),19);m.Box(new Vector3(0,1,3.16f),new Vector3(2,.25f,.05f),1);Wheels(m);}
                if(i==9){m.Box(new Vector3(0,.035f,0),new Vector3(4,.07f,3.4f),9);m.Box(new Vector3(0,.079f,0),new Vector3(1.7f,.012f,.07f),30);}
                if(i==10){m.Box(new Vector3(0,.45f,0),new Vector3(.9f,.9f,.9f),22);m.Box(new Vector3(0,.45f,.46f),new Vector3(.12f,.92f,.04f),18);}
                if(i==11||i==19||i==20)
                {
                    int variant=i==11?0:i==19?1:2;m.Cylinder(new Vector3(0,1.2f,0),.19f,2.4f,11,6,null,.7f);
                    if(variant==2){for(int c=0;c<3;c++)m.Boulder(new Vector3(0,2+c*1.15f,0),new Vector3(1.45f-c*.32f,1.6f,1.35f-c*.29f),c%2==0?8:12,Quaternion.Euler(0,c*32,0));}
                    else{m.Boulder(new Vector3(0,3.2f,0),new Vector3(1.7f,2,1.6f),8);m.Boulder(new Vector3(-.95f,2.8f,.2f),new Vector3(1.15f,1.35f,1.2f),12);m.Boulder(new Vector3(.9f,3.1f,.2f),new Vector3(1.2f,1.45f,1.2f),variant==1?13:8);m.Boulder(new Vector3(.15f,3.8f,-.7f),new Vector3(1.1f,1.35f,1.2f),13);}
                }
                if(i==12||i==13)
                {
                    m.Box(new Vector3(0,.08f,0),new Vector3(3.8f,.16f,3.8f),27);foreach(float x in new[]{-1.7f,1.7f})foreach(float z in new[]{-1.7f,1.7f})m.Box(new Vector3(x,1.9f,z),new Vector3(.12f,3.8f,.12f),18);
                    foreach(float z in new[]{-1.7f,1.7f})m.Box(new Vector3(0,3.8f,z),new Vector3(3.6f,.16f,.16f),1);
                    if(i==13){m.Box(new Vector3(0,3.9f,0),new Vector3(3.8f,.16f,3.8f),0);m.Box(new Vector3(0,1.9f,1.75f),new Vector3(3.6f,3.6f,.12f),2);m.Box(new Vector3(-1.75f,1.9f,0),new Vector3(.12f,3.6f,3.6f),2);}
                    m.Box(new Vector3(.8f,.35f,-.5f),new Vector3(.8f,.5f,1.1f),22);
                }
                if(i==14){m.Box(new Vector3(-2,1.45f,3),new Vector3(3,2.9f,3),2);m.Box(new Vector3(-2,3,3),new Vector3(3.3f,.2f,3.3f),0);Windows(m,-2,1.9f,1.46f,1,1);foreach(float z in new[]{-2.5f,2.5f})m.Box(new Vector3(0,1,z),new Vector3(.45f,2,.45f),18);m.Box(new Vector3(0,1.9f,0),new Vector3(.18f,.2f,5.6f),2);for(int k=0;k<4;k++)m.Box(new Vector3(0,1.91f,-2+k*1.2f),new Vector3(.22f,.22f,.5f),1);}
                if(i==15||i==16){for(int k=0;k<3;k++)m.Boulder(new Vector3((k-1)*.45f,.25f,k%2*.35f),new Vector3(.5f,.45f,.45f),i==15?3:20,Quaternion.Euler(0,k*45,0));}
                if(i==17){for(int k=0;k<3;k++)m.Box(new Vector3(0,.15f+k*.26f,0),new Vector3(1.5f,.2f,.5f),k%2==0?4:18);}
                if(i==18){for(int k=0;k<4;k++)m.Box(new Vector3(k%2*.43f,.12f+k/2*.22f,0),new Vector3(.38f,.18f,1.7f),22);}
                if(i>=21){int v=i-21;m.Boulder(new Vector3(0,.8f,0),new Vector3(1.4f+v*.2f,1.7f-v*.25f,1.5f),v%2==0?7:16,Quaternion.Euler(0,v*39,15));m.Boulder(new Vector3(1,.3f,.5f),new Vector3(1,.8f,1.1f),27);}
                var mesh=SaveMesh(m.Mesh(names[i]),names[i]);root.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=palette[0];var collider=root.AddComponent<BoxCollider>();collider.center=mesh.bounds.center;collider.size=mesh.bounds.size+Vector3.one*.08f;
                if(i==5||i==7){var cargo=new GameObject("Cargo",typeof(MeshFilter),typeof(MeshRenderer));cargo.transform.SetParent(root.transform,false);var crate=new ModelMesh();crate.Box(Vector3.zero,Vector3.one*(i==7?.36f:1.2f),22);cargo.GetComponent<MeshFilter>().sharedMesh=SaveMesh(crate.Mesh(names[i]+"Cargo"),names[i]+"Cargo");cargo.GetComponent<MeshRenderer>().sharedMaterial=palette[0];cargo.transform.localPosition=i==7?new Vector3(0,1.1f,.4f):new Vector3(0,1.8f,-1);}
                if(i<=6||i==8||i==14)
                {
                    var low=new ModelMesh();var bounds=mesh.bounds;low.Box(new Vector3(bounds.center.x,bounds.min.y+bounds.size.y*.35f,bounds.center.z),new Vector3(bounds.size.x,bounds.size.y*.7f,bounds.size.z),i==3?18:2);if(i==4)low.Cylinder(new Vector3(0,5.8f,8.4f),.65f,11.6f,18,6);
                    var child=new GameObject("LOD1",typeof(MeshFilter),typeof(MeshRenderer));child.transform.SetParent(root.transform,false);child.GetComponent<MeshFilter>().sharedMesh=SaveMesh(low.Mesh(names[i]+"LOD1"),names[i]+"LOD1");var lowRenderer=child.GetComponent<MeshRenderer>();lowRenderer.sharedMaterial=palette[0];var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.015f,new Renderer[]{renderer}),new LOD(.002f,new Renderer[]{lowRenderer})});lod.RecalculateBounds();
                }
                result[i]=PrefabUtility.SaveAsPrefabAsset(root,Folder+"/Prefabs/"+names[i]+".prefab");UnityEngine.Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();return result;
        }
    }
}
