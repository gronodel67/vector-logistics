using UnityEngine.Rendering.Universal;
namespace VectorLogistics.Runtime
{
    // M0 never enables Rendering Debugger or HDR. URP 14 otherwise constructs
    // its HDR debug material even on a GL 3.3 player where it is unsupported.
    public sealed class M0RendererData : UniversalRendererData
    {
        protected override ScriptableRenderer Create()
        {
            #if UNITY_EDITOR
            return base.Create(); // Populate URP's mandatory shader resources.
            #else
            debugShaders=new DebugShaderResources();return new UniversalRenderer(this);
            #endif
        }
    }
}
