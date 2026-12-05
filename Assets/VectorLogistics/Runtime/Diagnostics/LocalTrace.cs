using System;
using System.IO;
using System.Text;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class LocalTrace : IDisposable
    {
        private readonly string root;private StreamWriter events,commands;private long eventBytes,commandBytes;private int part;private bool stopped;
        private long lastFlush;
        public LocalTrace(string root)
        {
            this.root=root;
            long newest=0;
            for(int i=0;i<3;i++)
            {
                long stamp=File.GetLastWriteTimeUtc(Path.Combine(root,"events-"+i+".jsonl")).Ticks;
                if(stamp>newest){newest=stamp;part=i+1;}
            }
        }
        private StreamWriter Open(string name,FileMode mode){Directory.CreateDirectory(root);return new StreamWriter(new FileStream(Path.Combine(root,name),mode,FileAccess.Write,FileShare.Read),new UTF8Encoding(false));}
        private static string Line(object value)=>SystemJson.Write(value).Replace("\r","").Replace("\n","");
        public void EventLine(string line)
        {
            int size=Encoding.UTF8.GetByteCount(line)+Environment.NewLine.Length;
            if(events==null || eventBytes+size>5*1024*1024){events?.Dispose();events=Open("events-"+(part++%3)+".jsonl",FileMode.Create);eventBytes=0;}
            events.WriteLine(line);eventBytes+=size;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            if(now-lastFlush>=System.Diagnostics.Stopwatch.Frequency/2){events.Flush();lastFlush=now;}
        }
        public bool Write(object record)
        {
            if(stopped)return false;string line=Line(record);int size=Encoding.UTF8.GetByteCount(line)+1;
            if(commandBytes+size>64*1024*1024){commands?.Dispose();commands=null;stopped=true;return false;}
            if(commands==null)
            {
                Directory.CreateDirectory(root);
                var existing=Directory.GetFiles(root,"trace-*.jsonl");
                Array.Sort(existing,StringComparer.Ordinal);
                for(int i=0;i<existing.Length-2;i++)File.Delete(existing[i]);
                commands=Open("trace-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".jsonl",FileMode.CreateNew);
            }
            commands.WriteLine(line);commands.Flush();commandBytes+=size;return true;
        }
        public void Dispose(){events?.Dispose();events=null;commands?.Dispose();commands=null;}
    }
}
