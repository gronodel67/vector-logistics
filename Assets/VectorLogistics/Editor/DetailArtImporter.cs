using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Editor
{
    // Blender's explicit metre/Y-up interchange keeps material UVs and limb pivots stable.
    public static class DetailArtImporter
    {
        [Serializable]public sealed class Part {public string name,parent;public float[] pivot,vertices,normals,uv,colors;public int[] triangles;}
        [Serializable]public sealed class Level {public Part[] parts;public int triangles;}
        [Serializable]public sealed class Model {public string name;public int version;public Level[] lods;}
        const string Root="Assets/VectorLogistics/Art";
        static Bounds[] Solids(Model model)
        {
            var boxes=new System.Collections.Generic.List<Bounds>();
            foreach(var part in model.lods[0].parts)
            {
                int count=part.vertices.Length/3;var parent=new int[count];for(int i=0;i<count;i++)parent[i]=i;
                int Find(int i){while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;}
                void Join(int a,int b){a=Find(a);b=Find(b);if(a!=b)parent[b]=a;}
                var positions=new System.Collections.Generic.Dictionary<(int,int,int),int>();
                for(int i=0;i<count;i++){var key=(Mathf.RoundToInt(part.vertices[i*3]*10000),Mathf.RoundToInt(part.vertices[i*3+1]*10000),Mathf.RoundToInt(part.vertices[i*3+2]*10000));if(positions.TryGetValue(key,out int other))Join(i,other);else positions[key]=i;}
                for(int i=0;i<part.triangles.Length;i+=3){Join(part.triangles[i],part.triangles[i+1]);Join(part.triangles[i],part.triangles[i+2]);}
                var groups=new System.Collections.Generic.Dictionary<int,Bounds>();
                for(int i=0;i<count;i++){int key=Find(i);var point=new Vector3(part.vertices[i*3],part.vertices[i*3+1],part.vertices[i*3+2]);if(model.name=="ExternalGate"&&part.name=="Barrier")point=Quaternion.Euler(-90,0,0)*point;var p=point+new Vector3(part.pivot[0],part.pivot[1],part.pivot[2]);if(groups.TryGetValue(key,out var bounds)){bounds.Encapsulate(p);groups[key]=bounds;}else groups[key]=new Bounds(p,Vector3.zero);}
                boxes.AddRange(groups.Values.Where(b=>b.max.y>.22f&&b.size.x>.025f&&b.size.z>.025f));
            }
            return boxes.Where((box,index)=>!boxes.Where((other,j)=>j!=index).Any(other=>other.Contains(box.min)&&other.Contains(box.max)&&(other.size.sqrMagnitude>box.size.sqrMagnitude+.0001f))).ToArray();
        }
        public static void GroundDetail(Material terrain)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color32[size * size];
            var relief = new float[pixels.Length];
            float Lattice(int x, int y, int salt)
            {
                unchecked
                {
                    uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
                    h = (h ^ (h >> 13)) * 1274126177;
                    return ((h ^ (h >> 16)) & 65535) / 65535f;
                }
            }
            float TileNoise(int x, int y, int columns, int rows, int salt)
            {
                float u = x * columns / (float)size, v = y * rows / (float)size;
                int ix = (int)u, iy = (int)v;
                float dx = Mathf.SmoothStep(0, 1, u - ix), dy = Mathf.SmoothStep(0, 1, v - iy);
                int nextX = (ix + 1) % columns, nextY = (iy + 1) % rows;
                return Mathf.Lerp(Mathf.Lerp(Lattice(ix, iy, salt), Lattice(nextX, iy, salt), dx),
                    Mathf.Lerp(Lattice(ix, nextY, salt), Lattice(nextX, nextY, salt), dx), dy);
            }
            byte Pack(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                int index = y * size + x;
                float patch = TileNoise(x, y, 6, 5, 1) * .76f + TileNoise(x, y, 17, 19, 2) * .24f;
                float tufts = TileNoise(x, y, 24, 43, 3);
                float grit = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .92f, TileNoise(x, y, 49, 56, 4)));
                relief[index] = tufts * .60f + grit * .25f + Lattice(x, y, 5) * .15f;
                pixels[index] = new Color32(Pack(patch), Pack(relief[index]), 0, 0);
            }
            // Central differences wrap around both edges. B/A encode the signed relief gradient.
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                int index = y * size + x;
                float dx = relief[y * size + (x + 1) % size] - relief[y * size + (x + size - 1) % size];
                float dy = relief[((y + 1) % size) * size + x] - relief[((y + size - 1) % size) * size + x];
                pixels[index].b = Pack(.5f + dx);
                pixels[index].a = Pack(.5f + dy);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            string path = Root + "/Textures/ground-grain.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.anisoLevel = 2;
            importer.SaveAndReimport();
            terrain.SetTexture("_DetailMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }
        static Mesh Save(Part p,string name)
        {
            var mesh=new Mesh{name=name};int count=p.vertices.Length/3;var vertices=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];var colors=new Color[count];
            for(int i=0;i<count;i++){vertices[i]=new Vector3(p.vertices[i*3],p.vertices[i*3+1],p.vertices[i*3+2]);normals[i]=new Vector3(p.normals[i*3],p.normals[i*3+1],p.normals[i*3+2]);uv[i]=new Vector2(p.uv[i*2],p.uv[i*2+1]);colors[i]=new Color(p.colors[i*4],p.colors[i*4+1],p.colors[i*4+2],p.colors[i*4+3]);}
            mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.colors=colors;mesh.triangles=p.triangles;mesh.RecalculateBounds();
            string path=Root+"/Meshes/"+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old==null){AssetDatabase.CreateAsset(mesh,path);return mesh;}EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);return old;
        }
        public static GameObject[] Build(Material[] palette)
        {
            Directory.CreateDirectory(Root+"/Meshes");Directory.CreateDirectory(Root+"/Prefabs");
            string[] names={"Camp","Warehouse","Bunkhouse","OreMine","Steelworks","Truck","ConstructionMachine","Worker","RecruitmentBus","Road","CargoMarker","Tree","Site","Frame","ExternalGate","OreMarker","CoalMarker","SteelMarker","BoardsMarker","TreeBroad","TreePine","RockA","RockB","RockC","TreeLarch","TreeAspen","TreeWillow","Grass","DryGrass","Clover","Fern","Flowers","Reeds","Shrub","Pebbles","WorkerB","WarehouseSite","WarehouseFrame","BunkhouseSite","BunkhouseFrame","OreMineSite","OreMineFrame","SteelworksSite","SteelworksFrame"};
            var foliage=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/VisualFoliage.mat");if(foliage==null){foliage=new Material(Shader.Find("VectorLogistics/Foliage"));AssetDatabase.CreateAsset(foliage,Root+"/Materials/VisualFoliage.mat");}foliage.shader=Shader.Find("VectorLogistics/Foliage");foliage.SetTexture("_BaseMap",palette[0].GetTexture("_BaseMap"));foliage.enableInstancing=true;EditorUtility.SetDirty(foliage);
            var output=new GameObject[names.Length];
            for(int index=0;index<names.Length;index++)
            {
                string name=names[index];string path=Root+"/DetailModels/"+name+".json";if(!File.Exists(path))throw new FileNotFoundException("Run art-source/detail-pass/generate.py in Blender MCP",path);
                var model=JsonUtility.FromJson<Model>(File.ReadAllText(path));if(model.version!=1||model.lods.Length!=3)throw new InvalidDataException(path);
                var root=new GameObject(name);var levels=new LOD[3];bool plant=name.StartsWith("Tree")||index>=27&&index<=33;var material=plant?foliage:palette[0];
                for(int lod=0;lod<3;lod++)
                {
                    var renderers=new System.Collections.Generic.List<Renderer>();
                    foreach(var part in model.lods[lod].parts)
                    {
                        GameObject node=lod==0&&part.name=="Body"?root:new GameObject((lod==0?"":"LOD"+lod+"_")+part.name);
                        if(node!=root){node.transform.SetParent(root.transform,false);node.transform.localPosition=new Vector3(part.pivot[0],part.pivot[1],part.pivot[2]);}
                        if(name=="ExternalGate"&&part.name=="Barrier")node.transform.localRotation=Quaternion.Euler(-90,0,0);
                        node.AddComponent<MeshFilter>().sharedMesh=Save(part,name+"_LOD"+lod+"_"+part.name);var renderer=node.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderers.Add(renderer);
                    }
                    // Interchange pivots are global bind coordinates. Parent after all nodes exist.
                    string prefix=lod==0?"":"LOD"+lod+"_";
                    var nodes=model.lods[lod].parts.Where(p=>p.name!="Body").ToDictionary(p=>p.name,p=>root.transform.Find(prefix+p.name));
                    foreach(var part in model.lods[lod].parts)if(!string.IsNullOrEmpty(part.parent))
                    {
                        var node=nodes[part.name];var parent=nodes[part.parent];
                        node.SetParent(parent,true);
                    }
                    levels[lod]=new LOD(lod==0?.085f:lod==1?.025f:.002f,renderers.ToArray());
                }
                var group=root.AddComponent<LODGroup>();group.SetLODs(levels);group.RecalculateBounds();
                var bounds=root.GetComponent<MeshFilter>().sharedMesh.bounds;
                foreach(var renderer in levels.SelectMany(level=>level.renderers))bounds.Encapsulate(renderer.bounds);
                if(name=="Truck"||name=="RecruitmentBus")bounds.Encapsulate(new Vector3(0,0,0));
                // Conservative sweep envelopes include the full articulated pose and cargo.
                if(name.StartsWith("Worker"))bounds=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
                if(name=="Truck")bounds.Encapsulate(new Bounds(new Vector3(0,1.25f,-1.6f),new Vector3(1.4f,1.5f,.8f)));
                if(name=="ConstructionMachine")bounds.Expand(new Vector3(.04f,.5f,.5f));
                var collider=root.AddComponent<BoxCollider>();collider.center=bounds.center;collider.size=bounds.size+Vector3.one*.03f;
                var geometry=root.AddComponent<VisualGeometry>();geometry.ModelName=name;geometry.Solids=Solids(model);geometry.Body=bounds;
                if(index==5||index==7||index==35){var cargo=new GameObject("Cargo",typeof(MeshFilter),typeof(MeshRenderer));cargo.transform.SetParent(root.transform,false);cargo.transform.localPosition=index==5?new Vector3(0,.985f,-.6f):new Vector3(0,1.05f,.36f);cargo.transform.localScale=Vector3.one*(index==5?.65f:.25f);cargo.GetComponent<MeshRenderer>().sharedMaterial=palette[0];cargo.SetActive(false);}
                output[index]=PrefabUtility.SaveAsPrefabAsset(root,Root+"/Prefabs/"+name+".prefab");UnityEngine.Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();return output;
        }
    }
}
