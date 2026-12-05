using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
namespace VectorLogistics.Runtime
{
    public sealed class MemoryMonitor : IDisposable
    {
        private readonly Timer timer;private readonly object gate=new object();private readonly List<string> samples=new List<string>();
        public long PeakResident,PeakPrivateWorkingSet,PeakPrivateCommit;public string Error="";
        public MemoryMonitor(){timer=new Timer(_=>Sample(),null,0,100);}
        private void Sample()
        {
            lock(gate)try{var m=ProcessMemory.Read();PeakResident=Math.Max(PeakResident,Math.Max(m.Resident,m.PeakResident));PeakPrivateWorkingSet=Math.Max(PeakPrivateWorkingSet,m.PrivateWorkingSet);PeakPrivateCommit=Math.Max(PeakPrivateCommit,m.PrivateCommit);if(samples.Count<1000000)samples.Add(DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture)+","+m.Resident+","+m.PrivateWorkingSet+","+m.PrivateCommit);}catch(Exception e){Error=e.GetType().Name;}
        }
        public void Export(string path){lock(gate)File.WriteAllLines(path,new[]{"utc,resident_bytes,private_working_set_bytes,private_commit_bytes"}.Concat(samples));}
        public void Dispose(){timer.Dispose();}
    }
}
