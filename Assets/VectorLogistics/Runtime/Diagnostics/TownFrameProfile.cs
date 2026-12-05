#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    // Optional engineering samples only. These overlapping engine markers are
    // not a GPU timer, and missing/empty counters must never become zero timings.
    // API: docs.unity3d.com/2022.3/Documentation/ScriptReference/Unity.Profiling.ProfilerRecorder.html
    internal sealed class TownFrameProfile:IDisposable
    {
        private sealed class Counter
        {
            public string Name,Error;public ProfilerRecorder Recorder;public bool Available;
            public readonly List<double> Samples=new List<double>();
        }
        private static readonly string[] Wanted={"Main Thread","Render Thread","PlayerLoop","Gfx.WaitForPresentOnGfxThread","Gfx.PresentFrame","Gfx.WaitForGfxCommandsFromMainThread","Physics.Simulate","GC.Collect","RenderLoop.Draw","Canvas.BuildBatch","Canvas.SendWillRenderCanvases","Camera.Render","Gameplay audio snapshot","Gameplay audio presentation","Gameplay audio mix"};
        private readonly List<Counter> counters=new List<Counter>();private readonly StreamWriter csv;
        public TownFrameProfile(bool enabled,string output,int run)
        {
            if(!enabled)return;
            var available=new List<object>();var handles=new List<ProfilerRecorderHandle>();var found=new HashSet<string>();string discoveryError=null;
            try
            {
                ProfilerRecorderHandle.GetAvailable(handles);
                foreach(var handle in handles)
                {
                    var description=ProfilerRecorderHandle.GetDescription(handle);string unit=description.UnitType.ToString();
                    available.Add(new{description.Name,category=description.Category.Name,unit});
                    if(!Wanted.Contains(description.Name)||unit!="TimeNanoseconds"||!found.Add(description.Name))continue;
                    var counter=new Counter{Name=description.Name};
                    try{counter.Recorder=ProfilerRecorder.StartNew(description.Category,description.Name,1);counter.Available=counter.Recorder.Valid;}
                    catch(Exception e){counter.Error=e.GetType().Name;}
                    counters.Add(counter);
                }
            }
            catch(Exception e){discoveryError=e.GetType().Name;}
            foreach(string name in Wanted)if(!found.Contains(name))counters.Add(new Counter{Name=name,Error="not_available"});
            try
            {
                File.WriteAllText(Path.Combine(output,"engine-metrics-"+run+".json"),SystemJson.Write(new{scope="Optional Release Player ProfilerRecorder inventory. Missing data is not a zero CPU/GPU timing. Overlapping marker scopes must not be summed.",discoveryError,available}));
                csv=new StreamWriter(Path.Combine(output,"engine-frames-"+run+".csv"));csv.WriteLine("frame,warmup,"+string.Join(",",counters.Select(c=>c.Name.Replace(' ','_')+"_ms")));
            }
            catch{Dispose();throw;}
        }
        public void Sample(long frame,bool warming)
        {
            if(csv==null)return;var values=new List<string>();
            foreach(var counter in counters)
            {
                bool hasData=counter.Available&&counter.Recorder.Valid&&counter.Recorder.Count>0;
                if(!hasData){values.Add("");continue;}
                double milliseconds=counter.Recorder.LastValue/1000000.0;values.Add(milliseconds.ToString("R",CultureInfo.InvariantCulture));if(!warming)counter.Samples.Add(milliseconds);
            }
            csv.WriteLine(frame+","+warming+","+string.Join(",",values));
        }
        public object Summary()=>new{scope="Independent samples from completed Unity frames, milliseconds; not a GPU measurement. Missing data remains null. Nested/overlapping scopes cannot be added.",counters=counters.Select(c=>
        {
            var sorted=c.Samples.OrderBy(v=>v).ToArray();return new{c.Name,available=c.Available,error=c.Error,samples=sorted.Length,meanMs=sorted.Length==0?(double?)null:sorted.Average(),p99Ms=sorted.Length==0?(double?)null:sorted[Math.Max(0,(int)Math.Ceiling(sorted.Length*.99)-1)],maximumMs=sorted.Length==0?(double?)null:sorted[sorted.Length-1]};
        }).ToArray()};
        public void Dispose(){csv?.Dispose();foreach(var counter in counters)if(counter.Recorder.Valid)counter.Recorder.Dispose();}
    }
}
#endif
