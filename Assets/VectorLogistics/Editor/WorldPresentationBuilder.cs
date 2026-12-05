using System.IO;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    public static class WorldPresentationBuilder
    {
        public static void Build(M0Content content)
        {
            const string root="Assets/VectorLogistics/Content/Presentation";Directory.CreateDirectory(root);AssetDatabase.Refresh();
            string path=root+"/DayNight.asset";var profile=AssetDatabase.LoadAssetAtPath<DayNightProfile>(path);
            if(profile==null){profile=ScriptableObject.CreateInstance<DayNightProfile>();AssetDatabase.CreateAsset(profile,path);}content.DayNight=profile;
            Material Material(string name,string shader)
            {
                string materialPath=root+"/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                var code=Shader.Find(shader);if(code==null)throw new System.InvalidOperationException("Missing shader: "+shader);
                if(material==null){material=new Material(code);AssetDatabase.CreateAsset(material,materialPath);}material.shader=code;EditorUtility.SetDirty(material);return material;
            }
            content.BoundaryMaterial=Material("WorldBoundary","VectorLogistics/WorldOverlay");
            content.PerimeterMaterial=Material("WorldPerimeter","VectorLogistics/WorldFence");
            content.PreviewMaterial=Material("BuildingSilhouette","VectorLogistics/BuildingSilhouette");
            content.ActivityMaterial=Material("ActivityMist","VectorLogistics/ActivityMist");
            content.ApplicationIcon=AppIconBuilder.Build();
        }
    }
}
