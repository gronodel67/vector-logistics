#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;

namespace VectorLogistics.Runtime
{
    // Engine mix capture in an internal Player. The audio thread only copies into a fixed buffer.
    internal sealed class SfxMixCapture : MonoBehaviour
    {
        private float[] samples;
        private int count, channels, rate, frames;
        private string path;
        private bool exit, saved;

        internal static void Attach(GameObject listener)
        {
            const string prefix="--m6-sfx-capture=";
            const string length="--m6-sfx-capture-seconds=";
            string target=null;
            int seconds=120;
            bool exitWhenFull=false;
            foreach(string argument in Environment.GetCommandLineArgs())
            {
                if(argument.StartsWith(prefix,StringComparison.Ordinal))target=argument.Substring(prefix.Length);
                if(argument.StartsWith(length,StringComparison.Ordinal)&&
                    int.TryParse(argument.Substring(length.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int value))
                    seconds=Mathf.Clamp(value,1,180);
                if(argument=="--m6-sfx-capture-exit")exitWhenFull=true;
            }
            if(string.IsNullOrEmpty(target))return;
            var tap=listener.AddComponent<SfxMixCapture>();
            tap.path=Path.GetFullPath(target);
            tap.rate=AudioSettings.outputSampleRate;
            tap.frames=seconds*tap.rate;
            tap.exit=exitWhenFull;
        }

        private void OnAudioFilterRead(float[] data,int channelCount)
        {
            if(frames==0||saved)return;
            if(samples==null)
            {
                channels=channelCount;
                return;
            }
            if(channelCount!=channels)return;
            int offset=count;
            int length=Math.Min(data.Length,samples.Length-offset);
            if(length==0)return;
            Array.Copy(data,0,samples,offset,length);
            Volatile.Write(ref count,offset+length);
        }

        private void Update()
        {
            if(samples==null&&channels>0)
                Volatile.Write(ref samples,new float[frames*channels]);
            if(samples==null||saved||Volatile.Read(ref count)<samples.Length)return;
            Export();
            if(exit)Application.Quit(0);
        }

        private void OnDestroy() => Export();

        private void Export()
        {
            if(saved||path==null)return;
            saved=true;
            int length=Volatile.Read(ref count);
            if(length==0){Debug.LogWarning("SFX mix capture received no PCM.");return;}
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var output=new BinaryWriter(File.Create(path));
            output.Write(new byte[]{82,73,70,70});
            output.Write(36+length*sizeof(float));
            output.Write(new byte[]{87,65,86,69,102,109,116,32});
            output.Write(16);
            output.Write((short)3);
            output.Write((short)channels);
            output.Write(rate);
            output.Write(rate*channels*sizeof(float));
            output.Write((short)(channels*sizeof(float)));
            output.Write((short)32);
            output.Write(new byte[]{100,97,116,97});
            output.Write(length*sizeof(float));
            for(int i=0;i<length;i++)output.Write(samples[i]);
            Debug.Log($"SFX mix capture wrote {length} samples at {rate} Hz.");
        }
    }
}
#endif
