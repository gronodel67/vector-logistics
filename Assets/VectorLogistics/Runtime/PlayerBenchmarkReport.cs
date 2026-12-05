using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VectorLogistics.Runtime
{
    internal sealed class PlayerBenchmarkReport
    {
        internal readonly string Version = Application.version;
        internal readonly string DeviceModel = SystemInfo.deviceModel;
        internal readonly string Gpu = SystemInfo.graphicsDeviceName;
        internal readonly int Vram = SystemInfo.graphicsMemorySize;
        internal readonly string Cpu = SystemInfo.processorType;
        internal readonly int Ram = SystemInfo.systemMemorySize;
        internal readonly string Renderer = SystemInfo.graphicsDeviceType switch
        {
            UnityEngine.Rendering.GraphicsDeviceType.Direct3D11=>"Direct3D 11",
            UnityEngine.Rendering.GraphicsDeviceType.Direct3D12=>"Direct3D 12",
            UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore=>"OpenGL Core",
            _=>SystemInfo.graphicsDeviceType.ToString()
        };
        internal readonly string Os, OsVersion, Driver;
        internal readonly int Width = Screen.width, Height = Screen.height;
        internal readonly FullScreenMode WindowMode = Screen.fullScreenMode;
        internal readonly int VSync = QualitySettings.vSyncCount, TargetFps = Application.targetFrameRate;
        internal readonly GraphicsPreset Preset,RequestedPreset;
        internal readonly string PresetFailure;
        internal readonly bool UltraPilot;
        internal readonly bool Weather;
        internal bool Medium=>Preset!=GraphicsPreset.Low;
        internal readonly float RenderScale=CurrentRenderScale();
        internal readonly int FpsLimit;

        internal readonly float[] FrameHistory = new float[100];
        internal readonly int[] PhaseFrames;
        internal readonly double[] PhaseSeconds,PhaseLongestFrame;
        internal int Frames {get; private set;}
        internal double Seconds {get; private set;}
        internal double LongestFrame {get; private set;}
        internal double AverageFps => Frames / Math.Max(Seconds, double.Epsilon);
        internal double MinimumFps => LongestFrame > 0 ? 1 / LongestFrame : 0;

        internal PlayerBenchmarkReport(GameHost host,int phases)
        {
            var settings=host.Settings;
            Preset=host.AppliedGraphicsPreset;
            RequestedPreset=host.RequestedGraphicsPreset;
            PresetFailure=host.GraphicsPresetFailure;
            UltraPilot=host.ActiveUltraPilot;
            Weather=settings.Weather;
            FpsLimit=settings.FrameLimit;
            PhaseFrames=new int[phases];
            PhaseSeconds=new double[phases];
            PhaseLongestFrame=new double[phases];
            (Os,OsVersion)=ReadOperatingSystem();
            Driver=ReadGraphicsDriver();
        }

        internal bool DisplayMatches() => Screen.width==Width&&Screen.height==Height&&Screen.fullScreenMode==WindowMode&&
            QualitySettings.vSyncCount==VSync&&Application.targetFrameRate==TargetFps&&CurrentRenderScale()==RenderScale;

        internal static float CurrentRenderScale()=>
            (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale??1f;

        internal void Record(double seconds,float progress,int phase)
        {
            if(seconds<=0||double.IsNaN(seconds)||double.IsInfinity(seconds))return;
            Frames++;
            Seconds+=seconds;
            LongestFrame=Math.Max(LongestFrame,seconds);
            PhaseFrames[phase]++;
            PhaseSeconds[phase]+=seconds;
            PhaseLongestFrame[phase]=Math.Max(PhaseLongestFrame[phase],seconds);
            int index=Mathf.Clamp((int)(progress*FrameHistory.Length),0,FrameHistory.Length-1);
            FrameHistory[index]=Mathf.Max(FrameHistory[index],(float)(seconds*1000));
        }

        private static (string name,string version) ReadOperatingSystem()
        {
            var os=SystemInfo.operatingSystem;
#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            try
            {
                string name=null,version=null;
                foreach(var line in File.ReadLines("/etc/os-release"))
                {
                    if(line.StartsWith("NAME=",StringComparison.Ordinal))name=line.Substring(5).Trim('"','\'');
                    if(line.StartsWith("VERSION_ID=",StringComparison.Ordinal))version=line.Substring(11).Trim('"','\'');
                }
                if(!string.IsNullOrWhiteSpace(name))
                    return (name,version??Environment.OSVersion.Version.ToString());
            }
            catch(Exception error) when(error is IOException||error is UnauthorizedAccessException){}
#endif
            var match=Regex.Match(os,@"^(?<name>.+?)\s*\((?<version>[\d.]+)\)");
            return match.Success?(match.Groups["name"].Value.Trim(),match.Groups["version"].Value):
                (os,Environment.OSVersion.Version.ToString());
        }

        private static string ReadGraphicsDriver()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            var displayClass=new Guid("4d36e968-e325-11ce-bfc1-08002be10318");
            var devices=SetupDiGetClassDevsW(ref displayClass,IntPtr.Zero,IntPtr.Zero,2); // DIGCF_PRESENT
            if(devices==new IntPtr(-1))return null;
            try
            {
                var properties=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
                var driverVersion=new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
                string pci=$"VEN_{SystemInfo.graphicsDeviceVendorID:X4}&DEV_{SystemInfo.graphicsDeviceID:X4}";
                string version=null;
                var buffer=new byte[2048];
                var data=new DeviceInfo{Size=Marshal.SizeOf<DeviceInfo>()};
                for(uint index=0;SetupDiEnumDeviceInfo(devices,index,ref data);index++)
                {
                    var hardware=ReadDeviceProperty(devices,ref data,new PropertyKey(properties,3),buffer);
                    var description=ReadDeviceProperty(devices,ref data,new PropertyKey(properties,2),buffer);
                    bool sameDevice=hardware?.IndexOf(pci,StringComparison.OrdinalIgnoreCase)>=0||
                        string.Equals(description,SystemInfo.graphicsDeviceName,StringComparison.OrdinalIgnoreCase);
                    if(!sameDevice)continue;
                    var found=ReadDeviceProperty(devices,ref data,new PropertyKey(driverVersion,3),buffer);
                    if(string.IsNullOrWhiteSpace(found))continue;
                    if(version!=null&&version!=found)return null;
                    version=found;
                }
                return version;
            }
            finally{SetupDiDestroyDeviceInfoList(devices);}
#else
            var driver=Regex.Match(SystemInfo.graphicsDeviceVersion,@"\b(?:Mesa|NVIDIA)\s+[0-9][\w.-]*");
            return driver.Success?driver.Value:null;
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInfo {internal int Size;internal Guid Class;internal uint Instance;internal IntPtr Reserved;}

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            internal Guid Format;
            internal uint Id;
            internal PropertyKey(Guid format,uint id){Format=format;Id=id;}
        }

        private static string ReadDeviceProperty(IntPtr devices,ref DeviceInfo data,PropertyKey key,byte[] buffer)
        {
            return SetupDiGetDevicePropertyW(devices,ref data,ref key,out _,buffer,(uint)buffer.Length,out uint size,0)?
                Encoding.Unicode.GetString(buffer,0,(int)size).TrimEnd('\0'):null;
        }

        [DllImport("setupapi.dll",ExactSpelling=true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid classId,IntPtr enumerator,IntPtr owner,uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr devices,uint index,ref DeviceInfo info);
        [DllImport("setupapi.dll",ExactSpelling=true)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr devices,ref DeviceInfo info,ref PropertyKey key,
            out uint propertyType,[Out] byte[] buffer,uint capacity,out uint required,uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devices);
#endif
    }
}
