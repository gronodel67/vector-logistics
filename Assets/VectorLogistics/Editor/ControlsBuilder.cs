using System.IO;
using System;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
namespace VectorLogistics.Editor
{
    public static class ControlsBuilder
    {
        public static InputActionAsset Build()
        {
            string path=ContentBuilder.Root+"/Content/M0Controls.inputactions";var asset=ScriptableObject.CreateInstance<InputActionAsset>();asset.name="M0Controls";var map=new InputActionMap("Director");asset.AddActionMap(map);
            var pan=map.AddAction("Pan",InputActionType.Value);pan.AddCompositeBinding("2DVector").With("Up","<Keyboard>/w").With("Down","<Keyboard>/s").With("Left","<Keyboard>/a").With("Right","<Keyboard>/d");pan.AddCompositeBinding("2DVector").With("Up","<Keyboard>/upArrow").With("Down","<Keyboard>/downArrow").With("Left","<Keyboard>/leftArrow").With("Right","<Keyboard>/rightArrow");
            var rotate=map.AddAction("Rotate",InputActionType.Value);rotate.AddCompositeBinding("1DAxis").With("Negative","<Keyboard>/q").With("Positive","<Keyboard>/e");
            map.AddAction("Zoom",InputActionType.Value,"<Mouse>/scroll/y");map.AddAction("Orbit",InputActionType.Button,"<Mouse>/middleButton");map.AddAction("PointerDelta",InputActionType.Value,"<Mouse>/delta");
            string[] names={"Pause","Speed1","Speed2","Speed4","OpenBuild","Confirm","Cancel","Save","RotateBuilding"};string[] keys={"space","1","2","4","b","enter","escape","f5","r"};for(int i=0;i<names.Length;i++)map.AddAction(names[i],InputActionType.Button,"<Keyboard>/"+keys[i]);
            map.AddAction("Drag",InputActionType.Button,"<Mouse>/rightButton");
            map.AddAction("Interact",InputActionType.Button,"<Mouse>/leftButton");
            map.AddAction("FrameOverlay",InputActionType.Button,"<Keyboard>/f3");
            map.AddAction("ZoomIn",InputActionType.Button).AddBinding("");
            map.AddAction("ZoomOut",InputActionType.Button).AddBinding("");
            var json=JObject.Parse(asset.ToJson());
            // Input System assigns random IDs on construction; stable source
            // paths keep fresh target builds on identical content inputs.
            using(var sha=SHA256.Create())foreach(var property in json.Descendants().OfType<JProperty>().Where(x=>x.Name=="id").ToArray())property.Value=new Guid(sha.ComputeHash(Encoding.UTF8.GetBytes("M0Controls/v1/"+property.Path)).Take(16).ToArray()).ToString();
            File.WriteAllText(path,json.ToString().Replace("\r\n","\n"));UnityEngine.Object.DestroyImmediate(asset);AssetDatabase.ImportAsset(path);return AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
        }
    }
}
