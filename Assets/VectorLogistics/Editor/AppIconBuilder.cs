using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace VectorLogistics.Editor
{
    public static class AppIconBuilder
    {
        [Serializable]private sealed class Design {public string background,coral,accent;public float radius;public float[] left,right;}
        private static bool Inside(Vector2 p,float[] points)
        {
            float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
            var a=new Vector2(points[0],points[1]);var b=new Vector2(points[2],points[3]);var c=new Vector2(points[4],points[5]);
            float x=Cross(b-a,p-a),y=Cross(c-b,p-b),z=Cross(a-c,p-c);return x>=0&&y>=0&&z>=0||x<=0&&y<=0&&z<=0;
        }
        private static Design ReadDesign() => JsonUtility.FromJson<Design>(File.ReadAllText("art-source/app-icon/icon.json"));

        private static float EdgeDistance(Vector2 point,float[] triangle)
        {
            float nearest=float.PositiveInfinity;
            for(int i=0;i<3;i++)
            {
                int next=(i+1)%3;
                var a=new Vector2(triangle[2*i],triangle[2*i+1]);
                var b=new Vector2(triangle[2*next],triangle[2*next+1]);
                var edge=b-a;
                var delta=point-a;
                var closest=edge*Mathf.Clamp01(Vector2.Dot(delta,edge)/edge.sqrMagnitude);
                nearest=Mathf.Min(nearest,(delta-closest).sqrMagnitude);
            }
            return Mathf.Sqrt(nearest);
        }

        private static byte[] Render(Design design,int size,bool badge)
        {
            ColorUtility.TryParseHtmlString("#"+design.background,out var background);
            ColorUtility.TryParseHtmlString("#"+design.coral,out var coral);
            ColorUtility.TryParseHtmlString("#"+design.accent,out var accent);
            var pixels=new Color32[size*size];
            const int samples=4;
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                var sum=Color.clear;
                for(int sample=0;sample<samples;sample++)
                {
                    var p=new Vector2((x+(sample%2+.5f)/2)*48/size,(y+(sample/2+.5f)/2)*48/size);
                    float dx=Mathf.Max(design.radius-p.x,p.x-(48-design.radius)),dy=Mathf.Max(design.radius-p.y,p.y-(48-design.radius));
                    Color color=badge&&new Vector2(Mathf.Max(0,dx),Mathf.Max(0,dy)).magnitude<=design.radius?background:Color.clear;
                    if(Inside(p,design.right))color=accent;
                    else if(Inside(p,design.left))color=coral;
                    else if(!badge)
                    {
                        float left=EdgeDistance(p,design.left),right=EdgeDistance(p,design.right);
                        float weight=Mathf.Clamp01(1-Mathf.Min(left,right)/3.6f);
                        color=left<right?coral:accent;
                        color.a=.105f*weight*weight;
                    }
                    sum+=color/samples;
                }
                pixels[(size-1-y)*size+x]=sum;
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            texture.SetPixels32(pixels);texture.Apply();
            byte[] bytes=texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);
            return bytes;
        }

        public static Sprite BuildSplashMark(string path)
        {
            File.WriteAllBytes(path,Render(ReadDesign(),512,false));
            AssetDatabase.ImportAsset(path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.mipmapEnabled=false;
            importer.alphaIsTransparency=true;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        public static Texture2D Build()
        {
            const string root="Assets/VectorLogistics/UI/AppIcon";Directory.CreateDirectory(root);
            var design=ReadDesign();
            var sizes=new[]{16,24,32,48,64,128,256,512,1024};var pngs=new System.Collections.Generic.Dictionary<int,byte[]>();
            foreach(int size in sizes)
            {
                byte[] bytes=Render(design,size,true);pngs[size]=bytes;
                string path=root+"/vector-logistics-"+size+".png";File.WriteAllBytes(path,bytes);AssetDatabase.ImportAsset(path);
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=1024;importer.SaveAndReimport();
            }
            using(var stream=File.Create(root+"/vector-logistics.ico"))using(var writer=new BinaryWriter(stream))
            {
                int[] entries=sizes.Where(x=>x<=256).ToArray();writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)entries.Length);int offset=6+entries.Length*16;
                foreach(int size in entries){writer.Write((byte)(size==256?0:size));writer.Write((byte)(size==256?0:size));writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(pngs[size].Length);writer.Write(offset);offset+=pngs[size].Length;}
                foreach(int size in entries)writer.Write(pngs[size]);
            }
            AssetDatabase.Refresh();Texture2D Load(int size)=>AssetDatabase.LoadAssetAtPath<Texture2D>(root+"/vector-logistics-"+size+".png");
            foreach(var target in new[]{NamedBuildTarget.Unknown,NamedBuildTarget.Standalone})
            {
                int[] required=PlayerSettings.GetIconSizes(target,IconKind.Any);
                var textures=required.Select(size=>Load(sizes.Where(x=>x>=size).DefaultIfEmpty(1024).First())).ToArray();
                if(required.Length==0&&target==NamedBuildTarget.Unknown)textures=new[]{Load(1024)};
                PlayerSettings.SetIcons(target,textures,IconKind.Any);
            }
            return Load(1024);
        }
    }
}
