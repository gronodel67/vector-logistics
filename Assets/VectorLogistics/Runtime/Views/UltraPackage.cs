using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    [Serializable]
    public sealed class UltraBundleFile
    {
        public string Name,Sha256;
        public long Bytes;
        public uint Crc;
        public string[] Dependencies;
    }

    [Serializable]
    public sealed class UltraManifest
    {
        public const int CurrentSchema=1;
        public const string FileName="manifest.json",CatalogBundle="catalog.bundle",CatalogAddress="catalog";
        public int Schema;
        public string UnityVersion,Platform,CatalogVersion;
        public UltraBundleFile[] Bundles;
    }

    internal enum UltraLoadStage
    {
        Scene=0,
        Files=1,
        Models=2,
        Catalog=3,
        Shaders=4,
        Applying=5,
        Ready=6
    }

    internal sealed class UltraPackage : IDisposable
    {
        private readonly List<AssetBundle> bundles=new List<AssetBundle>();
        private int consumers=1;
        private bool disposed;

        internal UltraCatalog Catalog { get; private set; }
        internal bool IsDisposed=>disposed;
        internal int ConsumerCount=>disposed?0:consumers;

        internal static bool SupportsApi=>SystemInfo.graphicsDeviceType switch
        {
            GraphicsDeviceType.Direct3D11 => Platform=="Windows64",
            GraphicsDeviceType.OpenGLCore => Platform=="Linux64",
            GraphicsDeviceType.Metal => Platform is "OSXUniversal" or "iOS",
            GraphicsDeviceType.Vulkan => Platform=="Android",
            _ => false,
        };

        internal static string Platform=>Application.platform switch
        {
            RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor => "Windows64",
            RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxEditor => "Linux64",
            RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor => "OSXUniversal",
            RuntimePlatform.Android => "Android",
            RuntimePlatform.IPhonePlayer => "iOS",
            _ => "",
        };

        internal static string DirectoryFor(string streamingAssets)=>streamingAssets.TrimEnd('/')+"/Ultra/"+Platform;
        private static bool IsPackaged(string directory)=>directory.StartsWith("jar:file:",StringComparison.Ordinal);
        internal static bool ManifestAvailable(string directory)=>IsPackaged(directory)||
            File.Exists(Path.Combine(directory,UltraManifest.FileName));

        internal void Acquire()
        {
            if(disposed)throw new ObjectDisposedException(nameof(UltraPackage));
            consumers++;
        }

        internal void Release()
        {
            if(disposed)return;
            if(--consumers<=0)ForceDispose();
        }

        internal static async Task<UltraPackage> Open(
            string directory,
            bool allowPilot,
            CancellationToken cancellation,
            Func<Task> yieldFrame=null,
            Action<UltraLoadStage,float> report=null,
            Func<UltraLoadStage,CancellationToken,Task> stageHold=null)
        {
            string platform=Platform,unity=Application.unityVersion;
            long verifiedBytes=0;
            long totalBytes=0;
            report?.Invoke(UltraLoadStage.Files,.10f);
            await NextFrame(yieldFrame);
            cancellation.ThrowIfCancellationRequested();

            string dataPath=Application.dataPath,cachePath=Application.temporaryCachePath;
            var verifyTask=Task.Run(()=>
            {
                string path=IsPackaged(directory)?ExtractPackaged(dataPath,cachePath,platform,unity,cancellation):directory;
                var verified=ReadAndVerify(path,platform,unity,cancellation,
                    total=>Interlocked.Exchange(ref totalBytes,total),
                    delta=>Interlocked.Add(ref verifiedBytes,delta));
                return (path,verified);
            },cancellation);
            while(!verifyTask.IsCompleted)
            {
                long total=Interlocked.Read(ref totalBytes);
                float ratio=total>0?Mathf.Clamp01((float)(Interlocked.Read(ref verifiedBytes)/(double)total)):0f;
                report?.Invoke(UltraLoadStage.Files,.10f+.28f*ratio);
                await NextFrame(yieldFrame);
            }
            var (verifiedDirectory,manifest)=await verifyTask;
            cancellation.ThrowIfCancellationRequested();
            report?.Invoke(UltraLoadStage.Files,.38f);
            if(stageHold!=null)await stageHold(UltraLoadStage.Files,cancellation);
            cancellation.ThrowIfCancellationRequested();

            long bundleTotalBytes=0;
            foreach(var entry in manifest.Bundles)bundleTotalBytes+=entry.Bytes;
            if(bundleTotalBytes<=0)bundleTotalBytes=1;

            var result=new UltraPackage();
            try
            {
                AssetBundle catalogBundle=null;
                long openedBytes=0;
                report?.Invoke(UltraLoadStage.Models,.38f);
                foreach(var file in manifest.Bundles)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var request=AssetBundle.LoadFromFileAsync(Path.Combine(verifiedDirectory,file.Name),file.Crc);
                    while(!request.isDone)
                    {
                        float p=.38f+.27f*Mathf.Clamp01((float)((openedBytes+file.Bytes*Mathf.Clamp01(request.progress))/(double)bundleTotalBytes));
                        report?.Invoke(UltraLoadStage.Models,p);
                        await NextFrame(yieldFrame);
                    }
                    if(request.assetBundle!=null)result.bundles.Add(request.assetBundle);
                    cancellation.ThrowIfCancellationRequested();
                    if(request.assetBundle==null)throw new InvalidDataException("Cannot open Ultra bundle "+file.Name);
                    if(file.Name==UltraManifest.CatalogBundle)catalogBundle=request.assetBundle;
                    openedBytes+=file.Bytes;
                    report?.Invoke(UltraLoadStage.Models,.38f+.27f*Mathf.Clamp01((float)(openedBytes/(double)bundleTotalBytes)));
                }
                if(stageHold!=null)await stageHold(UltraLoadStage.Models,cancellation);
                cancellation.ThrowIfCancellationRequested();

                if(catalogBundle==null)throw new InvalidDataException("Ultra catalog bundle missing");
                report?.Invoke(UltraLoadStage.Catalog,.65f);
                var catalogRequest=catalogBundle.LoadAssetAsync<UltraCatalog>(UltraManifest.CatalogAddress);
                while(!catalogRequest.isDone)
                {
                    report?.Invoke(UltraLoadStage.Catalog,.65f+.07f*Mathf.Clamp01(catalogRequest.progress));
                    await NextFrame(yieldFrame);
                }
                cancellation.ThrowIfCancellationRequested();
                result.Catalog=catalogRequest.asset as UltraCatalog;
                if(result.Catalog==null)throw new InvalidDataException("Ultra catalog asset missing");
                result.Catalog.Validate(manifest.CatalogVersion,allowPilot);
                report?.Invoke(UltraLoadStage.Catalog,.74f);
                if(stageHold!=null)await stageHold(UltraLoadStage.Catalog,cancellation);
                cancellation.ThrowIfCancellationRequested();

                report?.Invoke(UltraLoadStage.Shaders,.75f);
                await NextFrame(yieldFrame);
                cancellation.ThrowIfCancellationRequested();
                if(result.Catalog.ShaderVariants!=null)result.Catalog.ShaderVariants.WarmUp();
                report?.Invoke(UltraLoadStage.Shaders,.82f);
                if(stageHold!=null)await stageHold(UltraLoadStage.Shaders,cancellation);
                cancellation.ThrowIfCancellationRequested();
                return result;
            }
            catch
            {
                result.ForceDispose();
                throw;
            }
        }

        private static async Task NextFrame(Func<Task> yieldFrame)
        {
            if(yieldFrame!=null)await yieldFrame();
            else await Task.Yield();
        }

        // Bundle order is dependency order. Validation precedes every native load.
        internal static UltraManifest ReadAndVerify(string directory,string platform,string unity,CancellationToken cancellation,
            Action<long> onTotalBytes=null,Action<long> onVerifiedBytes=null)
        {
            string path=Path.Combine(directory,UltraManifest.FileName);
            var file=new FileInfo(path);
            if(!file.Exists||file.Length<=0||file.Length>64*1024)throw new InvalidDataException("Ultra manifest missing or oversized");
            var manifest=DecodeManifest(File.ReadAllBytes(path),platform,unity);
            long total=0;
            foreach(var entry in manifest.Bundles)total+=entry.Bytes;
            onTotalBytes?.Invoke(total+manifest.Bundles.Length);

            var buffer=new byte[128*1024];
            foreach(var entry in manifest.Bundles)
            {
                cancellation.ThrowIfCancellationRequested();
                using var stream=new FileStream(Path.Combine(directory,entry.Name),FileMode.Open,FileAccess.Read,FileShare.Read,buffer.Length,FileOptions.SequentialScan);
                if(stream.Length!=entry.Bytes)throw new InvalidDataException("Ultra bundle size mismatch");
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int count;
                while((count=stream.Read(buffer,0,buffer.Length))!=0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    hash.AppendData(buffer,0,count);
                    onVerifiedBytes?.Invoke(count);
                }
                if(!string.Equals(CanonicalHex(hash.GetHashAndReset()),entry.Sha256,StringComparison.Ordinal))
                    throw new InvalidDataException("Ultra bundle hash mismatch");
                onVerifiedBytes?.Invoke(1);
            }
            return manifest;
        }

        private static UltraManifest DecodeManifest(byte[] bytes,string platform,string unity)
        {
            var manifest=StrictJson.Decode<UltraManifest>(bytes);
            if(manifest.Schema!=UltraManifest.CurrentSchema||manifest.UnityVersion!=unity||platform.Length==0||
                manifest.Platform!=platform||string.IsNullOrWhiteSpace(manifest.CatalogVersion)||
                manifest.Bundles==null||manifest.Bundles.Length==0||manifest.Bundles.Length>32)
                throw new InvalidDataException("Incompatible Ultra manifest");

            var names=new HashSet<string>(StringComparer.Ordinal);
            long total=0;
            foreach(var entry in manifest.Bundles)
            {
                if(entry==null||!ValidName(entry.Name)||names.Contains(entry.Name)||entry.Crc==0||
                    entry.Bytes<=0||entry.Bytes>1024L*1024*1024||entry.Sha256?.Length!=64||
                    entry.Dependencies==null)
                    throw new InvalidDataException("Invalid Ultra bundle entry");
                foreach(var dependency in entry.Dependencies)
                    if(!names.Contains(dependency))
                        throw new InvalidDataException("Missing or unordered Ultra dependency");
                names.Add(entry.Name);
                total+=entry.Bytes;
                if(total>6L*1024*1024*1024)throw new InvalidDataException("Ultra package size limit");
            }
            if(!names.Contains(UltraManifest.CatalogBundle))throw new InvalidDataException("Ultra catalog bundle missing");
            return manifest;
        }

        private static string ExtractPackaged(string apk,string cache,string platform,string unity,CancellationToken token)
        {
            using var source=File.OpenRead(apk);
            using var archive=new ZipArchive(source,ZipArchiveMode.Read);
            string prefix="assets/Ultra/"+platform+"/";
            var entry=archive.GetEntry(prefix+UltraManifest.FileName);
            if(entry==null||entry.Length<=0||entry.Length>64*1024)
                throw new InvalidDataException("Packaged Ultra manifest missing");
            string cacheRoot=Path.Combine(cache,"Ultra");
            Directory.CreateDirectory(cacheRoot);
            using var manifestStream=entry.Open();
            using var memory=new MemoryStream((int)entry.Length);
            manifestStream.CopyTo(memory);
            byte[] bytes=memory.ToArray();
            var manifest=DecodeManifest(bytes,platform,unity);
            using var sha=SHA256.Create();
            string destination=Path.Combine(cacheRoot,CanonicalHex(sha.ComputeHash(bytes)));
            if(Directory.Exists(destination))return destination;
            string staging=Path.Combine(cacheRoot,"extract-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                var buffer=new byte[128*1024];
                foreach(var file in manifest.Bundles)
                {
                    var bundled=archive.GetEntry(prefix+file.Name);
                    if(bundled==null||bundled.Length!=file.Bytes)throw new InvalidDataException("Packaged Ultra bundle size mismatch");
                    using var input=bundled.Open();
                    using var output=File.Create(Path.Combine(staging,file.Name));
                    int count;
                    while((count=input.Read(buffer,0,buffer.Length))!=0)
                    {
                        token.ThrowIfCancellationRequested();
                        output.Write(buffer,0,count);
                    }
                }
                File.WriteAllBytes(Path.Combine(staging,UltraManifest.FileName),bytes);
                token.ThrowIfCancellationRequested();
                Directory.Move(staging,destination);
            }
            finally
            {
                if(Directory.Exists(staging))Directory.Delete(staging,true);
            }
            return destination;
        }

        private static string CanonicalHex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();

        private static bool ValidName(string name)
        {
            if(name==null||name.Length>64||!name.EndsWith(".bundle",StringComparison.Ordinal)||name.Length<=7)return false;
            for(int index=0;index<name.Length-7;index++)
            {
                char value=name[index];
                if((value<'a'||value>'z')&&(value<'0'||value>'9')&&value!='-')return false;
            }
            return true;
        }

        public void Dispose()=>Release();

        private void ForceDispose()
        {
            if(disposed)return;
            disposed=true;
            consumers=0;
            Catalog=null;
            for(int index=bundles.Count-1;index>=0;index--)
                if(bundles[index]!=null)bundles[index].Unload(true);
            bundles.Clear();
        }
    }
}
