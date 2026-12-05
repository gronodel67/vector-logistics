using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Runtime;
namespace VectorLogistics.Editor
{
    public static class UiKitBuilder
    {
        public static Sprite[] Build(TMPro.TMP_FontAsset font)
        {
            string root=ContentBuilder.Root+"/UI/Icons";Directory.CreateDirectory(root);IconLibrary.Generate();string path=root+"/visual-a-icons.png";File.WriteAllBytes(path,IconLibrary.Atlas.EncodeToPNG());AssetDatabase.ImportAsset(path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Multiple;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.filterMode=FilterMode.Bilinear;importer.spritePixelsPerUnit=64;importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.spritesheet=Enumerable.Range(0,(int)UiIcon.Auto).Select(i=>new SpriteMetaData{name=((UiIcon)i).ToString(),rect=new Rect(i%8*64,i/8*64,64,64),pivot=new Vector2(.5f,.5f),alignment=9}).ToArray();importer.SaveAndReimport();
            // The legacy SpriteMetaData API leaves newly appended sprite IDs at zero.
            // Pin only the two new entries; preserve every historical sprite/GUID.
            string metadata=File.ReadAllText(path+".meta");
            foreach(var entry in new[]{new{name="Sun",id="589120900010054",guid="28f621fe45fb4ac2be8eae20a8157951"},new{name="Moon",id="589120900010055",guid="75e3812ab0484bf0bf653a0b61049a17"}})
            {
                metadata=Regex.Replace(metadata,"(name: "+entry.name+@"\r?\n.*?spriteID: )[^\r\n]+",m=>m.Groups[1].Value+entry.guid,RegexOptions.Singleline);
                metadata=Regex.Replace(metadata,"(name: "+entry.name+@"\r?\n.*?internalID: )-?\d+",m=>m.Groups[1].Value+entry.id,RegexOptions.Singleline);
                metadata=Regex.Replace(metadata,"^(      "+entry.name+@": )-?\d+",m=>m.Groups[1].Value+entry.id,RegexOptions.Multiline);
            }
            File.WriteAllText(path+".meta",metadata);AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
            var all=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();var result=Enumerable.Range(0,(int)UiIcon.Auto).Select(i=>all.Single(s=>s.name==((UiIcon)i).ToString())).ToArray();IconLibrary.Configure(result);
            foreach(var icon in result)if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon,out string iconGuid,out long localId)||localId==0)throw new System.InvalidOperationException("Unstable icon reference: "+icon.name);
            Directory.CreateDirectory(ContentBuilder.Root+"/UI/Prefabs");var kit=new GameObject("Visual A UI Kit",typeof(RectTransform),typeof(Canvas));var ui=new UiFactory(font);var column=ui.Column(kit.transform);
            var catalog=new LocalizationCatalog(File.ReadAllText(ContentBuilder.Root+"/Content/Localization/ru.json"));ui.Catalog=catalog;string[] keys={"kit.normal","kit.hover","kit.pressed","kit.disabled","kit.focus"};
            for(int i=0;i<keys.Length;i++)ui.Button(column,catalog.Text(keys[i]),()=>{},i!=3,i==4,UiIcon.Steel);ui.Progress(column,.6f);var list=ui.Box(kit.transform,"List",UiTheme.Surface);list.sizeDelta=new Vector2(360,200);ui.Label(ui.Scroll(list),catalog.Text("ui.empty"));
            PrefabUtility.SaveAsPrefabAsset(kit,ContentBuilder.Root+"/UI/Prefabs/M0UIKit.prefab");PrefabUtility.SaveAsPrefabAsset(kit,ContentBuilder.Root+"/UI/Prefabs/M0Screens.prefab");Object.DestroyImmediate(kit);
            var buttonRoot=new GameObject("Button source",typeof(RectTransform));var button=ui.Button(buttonRoot.transform,catalog.Text("route.apply"),()=>{},true,true,UiIcon.Check);PrefabUtility.SaveAsPrefabAsset(button.gameObject,ContentBuilder.Root+"/UI/Prefabs/ActionButton.prefab");Object.DestroyImmediate(buttonRoot);return result;
        }
    }
}
