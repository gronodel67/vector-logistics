using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Editor
{
    public static class ArtReportBuilder
    {
        public static void Export(M0Content content)
        {
            Directory.CreateDirectory("out/M0/evidence/content");
            var models=content.Models.Select(model=>new{name=model.name,path=AssetDatabase.GetAssetPath(model),lods=model.GetComponent<LODGroup>().GetLODs().Select((lod,index)=>new{level=index,triangles=lod.renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3),vertices=lod.renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount)}).ToArray(),materials=model.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials).Distinct().Count(),bounds=model.GetComponent<MeshFilter>().sharedMesh.bounds.size.ToString()}).ToArray();
            File.WriteAllText("out/M0/evidence/content/art-budgets.json",SystemJson.Write(new{models,icons=content.ActionIcons.Length,fontAtlas=content.Font.atlasWidth+"x"+content.Font.atlasHeight,iconAtlas="512x512",paletteAtlas="64x32",worldMaterials=content.Palette.Distinct().Count()+2,modelAuthoring="original Blender MCP models; editable .blend + reproducible Python + explicit mesh interchange",humanReadabilityReview="pending owner; actual runtime screenshots supplied"}));
            foreach(var model in models){int lowBudget=model.name.StartsWith("Tree")?200:model.name.StartsWith("Worker")?400:model.name=="Truck"?1500:2000;if(model.lods[1].triangles>lowBudget)throw new System.InvalidOperationException("Low LOD budget exceeded: "+model.name);if(model.lods[0].triangles>4000)throw new System.InvalidOperationException("Detail LOD budget exceeded: "+model.name);}
            float Contrast(Color a,Color b){float L(Color c)=>0.2126f*Mathf.GammaToLinearSpace(c.r)+0.7152f*Mathf.GammaToLinearSpace(c.g)+0.0722f*Mathf.GammaToLinearSpace(c.b);float x=L(a),y=L(b);return (Mathf.Max(x,y)+0.05f)/(Mathf.Min(x,y)+0.05f);}
            var pairs=new[]{new{name="text/surface",ratio=Contrast(UiTheme.Text,UiTheme.Surface)},new{name="muted/surface",ratio=Contrast(UiTheme.Muted,UiTheme.Surface)},new{name="text/raised",ratio=Contrast(UiTheme.Text,UiTheme.Raised)},new{name="ink/accent",ratio=Contrast(UiFactory.Ink,UiFactory.Accent)}};
            if(pairs.Any(x=>x.ratio<4.5f))throw new System.InvalidOperationException("Text contrast below 4.5");File.WriteAllText("out/M0/evidence/content/contrast.json",SystemJson.Write(pairs));
        }
    }
}
