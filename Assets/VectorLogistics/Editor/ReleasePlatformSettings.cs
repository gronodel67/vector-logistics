using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    internal static class ReleasePlatformSettings
    {
        private const string BundleIdentifier = "com.leocallidus.vectorlogistics";
        internal static bool StripGlesInstancing { get; private set; }
        internal static (string Directory, UltraManifest Manifest) StreamingUltra { get; private set; }
        internal static bool AllowTailnetHttp { get; private set; }

        internal static BuildReport BuildPlayer(BuildPlayerOptions options,string ultraDirectory,UltraManifest ultra)
        {
            StreamingUltra=(ultraDirectory,ultra);
            AllowTailnetHttp=options.extraScriptingDefines.Contains("VL_TAILNET_STAGING");
            try { return BuildPlatform(options); }
            finally
            {
                StreamingUltra=default;
                AllowTailnetHttp=false;
            }
        }

        private static BuildReport BuildPlatform(BuildPlayerOptions options)
        {
            if (options.target == BuildTarget.StandaloneOSX)
            {
                const string platform = "OSXUniversal";
                const string setting = "Architecture";
                string architecture = EditorUserBuildSettings.GetPlatformSettings(platform, setting);
                string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone);
                try
                {
                    EditorUserBuildSettings.SetPlatformSettings(platform, setting, "x64ARM64");
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, BundleIdentifier);
                    return BuildPipeline.BuildPlayer(options);
                }
                finally
                {
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, identifier);
                    EditorUserBuildSettings.SetPlatformSettings(platform, setting, architecture ?? "");
                }
            }
            if (options.target != BuildTarget.Android && options.target != BuildTarget.iOS)
                return BuildPipeline.BuildPlayer(options);
            return BuildMobile(options);
        }

        private static BuildReport BuildMobile(BuildPlayerOptions options)
        {
            var target = NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(options.target));
            var originalBackend = PlayerSettings.GetScriptingBackend(target);
            var originalIdentifier = PlayerSettings.GetApplicationIdentifier(target);
            var originalOrientation = PlayerSettings.defaultInterfaceOrientation;
            var originalArchitectures = PlayerSettings.Android.targetArchitectures;
            var originalAndroidTarget = PlayerSettings.Android.targetSdkVersion;
            var originalKeystore = PlayerSettings.Android.keystoreName;
            var originalKeystorePass = PlayerSettings.Android.keystorePass;
            var originalKeyAlias = PlayerSettings.Android.keyaliasName;
            var originalKeyAliasPass = PlayerSettings.Android.keyaliasPass;
            var originalCustomKey = PlayerSettings.Android.useCustomKeystore;
            var originalSafeArea = PlayerSettings.Android.renderOutsideSafeArea;
            var originalFullscreen = PlayerSettings.Android.startInFullscreen;
            var originalResizable = PlayerSettings.Android.resizableWindow;
            var originalInternet = PlayerSettings.Android.forceInternetPermission;
            var originalExpansionFiles = PlayerSettings.Android.useAPKExpansionFiles;
            var originalPerArchitecture = PlayerSettings.Android.buildApkPerCpuArchitecture;
            var originalAndroidApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            var originalBundle = EditorUserBuildSettings.buildAppBundle;
            var originalExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            var originalIosSdk = PlayerSettings.iOS.sdkVersion;
            var originalIosSimulatorArchitecture = PlayerSettings.iOS.simulatorSdkArchitecture;
            try
            {
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetApplicationIdentifier(target, BundleIdentifier);
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
                if (options.target == BuildTarget.iOS)
                {
                    bool simulator = Environment.GetCommandLineArgs().Contains("--m6-ios-simulator");
                    PlayerSettings.iOS.sdkVersion = simulator ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
                    if (simulator)
                    {
                        PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
                        options.options |= BuildOptions.Development;
                    }
                }
                if (options.target == BuildTarget.Android)
                {
                    StripGlesInstancing = true;
                    options.options |= BuildOptions.CompressWithLz4HC;
                    if (Environment.GetCommandLineArgs().Contains("--m6-clean-build"))
                        options.options |= BuildOptions.CleanBuildCache;
                    bool emulator = Environment.GetCommandLineArgs().Contains("--m6-android-emulator");
                    PlayerSettings.Android.targetArchitectures = emulator
                        ? AndroidArchitecture.X86_64
                        : AndroidArchitecture.ARM64 | AndroidArchitecture.X86_64;
                    PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
                    PlayerSettings.Android.startInFullscreen = true;
                    PlayerSettings.Android.resizableWindow = true;
                    PlayerSettings.Android.renderOutsideSafeArea = true;
                    PlayerSettings.Android.forceInternetPermission = true;
                    PlayerSettings.Android.useAPKExpansionFiles = false;
                    PlayerSettings.Android.buildApkPerCpuArchitecture = false;
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
                    EditorUserBuildSettings.buildAppBundle = false;
                    EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                    string buildKey = Environment.GetEnvironmentVariable("VL_ANDROID_KEYSTORE");
                    if (!string.IsNullOrEmpty(buildKey))
                    {
                        string password = Environment.GetEnvironmentVariable("VL_ANDROID_KEYSTORE_PASSWORD");
                        PlayerSettings.Android.useCustomKeystore = true;
                        PlayerSettings.Android.keystoreName = Path.GetFullPath(buildKey);
                        PlayerSettings.Android.keystorePass = password;
                        PlayerSettings.Android.keyaliasName = "vector-logistics-staging";
                        PlayerSettings.Android.keyaliasPass = password;
                    }
                    if (PlayerSettings.Android.useCustomKeystore &&
                        (!File.Exists(PlayerSettings.Android.keystoreName) || string.IsNullOrEmpty(PlayerSettings.Android.keystorePass)))
                        throw new InvalidOperationException("Configure the Android signing keystore and its password before building.");
                }
                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, originalBackend);
                PlayerSettings.SetApplicationIdentifier(target, originalIdentifier);
                PlayerSettings.defaultInterfaceOrientation = originalOrientation;
                if (options.target == BuildTarget.iOS)
                {
                    PlayerSettings.iOS.sdkVersion = originalIosSdk;
                    PlayerSettings.iOS.simulatorSdkArchitecture = originalIosSimulatorArchitecture;
                }
                if (options.target == BuildTarget.Android)
                {
                    StripGlesInstancing = false;
                    PlayerSettings.Android.targetArchitectures = originalArchitectures;
                    PlayerSettings.Android.targetSdkVersion = originalAndroidTarget;
                    PlayerSettings.Android.keystoreName = originalKeystore;
                    PlayerSettings.Android.keystorePass = originalKeystorePass;
                    PlayerSettings.Android.keyaliasName = originalKeyAlias;
                    PlayerSettings.Android.keyaliasPass = originalKeyAliasPass;
                    PlayerSettings.Android.useCustomKeystore = originalCustomKey;
                    PlayerSettings.Android.renderOutsideSafeArea = originalSafeArea;
                    PlayerSettings.Android.startInFullscreen = originalFullscreen;
                    PlayerSettings.Android.resizableWindow = originalResizable;
                    PlayerSettings.Android.forceInternetPermission = originalInternet;
                    PlayerSettings.Android.useAPKExpansionFiles = originalExpansionFiles;
                    PlayerSettings.Android.buildApkPerCpuArchitecture = originalPerArchitecture;
                    PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, originalAndroidApis);
                    EditorUserBuildSettings.buildAppBundle = originalBundle;
                    EditorUserBuildSettings.exportAsGoogleAndroidProject = originalExport;
                }
            }
        }

        internal static string LaunchInstructions(BuildTarget target, string build, string executable)
        {
            string instruction;
            switch (target)
            {
                case BuildTarget.Android:
                    instruction = "Установите APK на совместимое устройство. Касание выбирает, перетаскивание двигает камеру.\n" +
                                  "Install the APK on a compatible device. Tap to select and drag to pan.\n";
                    break;
                case BuildTarget.iOS:
                    instruction = "Подпишите проект Xcode для разрешённых устройств.\nSign the Xcode project for the authorised devices.\n";
                    break;
                case BuildTarget.StandaloneOSX:
                    instruction = "Откройте Vector Logistics из папки «Программы».\nOpen Vector Logistics from Applications.\n";
                    break;
                default:
                    return ReleaseBuildCli.LaunchInstructions(build, executable);
            }
            return "Vector Logistics / Вектор Логистики\n" + build + "\n\n" + instruction;
        }
    }

    internal sealed class UltraStreamingAssets : BuildPlayerProcessor
    {
        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var package=ReleasePlatformSettings.StreamingUltra;
            if(package.Manifest==null)return;
            string prefix="Ultra/"+package.Manifest.Platform+"/";
            foreach(var bundle in package.Manifest.Bundles)
                context.AddAdditionalPathToStreamingAssets(Path.Combine(package.Directory,bundle.Name),prefix+bundle.Name);
            context.AddAdditionalPathToStreamingAssets(Path.Combine(package.Directory,UltraManifest.FileName),prefix+UltraManifest.FileName);
        }
    }

    internal sealed class TailnetAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            XNamespace android="http://schemas.android.com/apk/res/android";
            const string resource="vector_logistics_tailnet";
            const string policy="@xml/"+resource;
            string manifestPath=Path.Combine(path,"src","main","AndroidManifest.xml");
            var manifest=XDocument.Load(manifestPath);
            var application=manifest.Root?.Element("application")??throw new InvalidDataException("Android application node is missing");
            var property=android+"networkSecurityConfig";
            string existing=(string)application.Attribute(property);
            string directory=Path.Combine(path,"src","main","res","xml");
            string configurationPath=Path.Combine(directory,resource+".xml");
            if(!ReleasePlatformSettings.AllowTailnetHttp)
            {
                if(existing!=policy)return;
                application.Attribute(property).Remove();
                manifest.Save(manifestPath);
                File.Delete(configurationPath);
                return;
            }
            if(existing!=null&&existing!=policy)
                throw new InvalidDataException("Merge the existing Android network security policy with the staging rule.");
            application.SetAttributeValue(property,policy);
            manifest.Save(manifestPath);

            Directory.CreateDirectory(directory);
            var configuration=new XElement("network-security-config",
                new XElement("base-config",new XAttribute("cleartextTrafficPermitted","false")),
                new XElement("domain-config",new XAttribute("cleartextTrafficPermitted","true"),
                    new XElement("domain","100.98.175.55")));
            configuration.Save(configurationPath);
        }
    }

    internal sealed class AndroidGlesShaderVariants : IPreprocessShaders
    {
        private readonly ShaderKeyword instancing = new ShaderKeyword("INSTANCING_ON");

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (!ReleasePlatformSettings.StripGlesInstancing) return;

            // Vulkan keeps instancing. The GLES fallback submits individual world meshes.
            for (int index = variants.Count - 1; index >= 0; index--)
            {
                var variant = variants[index];
                if (variant.shaderCompilerPlatform == ShaderCompilerPlatform.GLES3x &&
                    variant.shaderKeywordSet.IsEnabled(instancing))
                    variants.RemoveAt(index);
            }
        }
    }
}
