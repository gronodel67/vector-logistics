using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    internal static class StartupSplashBuilder
    {
        public const string ScenePath=ContentBuilder.Root+"/Scenes/Startup.unity";
        public const string MarkPath=ContentBuilder.Root+"/UI/Startup/vector-logistics-mark.png";
        public const string StudioPath=ContentBuilder.Root+"/UI/Startup/leocallidus-games.svg";
        public const string JinglePath="Assets/sounds/loading_jingle_01.ogg";
        public const string ArtworkPath=ContentBuilder.Root+"/Runtime/UI/StartupArtwork.shader";
        public static readonly string[] AssetPaths={MarkPath,StudioPath,JinglePath,ArtworkPath};

        public static EditorBuildSettingsScene Build(M0Content content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkPath));
            var mark=AppIconBuilder.BuildSplashMark(MarkPath);
            var studio=AssetDatabase.LoadAssetAtPath<Sprite>(StudioPath);
            var jingle=AssetDatabase.LoadAssetAtPath<AudioClip>(JinglePath);
            var artwork=AssetDatabase.LoadAssetAtPath<Shader>(ArtworkPath);
            if(mark==null||studio==null||jingle==null||artwork==null)
                throw new InvalidOperationException("The startup logo, studio signature, jingle and shader are required.");

            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var splash=new GameObject("Startup splash",typeof(RectTransform),typeof(StartupSplash)).GetComponent<StartupSplash>();
            splash.Mark=mark;
            splash.Studio=studio;
            splash.Jingle=jingle;
            splash.Mixer=content.Mixer;
            splash.Artwork=artwork;
            splash.Font=content.Font;
            splash.Russian=content.Russian;
            splash.English=content.English;
            if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new IOException("Startup scene save failed.");

            PlayerSettings.SplashScreen.show=true;
            PlayerSettings.SplashScreen.showUnityLogo=true;
            PlayerSettings.SplashScreen.drawMode=PlayerSettings.SplashScreen.DrawMode.UnityLogoBelow;
            PlayerSettings.SplashScreen.unityLogoStyle=PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
            PlayerSettings.SplashScreen.animationMode=PlayerSettings.SplashScreen.AnimationMode.Static;
            PlayerSettings.SplashScreen.backgroundColor=UiTheme.Hex("060B18");
            PlayerSettings.SplashScreen.overlayOpacity=.5f;
            PlayerSettings.SplashScreen.logos=new[]{PlayerSettings.SplashScreenLogo.Create(2,mark)};
            return new EditorBuildSettingsScene(ScenePath,true);
        }

        public static void Validate()
        {
            var scenes=EditorBuildSettings.scenes;
            var logos=PlayerSettings.SplashScreen.logos;
            if(scenes.Length==0||!scenes[0].enabled||scenes[0].path!=ScenePath||
                !PlayerSettings.SplashScreen.show||!PlayerSettings.SplashScreen.showUnityLogo||
                PlayerSettings.SplashScreen.drawMode!=PlayerSettings.SplashScreen.DrawMode.UnityLogoBelow||
                logos.Length!=1||AssetDatabase.GetAssetPath(logos[0].logo)!=MarkPath)
                throw new InvalidOperationException("The startup scene and native co-branding must be configured before the build.");

            var studio=AssetDatabase.LoadAssetAtPath<Sprite>(StudioPath);
            if(studio==null||!studio.HasVertexAttribute(VertexAttribute.Color)||studio.triangles.Length<=6)
                throw new InvalidOperationException("The studio SVG must import as a colored vector sprite.");

            var scene=SceneManager.GetSceneByPath(ScenePath);
            bool opened=!scene.isLoaded;
            if(opened)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            try
            {
                var splash=scene.GetRootGameObjects().Select(root=>root.GetComponent<StartupSplash>()).FirstOrDefault(component=>component!=null);
                if(splash==null||splash.Studio!=studio)
                    throw new InvalidOperationException("The startup scene does not reference the studio SVG sprite.");
            }
            finally{if(opened)EditorSceneManager.CloseScene(scene,true);}
        }
    }
}
