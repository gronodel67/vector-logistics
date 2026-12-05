using System;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.VectorGraphics;

namespace VectorLogistics.Runtime
{
    public sealed class StartupSplash : MonoBehaviour
    {
        public Sprite Mark;
        public Sprite Studio;
        public AudioClip Jingle;
        public UnityEngine.Audio.AudioMixer Mixer;
        public Shader Artwork;
        public TMP_FontAsset Font;
        public TextAsset Russian,English;

        private Canvas canvas;
        private CanvasGroup cover,caption;
        private Material artworkMaterial;
        private TextMeshProUGUI title,footer;
        private RectTransform studio,track,fill;
        private AudioSource audioSource;
        private AudioListener listener;

        private IEnumerator Start()
        {
            var arguments=Environment.GetCommandLineArgs();
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            bool auditRequested=arguments.Contains("--m0-startup-audit");
            if(!auditRequested&&arguments.Any(x=>x.StartsWith("--m0-",StringComparison.Ordinal)||x.StartsWith("--m1-",StringComparison.Ordinal)||
                x.StartsWith("--m2-",StringComparison.Ordinal)||x.StartsWith("--m3-",StringComparison.Ordinal)||
                x.StartsWith("--m5-",StringComparison.Ordinal)))
            {
                SceneManager.LoadScene(GameHost.BootstrapScene);
                yield break;
            }
            var audit=auditRequested?new StartupSplashAudit(arguments):null;
#endif
            DontDestroyOnLoad(gameObject);
            var settings=SettingsStore.OpenForGame(Path.Combine(Application.persistentDataPath,"VectorLogistics")).Load();
            if(Application.platform==RuntimePlatform.Android)
                ApplyAndroidFullscreen();
            else if(!GameHost.DisplayArgumentsOverride(arguments))
            {
                if(settings.Fullscreen)GameHost.ApplyDisplayMode(settings.Width,settings.Height,FullScreenMode.FullScreenWindow);
                else if(Screen.fullScreen||settings.WindowWidth>0)
                    GameHost.ApplyDisplayMode(settings.PreferredWindowWidth,settings.PreferredWindowHeight,FullScreenMode.Windowed);
            }
            bool motionOff=settings.Animations==2;
            bool systemReduced=UiTheme.SystemReduced;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(auditRequested&&arguments.Contains("--m0-startup-full-motion"))systemReduced=false;
#endif
            bool reduced=motionOff||settings.Animations==1||settings.ReducedMotion||systemReduced;
            string language=LocalizationCatalog.ResolveLanguage(settings.Language);
            var L=new LocalizationCatalog((language=="en"?English:Russian).text,language);
            CreateLayout(L.Text("brand.title").ToUpperInvariant(),L.Text("startup.footer"));

            if(settings.Sfx>0)
            {
                listener=gameObject.AddComponent<AudioListener>();
                audioSource=gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake=false;
                audioSource.clip=Jingle;
                audioSource.priority=0;
                audioSource.volume=.3162f*AudioPresenter.SliderGain(settings.Sfx);
                if(Mixer!=null)
                {
                    var groups=Mixer.FindMatchingGroups("UI");
                    if(groups.Length==1)
                    {
                        audioSource.outputAudioMixerGroup=groups[0];
                        if(Mixer.SetFloat("EffectsGain",AudioPresenter.SliderDb(settings.Sfx)))audioSource.volume=.3162f;
                    }
                }
                audioSource.spatialBlend=0;
                Jingle.LoadAudioData();
            }
            ApplyFrame(0,0,reduced);
            while(!UnityEngine.Rendering.SplashScreen.isFinished)yield return null;
            yield return new WaitForEndOfFrame();
            if(audioSource!=null)audioSource.Play();
            var loading=SceneManager.LoadSceneAsync(GameHost.BootstrapScene,LoadSceneMode.Single);
            loading.allowSceneActivation=false;
            double start=Time.realtimeSinceStartupAsDouble;
            float minimum=motionOff?.16f:reduced?.52f:1.45f;
            float progress=0;
            float elapsed=0;
            do
            {
                elapsed=(float)(Time.realtimeSinceStartupAsDouble-start);
                progress=Mathf.MoveTowards(progress,loading.progress,Time.unscaledDeltaTime*1.8f);
                ApplyFrame(elapsed,progress,reduced);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                if(audit!=null)yield return audit.Sample(elapsed,progress,loading.progress,title,footer,studio,track,
                    audioSource,reduced,language);
#endif
                yield return null;
            }while(loading.progress<.9f||elapsed<minimum);

            loading.allowSceneActivation=true;
            yield return loading;
            yield return null;
            ApplyFrame(2,1,reduced);
            float fade=motionOff?0:reduced?.12f:.32f;
            double fadeStart=Time.realtimeSinceStartupAsDouble;
            while(Time.realtimeSinceStartupAsDouble-fadeStart<fade)
            {
                cover.alpha=1-Ease((float)((Time.realtimeSinceStartupAsDouble-fadeStart)/fade));
                yield return null;
            }
            canvas.enabled=false;
            cover.blocksRaycasts=false;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(audit!=null)yield return audit.MenuVisible(audioSource);
#endif
            while(audioSource!=null&&audioSource.isPlaying)
            {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                audit?.ObserveAudio(audioSource);
#endif
                yield return null;
            }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(audit!=null)yield return audit.Complete();
#endif
            Destroy(gameObject);
        }

        internal static void ApplyAndroidFullscreen()
        {
            Screen.fullScreenMode=FullScreenMode.FullScreenWindow;
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call("runOnUiThread",new AndroidJavaRunnable(ApplyAndroidWindow));
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void ApplyAndroidWindow()
        {
            try
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
                using var window=activity.Call<AndroidJavaObject>("getWindow");
                using var version=new AndroidJavaClass("android.os.Build$VERSION");
                if(version.GetStatic<int>("SDK_INT")>=30)
                {
                    using var insets=window.Call<AndroidJavaObject>("getInsetsController");
                    using var types=new AndroidJavaClass("android.view.WindowInsets$Type");
                    insets?.Call("setSystemBarsBehavior",2); // BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                    insets?.Call("hide",types.CallStatic<int>("systemBars"));
                }
                using var manager=activity.Call<AndroidJavaObject>("getWindowManager");
                using var display=manager.Call<AndroidJavaObject>("getDefaultDisplay");
                using var current=display.Call<AndroidJavaObject>("getMode");
                long largest=(long)current.Call<int>("getPhysicalWidth")*current.Call<int>("getPhysicalHeight");
                int selected=current.Call<int>("getModeId");
                foreach(var mode in display.Call<AndroidJavaObject[]>("getSupportedModes"))
                {
                    using(mode)
                    {
                        long pixels=(long)mode.Call<int>("getPhysicalWidth")*mode.Call<int>("getPhysicalHeight");
                        if(pixels<=largest)continue;
                        largest=pixels;
                        selected=mode.Call<int>("getModeId");
                    }
                }
                if(selected==current.Call<int>("getModeId"))return;
                using var attributes=window.Call<AndroidJavaObject>("getAttributes");
                attributes.Set("preferredDisplayModeId",selected);
                window.Call("setAttributes",attributes);
            }
            catch(AndroidJavaException error)
            {
                Debug.LogWarning("Cannot request the largest Android display mode: "+error.Message);
            }
        }
#endif

        internal void ReleaseListener()
        {
            if(listener!=null)listener.enabled=false;
        }

        private void CreateLayout(string gameTitle,string credits)
        {
            canvas=gameObject.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=32000;
            var scaler=gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            scaler.matchWidthOrHeight=1;
            gameObject.AddComponent<GraphicRaycaster>();
            cover=gameObject.AddComponent<CanvasGroup>();

            var background=Element("Graphite field",transform,Vector2.zero,Vector2.one);
            artworkMaterial=new Material(Artwork);
            var field=background.gameObject.AddComponent<RawImage>();
            field.texture=Mark.texture;
            field.material=artworkMaterial;

            var labels=Element("Brand and loading status",transform,Vector2.zero,Vector2.one);
            caption=labels.gameObject.AddComponent<CanvasGroup>();
            title=Label("Game title",labels,new Vector2(.06f,.265f),new Vector2(.94f,.399f),gameTitle,70,UiTheme.Text);
            title.fontStyle=FontStyles.Bold;
            title.characterSpacing=1.1f;
            footer=Label("Engine credit and year",labels,new Vector2(.22f,.034f),new Vector2(.78f,.097f),credits,22,UiTheme.Muted);

            track=Element("Scene loading track",labels,new Vector2(.5f,.19f),new Vector2(.5f,.19f));
            track.sizeDelta=new Vector2(252,5);
            Paint(track,UiTheme.Hex("26384F"));
            fill=Element("Scene loading fill",track,Vector2.zero,Vector2.one);
            Paint(fill,UiTheme.Accent);

            studio=Element("Studio signature",labels,Vector2.right,Vector2.right);
            studio.pivot=Vector2.right;
            studio.anchoredPosition=new Vector2(-36,61);
            studio.sizeDelta=new Vector2(143,143);
            var signature=studio.gameObject.AddComponent<SVGImage>();
            signature.sprite=Studio;
            signature.preserveAspect=true;
            signature.raycastTarget=false;
        }

        private TextMeshProUGUI Label(string name,Transform parent,Vector2 min,Vector2 max,string value,float size,Color color)
        {
            var label=Element(name,parent,min,max).gameObject.AddComponent<TextMeshProUGUI>();
            label.font=Font;
            label.text=value;
            label.color=color;
            label.alignment=TextAlignmentOptions.Center;
            label.enableAutoSizing=true;
            label.fontSizeMin=size*.50f;
            label.fontSizeMax=size;
            label.enableWordWrapping=false;
            label.raycastTarget=false;
            return label;
        }

        private static RectTransform Element(string name,Transform parent,Vector2 min,Vector2 max)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.anchorMin=min;
            rect.anchorMax=max;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            return rect;
        }

        private static void Paint(RectTransform rect,Color color)
        {
            var image=rect.gameObject.AddComponent<Image>();
            image.color=color;
            image.raycastTarget=false;
        }

        private void ApplyFrame(float seconds,float progress,bool reduced)
        {
            artworkMaterial.SetFloat("_Aspect",(float)Screen.width/Mathf.Max(1,Screen.height));
            artworkMaterial.SetFloat("_Reveal",reduced?1:Mathf.Lerp(.53f,1,Ease(seconds/.58f)));
            artworkMaterial.SetFloat("_Sweep",reduced?2:Mathf.Lerp(-.30f,1.52f,Ease(seconds/.94f)));
            caption.alpha=reduced?1:Ease((seconds+.12f)/.80f);
            fill.anchorMax=new Vector2(Mathf.Clamp01(progress),1);
        }

        private static float Ease(float t)
        {
            t=Mathf.Clamp01(t);
            return t*t*(3-2*t);
        }

        private void OnDestroy()
        {
            if(artworkMaterial!=null)Destroy(artworkMaterial);
        }
    }
}
