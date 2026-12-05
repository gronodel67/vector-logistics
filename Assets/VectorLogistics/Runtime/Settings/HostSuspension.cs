using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace VectorLogistics.Runtime
{
    // Power notifications distinguish a suspended OS from a slow rendered frame.
    public sealed class HostSuspension : IDisposable
    {
        public static double NowSeconds
        {
            get
            {
#if (UNITY_STANDALONE_LINUX && !UNITY_EDITOR) || UNITY_EDITOR_LINUX
                if(clock_gettime(1,out var sample)!=0)throw new InvalidOperationException("CLOCK_MONOTONIC unavailable");
                return sample.Seconds+sample.Nanoseconds/1000000000.0;
#else
                return System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
#endif
            }
        }
#if (UNITY_STANDALONE_LINUX && !UNITY_EDITOR) || UNITY_EDITOR_LINUX
        [StructLayout(LayoutKind.Sequential)]private struct Timespec {public long Seconds,Nanoseconds;}
        [DllImport("libc",CallingConvention=CallingConvention.Cdecl,SetLastError=true)]private static extern int clock_gettime(int clock,out Timespec value);
#endif
        private int resumed,suspended;
        public bool IsSuspended=>Volatile.Read(ref suspended)!=0;
        public uint RegistrationError {get;private set;}
        public void Notify(bool paused){Volatile.Write(ref suspended,paused?1:0);Interlocked.Exchange(ref resumed,1);}
        public bool ConsumeResume()=>Interlocked.Exchange(ref resumed,0)!=0;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]private delegate uint PowerCallback(IntPtr context,uint type,IntPtr setting);
        [StructLayout(LayoutKind.Sequential)]private struct Subscription {public IntPtr Callback,Context;}
        [DllImport("PowrProf.dll",CallingConvention=CallingConvention.Winapi)]private static extern uint PowerRegisterSuspendResumeNotification(uint flags,IntPtr recipient,out IntPtr registration);
        [DllImport("PowrProf.dll",CallingConvention=CallingConvention.Winapi)]private static extern uint PowerUnregisterSuspendResumeNotification(IntPtr registration);
        private IntPtr registration,recipient;private readonly PowerCallback callback;
        public HostSuspension()
        {
            callback=(context,type,setting)=>{if(type==4)Notify(true);else if(type==7||type==18)Notify(false);return 0;};
            recipient=Marshal.AllocHGlobal(Marshal.SizeOf<Subscription>());
            Marshal.StructureToPtr(new Subscription{Callback=Marshal.GetFunctionPointerForDelegate(callback)},recipient,false);
            try{RegistrationError=PowerRegisterSuspendResumeNotification(2,recipient,out registration);}
            catch(DllNotFoundException){RegistrationError=126;}catch(EntryPointNotFoundException){RegistrationError=127;}
        }
        public void Dispose(){if(registration!=IntPtr.Zero){PowerUnregisterSuspendResumeNotification(registration);registration=IntPtr.Zero;}if(recipient!=IntPtr.Zero){Marshal.FreeHGlobal(recipient);recipient=IntPtr.Zero;}GC.KeepAlive(callback);}
#else
        public HostSuspension(){}
        public void Dispose(){}
#endif
    }
}
