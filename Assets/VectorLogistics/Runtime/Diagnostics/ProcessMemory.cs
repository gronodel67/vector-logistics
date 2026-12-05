using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
namespace VectorLogistics.Runtime
{
    public struct MemorySample {public long Resident,PeakResident,PrivateCommit,PrivateWorkingSet;}
    public static class ProcessMemory
    {
        [StructLayout(LayoutKind.Sequential)] private struct Counters
        {
            public uint Size,PageFaults;
            public ulong PeakWorkingSet,WorkingSet,PeakPaged,Paged,PeakNonPaged,NonPaged,Pagefile,PeakPagefile,PrivateUsage,PrivateWorkingSet,SharedCommit;
        }
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("psapi.dll",SetLastError=true)] private static extern bool GetProcessMemoryInfo(IntPtr process,ref Counters counters,uint size);

#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        private const string DarwinLibrary = "/usr/lib/libSystem.B.dylib";
        private const int DarwinTaskInfo = 4;
        private const int DarwinUsageSelf = 0;

        // The 64-bit Darwin layouts are identical on Intel and Apple Silicon.
        [StructLayout(LayoutKind.Explicit, Size = 96)]
        private struct DarwinTaskInfoBuffer
        {
            [FieldOffset(8)] public long ResidentBytes;
        }

        [StructLayout(LayoutKind.Explicit, Size = 144)]
        private struct DarwinUsageBuffer
        {
            [FieldOffset(32)] public long PeakResidentBytes;
        }

        [DllImport(DarwinLibrary, EntryPoint = "proc_pidinfo")]
        private static extern int GetDarwinProcessInfo(int pid, int flavor, ulong argument, out DarwinTaskInfoBuffer info, int size);

        [DllImport(DarwinLibrary, EntryPoint = "getrusage")]
        private static extern int GetDarwinResourceUsage(int who, out DarwinUsageBuffer usage);

        private static MemorySample ReadDarwin()
        {
            using (var process = Process.GetCurrentProcess())
            {
                var size = Marshal.SizeOf<DarwinTaskInfoBuffer>();
                if (GetDarwinProcessInfo(process.Id, DarwinTaskInfo, 0, out var info, size) != size ||
                    GetDarwinResourceUsage(DarwinUsageSelf, out var usage) != 0)
                    throw new InvalidOperationException("Darwin process memory query failed");

                return new MemorySample { Resident = info.ResidentBytes, PeakResident = usage.PeakResidentBytes };
            }
        }
#endif

        public static MemorySample Read()
        {
#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
            return ReadDarwin();
#else
            if(Environment.OSVersion.Platform==PlatformID.Win32NT)
            {
                var c=new Counters{Size=(uint)Marshal.SizeOf(typeof(Counters))};
                if(!GetProcessMemoryInfo(GetCurrentProcess(),ref c,c.Size)){c.Size=80;if(!GetProcessMemoryInfo(GetCurrentProcess(),ref c,c.Size))throw new InvalidOperationException("Process memory query failed");}
                return new MemorySample{Resident=(long)c.WorkingSet,PeakResident=(long)c.PeakWorkingSet,PrivateCommit=(long)c.PrivateUsage,PrivateWorkingSet=(long)c.PrivateWorkingSet};
            }
            var result=new MemorySample();foreach(var line in File.ReadLines("/proc/self/status"))
            {var parts=line.Split(new[]{' ', '\t'},StringSplitOptions.RemoveEmptyEntries);if(parts.Length<2)continue;if(parts[0]=="VmRSS:")result.Resident=long.Parse(parts[1],CultureInfo.InvariantCulture)*1024;if(parts[0]=="VmHWM:")result.PeakResident=long.Parse(parts[1],CultureInfo.InvariantCulture)*1024;}
            return result;
#endif
        }
    }
}
