using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace VectorLogistics.Runtime.Diagnostics
{
    // Internal qualification scene only. This is not gameplay or an M0 acceptance replay.
    public sealed class EngineProbe : MonoBehaviour
    {
        public Shader probeShader;
        public TMP_FontAsset probeFont;

        [Serializable]
        private sealed class ProbeReport
        {
            public string unityVersion;
            public string operatingSystem;
            public string processor;
            public int processorCount;
            public int systemMemoryMb;
            public string graphicsDevice;
            public string graphicsDriver;
            public string graphicsApi;
            public string pipeline;
            public string displayServer;
            public string requestedDisplayServer;
            public string backend = "Mono";
            public string replayKind = "probe-only integer workload; not M0 simulation";
            public string replayHash;
            public bool replayRepeatMatches;
            public bool replayGoldenMatches;
            public bool saveReadbackMatches;
            public bool shaderSupported;
            public bool textMeshBuilt;
            public bool inputObserved;
            public bool audioSubmitted;
            public bool audioListeningApproved;
            public int errorCount;
            public int frames;
            public int width;
            public int height;
            public string status;
        }

        private readonly ProbeReport report = new ProbeReport();
        private TMP_Text label;
        private string outputDirectory;
        private int errors;
        private bool inputObserved;

        public static string ReplayHash(uint seed, int ticks)
        {
            uint random = seed == 0 ? 0x6D2B79F5u : seed;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("VLM0PROBE1"));
                for (int tick = 1; tick <= ticks; tick++)
                {
                    unchecked
                    {
                        random ^= random << 13;
                        random ^= random >> 17;
                        random ^= random << 5;
                    }
                    writer.Write(tick);
                    writer.Write(random);
                }
                writer.Flush();
                using (var hash = SHA256.Create())
                    return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-", "").ToLowerInvariant();
            }
        }

        private IEnumerator Start()
        {
            Application.logMessageReceived += ObserveLog;
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            outputDirectory = ResolveOutput();
            Directory.CreateDirectory(outputDirectory);
            report.unityVersion = Application.unityVersion;
            report.operatingSystem = SystemInfo.operatingSystem;
            report.processor = SystemInfo.processorType;
            report.processorCount = SystemInfo.processorCount;
            report.systemMemoryMb = SystemInfo.systemMemorySize;
            report.graphicsDevice = SystemInfo.graphicsDeviceName;
            report.graphicsDriver = SystemInfo.graphicsDeviceVersion;
            report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
            report.pipeline = GraphicsSettings.currentRenderPipeline == null
                ? "Built-in" : GraphicsSettings.currentRenderPipeline.GetType().FullName;
            report.requestedDisplayServer = Environment.GetEnvironmentVariable("SDL_VIDEODRIVER") ?? "unset";
            // Environment variables are requests, not evidence of the actual Linux window system.
            report.displayServer = Application.platform == RuntimePlatform.WindowsPlayer ? "Win32" : "not verified";
            report.replayHash = ReplayHash(20261101, 18000);
            report.replayRepeatMatches = report.replayHash == ReplayHash(20261101, 18000);
            report.replayGoldenMatches = report.replayHash == "35dfb0b9d35ca9c9efd17f66cf21ae0d07063afbbc015a268cf15967e59498f1";
            string save = Path.Combine(outputDirectory, "probe-readback.bin");
            byte[] bytes = Encoding.ASCII.GetBytes(report.replayHash);
            using (var file = new FileStream(save, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            report.saveReadbackMatches = Encoding.ASCII.GetString(File.ReadAllBytes(save)) == report.replayHash;
            CreateViews();
            CreateUi();
            SubmitProbeAudio();
            for (int frame = 0; frame < 180; frame++)
            {
                report.frames++;
                yield return null;
            }
            label.ForceMeshUpdate();
            report.textMeshBuilt = label.textInfo.characterCount > 0 && label.mesh.vertexCount > 0;
            report.inputObserved = inputObserved;
            report.errorCount = errors;
            report.width = Screen.width;
            report.height = Screen.height;
            report.status = errors == 0 && report.shaderSupported && report.textMeshBuilt
                && report.replayRepeatMatches && report.replayGoldenMatches && report.saveReadbackMatches
                ? "automated probe passed; input/listening/platform qualification still required" : "probe failed";
            ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "probe.png"));
            File.WriteAllText(Path.Combine(outputDirectory, "engine-probe.json"), JsonUtility.ToJson(report, true));
            yield return new WaitForEndOfFrame();
            Application.Quit(report.status == "probe failed" ? 1 : 0);
        }

        private static string ResolveOutput()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "evidence"));
            // Only a build-local qualification directory is accepted, never a player save path.
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                const string prefix = "--m0-output=";
                if (!argument.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string candidate = Path.GetFullPath(argument.Substring(prefix.Length));
                if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Probe output must be below the internal evidence directory.");
                return candidate;
            }
            return Path.Combine(root, "engine-probe");
        }

        private void CreateViews()
        {
            var cameraObject = new GameObject("Probe Camera", typeof(Camera), typeof(AudioListener));
            Camera camera = cameraObject.GetComponent<Camera>();
            cameraObject.transform.position = new Vector3(32, 48, -20);
            cameraObject.transform.rotation = Quaternion.Euler(45, 0, 0);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.14f, 0.23f);
            var lightObject = new GameObject("Probe Light", typeof(Light));
            lightObject.GetComponent<Light>().type = LightType.Directional;
            lightObject.transform.rotation = Quaternion.Euler(50, -30, 0);
            Shader shader = probeShader;
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Standard");
            report.shaderSupported = shader != null && shader.isSupported;
            if (!report.shaderSupported) return;
            var material = new Material(shader) { enableInstancing = true };
            material.color = new Color(0.72f, 0.43f, 0.16f);
            // A 16x16-cell representative terrain chunk and twenty instancing-capable views.
            var vertices = new Vector3[17 * 17];
            var triangles = new int[16 * 16 * 6];
            for (int y = 0; y <= 16; y++)
                for (int x = 0; x <= 16; x++) vertices[y * 17 + x] = new Vector3(x * 4, 0, y * 4);
            int index = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    int a = y * 17 + x;
                    triangles[index++] = a; triangles[index++] = a + 17; triangles[index++] = a + 1;
                    triangles[index++] = a + 1; triangles[index++] = a + 17; triangles[index++] = a + 18;
                }
            var mesh = new Mesh { vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            var terrain = new GameObject("Probe Terrain", typeof(MeshFilter), typeof(MeshRenderer));
            terrain.GetComponent<MeshFilter>().sharedMesh = mesh;
            terrain.GetComponent<MeshRenderer>().sharedMaterial = material;
            for (int i = 0; i < 20; i++)
            {
                GameObject worker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                worker.name = "Probe Worker";
                worker.transform.position = new Vector3(16 + i % 10 * 3, 1, 8 + i / 10 * 5);
                worker.GetComponent<Renderer>().sharedMaterial = material;
            }
        }

        private void CreateUi()
        {
            var canvasObject = new GameObject("Probe UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var eventSystem = new GameObject("Probe Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            var textObject = new GameObject("Probe Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(canvasObject.transform, false);
            label = textObject.GetComponent<TextMeshProUGUI>();
            label.font = probeFont;
            label.fontSize = 26;
            label.text = "Vector Logistics — engine probe\nDX11 / OpenGL, TMP, input, audio, readback\nNot gameplay acceptance";
            label.color = Color.white;
            var rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1); rect.anchoredPosition = new Vector2(24, -24); rect.sizeDelta = new Vector2(1000, 150);
            var buttonObject = new GameObject("Probe Button", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(canvasObject.transform, false);
            var buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.anchoredPosition = new Vector2(0, -180); buttonRect.sizeDelta = new Vector2(200, 50);
            buttonObject.GetComponent<Button>().onClick.AddListener(() => inputObserved = true);
        }

        private void SubmitProbeAudio()
        {
            // Original generated test tone, never an approved distributable M0 music/cue asset.
            var source = gameObject.AddComponent<AudioSource>();
            var samples = new float[4410];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Sin(i * 2 * Mathf.PI * 440 / 44100) * 0.03f;
            AudioClip clip = AudioClip.Create("Internal probe tone", samples.Length, 1, 44100, false);
            clip.SetData(samples, 0);
            source.PlayOneShot(clip);
            report.audioSubmitted = true;
        }

        private void ObserveLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= ObserveLog;
        }
    }
}
