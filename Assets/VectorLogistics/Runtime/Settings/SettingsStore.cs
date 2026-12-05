using System;
using System.IO;
using System.Linq;
using VectorLogistics.Infrastructure;
using VectorLogistics.Core;
namespace VectorLogistics.Runtime
{
    public enum GraphicsPreset { Low=0, Medium=1, High=2, Ultra=3 }

    [Serializable] public abstract class HostSettingsFields
    {
        public int Width=1280,Height=720;
        [VersionedExtension] public int WindowWidth,WindowHeight;
        public bool Fullscreen,ReducedMotion,DiagnosticTrace;
        public const int DefaultMusic=50,DefaultSfx=70;
        public int UiScale=100,Music=DefaultMusic,Sfx=DefaultSfx;
        public bool VSync=true;
        public int FrameLimit=60;
        public string Language=LocalizationCatalog.SystemPreference;
        [VersionedExtension] public bool PauseWhenMinimized,QuietMusicWhenMinimized;
        public int Animations;
        public bool Weather=true;
        public bool HideTutorial;
        [VersionedExtension] public ControlOverride[] ControlOverrides;
    }

    [Serializable] public sealed class HostSettings : HostSettingsFields
    {
        public GraphicsPreset Quality;
        [VersionedExtension] public GraphicsPreset PreviousQuality;
        internal bool Medium=>Quality>=GraphicsPreset.Medium;
        internal bool High=>Quality==GraphicsPreset.High;
        internal HostSettings Copy()=>(HostSettings)MemberwiseClone();
        internal int PreferredWindowWidth=>WindowWidth>0?WindowWidth:Width;
        internal int PreferredWindowHeight=>WindowHeight>0?WindowHeight:Height;

        internal bool RememberWindow(int width,int height)
        {
            if(!ValidWindowSize(width,height)||WindowWidth==width&&WindowHeight==height)return false;
            WindowWidth=width;
            WindowHeight=height;
            return true;
        }

        internal static bool ValidWindowSize(int width,int height)=>width>=160&&height>=120&&width<=16384&&height<=16384;
    }
    public sealed class SettingsStore
    {
        public const string ProfileName="settings-v7.json";

        [Serializable] private sealed class SettingsV6 : HostSettingsFields
        {
            public bool Medium,High;

            public HostSettings Upgrade()=>new HostSettings
            {
                Width=Width,Height=Height,WindowWidth=WindowWidth,WindowHeight=WindowHeight,
                Fullscreen=Fullscreen,ReducedMotion=ReducedMotion,DiagnosticTrace=DiagnosticTrace,
                UiScale=UiScale,Music=Music,Sfx=Sfx,VSync=VSync,FrameLimit=FrameLimit,Language=Language,
                PauseWhenMinimized=PauseWhenMinimized,QuietMusicWhenMinimized=QuietMusicWhenMinimized,
                Animations=Animations,Weather=Weather,HideTutorial=HideTutorial,ControlOverrides=ControlOverrides,
                Quality=Medium?(High?GraphicsPreset.High:GraphicsPreset.Medium):GraphicsPreset.Low
            };
        }

        [Serializable] public sealed class LegacyHostSettings
        {
            public int Width,Height,UiScale,Music,Sfx;
            public bool Fullscreen,Medium,ReducedMotion,DiagnosticTrace;
        }
        [Serializable] public sealed class DisplayV1
        {
            public int Width,Height,UiScale,Music,Sfx,FrameLimit;
            public bool Fullscreen,Medium,ReducedMotion,DiagnosticTrace,VSync;
        }
        [Serializable] private class WeatherlessV2
        {
            public int Width,Height,UiScale,Music,Sfx,FrameLimit,Animations;
            public bool Fullscreen,Medium,ReducedMotion,DiagnosticTrace,VSync;
            public string Language;
        }
        [Serializable] private sealed class WeatherV2 : WeatherlessV2
        {
            public bool Weather;
        }
        private readonly string file;
        private readonly bool directoryUnavailable;
        public bool Recovered { get; private set; }
        public SettingsStore(string root)
        {
            file=Path.Combine(root,ProfileName);
            try{Directory.CreateDirectory(root);}
            catch(IOException){directoryUnavailable=true;}
            catch(UnauthorizedAccessException){directoryUnavailable=true;}
        }
        public static SettingsStore OpenForGame(string dataRoot)
        {
            string root=Path.Combine(dataRoot,"Settings");
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            var output=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith("--m0-output=",StringComparison.Ordinal)||x.StartsWith("--m2-output=",StringComparison.Ordinal));
            if(output!=null)root=Path.Combine(root,"qualification-"+CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(output)).Substring(0,16));
#endif
            return new SettingsStore(root);
        }
        public HostSettings Load()
        {
            Recovered = directoryUnavailable;
            string directory = Path.GetDirectoryName(file);
            for(int version=7;version>=1;version--)
            foreach(string source in new[]{Path.Combine(directory,$"settings-v{version}.json"),Path.Combine(directory,$"settings-v{version}.json.bak")})
            {
                if (!File.Exists(source)) continue;
                try
                {
                    var info = new FileInfo(source);
                    if (info.Length > 12288) throw new InvalidDataException();
                    var settings = Decode(File.ReadAllBytes(source),version);
                    Validate(settings);
                    Recovered |= source.EndsWith(".bak", StringComparison.Ordinal);
                    settings.ControlOverrides??=LoadLegacyControls();
                    return settings;
                }
                catch (Exception error) when (error is InvalidDataException || error is IOException || error is UnauthorizedAccessException ||
                    error is Newtonsoft.Json.JsonException || error is ArgumentException)
                {
                    Recovered = true;
                }
            }
            return new HostSettings{ControlOverrides=LoadLegacyControls()};
        }

        private static HostSettings Decode(byte[] bytes, int version)
        {
            if(version==7)return StrictJson.Decode<HostSettings>(bytes);
            if(version>=3)return StrictJson.Decode<SettingsV6>(bytes).Upgrade();
            try
            {
                WeatherlessV2 legacy;
                bool weather = true;
                try { var v2 = StrictJson.Decode<WeatherV2>(bytes); legacy=v2; weather=v2.Weather; }
                catch (InvalidDataException) { legacy=StrictJson.Decode<WeatherlessV2>(bytes); }
                return new HostSettings{Width=legacy.Width,Height=legacy.Height,UiScale=legacy.UiScale,Music=legacy.Music,Sfx=legacy.Sfx,
                    Fullscreen=legacy.Fullscreen,Quality=legacy.Medium?GraphicsPreset.Medium:GraphicsPreset.Low,ReducedMotion=legacy.ReducedMotion,DiagnosticTrace=legacy.DiagnosticTrace,
                    VSync=legacy.VSync,FrameLimit=legacy.FrameLimit,Animations=legacy.Animations,Language=legacy.Language,Weather=weather};
            }
            catch (InvalidDataException)
            {
                try{var legacy=StrictJson.Decode<DisplayV1>(bytes);return new HostSettings{Width=legacy.Width,Height=legacy.Height,UiScale=legacy.UiScale,Music=legacy.Music,Sfx=legacy.Sfx,Fullscreen=legacy.Fullscreen,Quality=legacy.Medium?GraphicsPreset.Medium:GraphicsPreset.Low,ReducedMotion=legacy.ReducedMotion,DiagnosticTrace=legacy.DiagnosticTrace,VSync=legacy.VSync,FrameLimit=legacy.FrameLimit,Animations=legacy.ReducedMotion?1:0};}
                catch(InvalidDataException){var legacy=StrictJson.Decode<LegacyHostSettings>(bytes);return new HostSettings{Width=legacy.Width,Height=legacy.Height,UiScale=legacy.UiScale,Music=legacy.Music,Sfx=legacy.Sfx,Fullscreen=legacy.Fullscreen,Quality=legacy.Medium?GraphicsPreset.Medium:GraphicsPreset.Low,ReducedMotion=legacy.ReducedMotion,DiagnosticTrace=legacy.DiagnosticTrace,Animations=legacy.ReducedMotion?1:0};}
            }
        }
        public void Save(HostSettings settings)
        {
            Validate(settings);
            Write(file,StrictJson.Encode(settings),bytes=>Validate(StrictJson.Decode<HostSettings>(bytes)));
        }
        private ControlOverride[] LoadLegacyControls()
        {
            string path=Path.Combine(Path.GetDirectoryName(file),"controls-v1.json");
            foreach (string candidate in new[]{path,path+".bak"})
            {
                try
                {
                    var source=new FileInfo(candidate);
                    if (!source.Exists) continue;
                    if (source.Length<=8192)
                    {
                        var bindings=StrictJson.Decode<ControlOverride[]>(File.ReadAllBytes(candidate));
                        Recovered|=candidate!=path;
                        return bindings;
                    }
                    Recovered=true;
                }
                catch (Exception error) when (error is InvalidDataException || error is IOException || error is UnauthorizedAccessException ||
                    error is Newtonsoft.Json.JsonException || error is ArgumentException) { Recovered=true; }
            }
            return Array.Empty<ControlOverride>();
        }
        private static void Write(string destination,byte[] bytes,Action<byte[]> validate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                for(int attempt=0;;attempt++)
                {
                    try
                    {
                        if(File.Exists(destination))
                        {
                            bool valid=new FileInfo(destination).Length<=12288;
                            if(valid)
                            {
                                try{validate(File.ReadAllBytes(destination));}
                                catch(InvalidDataException){valid=false;}
                            }
                            File.Replace(temp,destination,valid?destination+".bak":null);
                        }
                        else File.Move(temp,destination);
                        break;
                    }
                    catch(IOException){if(attempt>=4)throw;System.Threading.Thread.Sleep(10);}
                }
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        private static void Validate(HostSettings s) {if(!((s.Width==1280&&s.Height==720)||(s.Width==1920&&s.Height==1080)||(s.Width==2560&&s.Height==1440))||
            s.Quality<GraphicsPreset.Low||s.Quality>GraphicsPreset.Ultra||
            s.PreviousQuality<GraphicsPreset.Low||s.PreviousQuality>=GraphicsPreset.Ultra||
            (!(s.WindowWidth==0&&s.WindowHeight==0)&&!HostSettings.ValidWindowSize(s.WindowWidth,s.WindowHeight))||
            (s.UiScale!=100&&s.UiScale!=125&&s.UiScale!=150)||s.Music<0||s.Music>100||s.Sfx<0||s.Sfx>100||Array.IndexOf(new[]{0,30,60,120,144},s.FrameLimit)<0||
            (s.Language!="ru"&&s.Language!="en"&&s.Language!=LocalizationCatalog.SystemPreference)||s.Animations<0||s.Animations>2)throw new InvalidDataException();}
    }
}
