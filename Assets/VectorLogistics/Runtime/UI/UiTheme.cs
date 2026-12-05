using System;
using System.Runtime.InteropServices;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    // Approved direction A. All presentation tokens live here.
    public static class UiTheme
    {
        public static readonly Color Background=Hex("14212B"),Surface=Hex("202C36"),Raised=Hex("2C3D49"),Text=Hex("E6E9E5"),Muted=Hex("A8BDC5"),Accent=Hex("42BFC1"),Coral=Hex("EE785C"),Border=Hex("4A626F");
        public static readonly Color OutcomePanel=Hex("14242C"),OutcomeTile=Hex("1E313B"),OutcomeWin=Hex("80E8CB"),OutcomeLoss=Hex("FFA38F");
        public const int Unit=8,Radius=8,Icon=24;
        public const float Interaction=0.14f,Panel=0.24f;
        public static int MotionMode;
        private static bool? systemReduced;
        public static float Duration(float normal){return MotionMode==2?0:MotionMode==1||SystemReduced?Mathf.Min(0.05f,normal):normal;}
        public static Color Hex(string value){ColorUtility.TryParseHtmlString("#"+value,out var c);return c;}
        public static bool SystemReduced
        {
            get
            {
                if(systemReduced.HasValue)return systemReduced.Value;bool reduced=Environment.GetEnvironmentVariable("REDUCE_MOTION")=="1"||Environment.GetEnvironmentVariable("GTK_ENABLE_ANIMATIONS")=="0";
                #if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                try{if(SystemParametersInfo(0x1042,0,out bool enabled,0))reduced|=!enabled;}catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
                #endif
                systemReduced=reduced;return reduced;
            }
        }
        #if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("user32.dll",SetLastError=true)]private static extern bool SystemParametersInfo(uint action,uint parameter,[MarshalAs(UnmanagedType.Bool)]out bool value,uint flags);
        #endif
        private static Sprite rounded,circular;
        public static Sprite Rounded => rounded!=null?rounded:rounded=RoundedSprite(8);
        public static Sprite Circular => circular!=null?circular:circular=RoundedSprite(16);

        private static Sprite RoundedSprite(int radius)
        {
            const int size=32;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float dx=Mathf.Max(radius-.5f-x,x-(size-radius-.5f));
                float dy=Mathf.Max(radius-.5f-y,y-(size-radius-.5f));
                float distance=new Vector2(Mathf.Max(0,dx),Mathf.Max(0,dy)).magnitude;
                pixels[y*size+x]=new Color(1,1,1,Mathf.Clamp01(radius-distance));
            }
            texture.SetPixels32(pixels);texture.Apply();texture.wrapMode=TextureWrapMode.Clamp;
            return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,
                Vector4.one*radius);
        }
    }
}
