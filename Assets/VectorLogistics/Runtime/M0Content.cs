using TMPro;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    public sealed class M0Content : ScriptableObject
    {
        public TMP_FontAsset Font;
        public Shader WorldShader;
        public Material TerrainMaterial;
        public Material BoundaryMaterial,PerimeterMaterial,PreviewMaterial,ActivityMaterial,WeatherMaterial;
        public DayNightProfile DayNight;
        public Texture2D ApplicationIcon;
        public TextAsset TestConfig,EnduranceConfig,Russian,English;
        public GameObject[] Models;
        public Material[] Palette;
        public UnityEngine.Rendering.RenderPipelineAsset LowPipeline,MediumPipeline;
        public bool ShipUltra;
        public AudioClip[] ReviewAudio;
        public SfxClipSet[] GameplaySfx = System.Array.Empty<SfxClipSet>();
        public UnityEngine.Audio.AudioMixer Mixer;
        public Sprite[] ActionIcons;
        public UnityEngine.InputSystem.InputActionAsset Controls;
        public bool AudioApproved;
        public string BuildId="m0.20261102.7";
        public string CheckedOn="Windows 11 / DX11 — technical probe";
    }
}
