using UnityEngine;
namespace VectorLogistics.Runtime
{
    public static class PerformanceRecorder
    {
        private static readonly FrameTiming[] timing=new FrameTiming[1];
        public static double? GpuMilliseconds()
        {
            if(!FrameTimingManager.IsFeatureEnabled())return null;FrameTimingManager.CaptureFrameTimings();
            if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0 || double.IsNaN(timing[0].gpuFrameTime))return null;return timing[0].gpuFrameTime;
        }
    }
}
