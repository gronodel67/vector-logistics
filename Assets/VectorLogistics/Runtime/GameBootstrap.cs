using System;
using System.Linq;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        public M0Content Content;
        private void Start()
        {
            #if UNITY_EDITOR || VL_INTERNAL_BUILD
            var arguments=Environment.GetCommandLineArgs();if(arguments.Contains("--m0-map-hashes"))
            {
                try{string output=ReplayRunner.OutputDirectory(arguments);System.IO.Directory.CreateDirectory(output);var maps=new[]{1u,42u,20261101u}.Select(seed=>{uint rng;var cells=VectorLogistics.Core.WorldGenerator.Generate(seed,out rng);return new{seed,hash=VectorLogistics.Core.CanonicalStateWriter.Hex(VectorLogistics.Core.CanonicalStateWriter.Hash(cells)),rng};}).ToArray();System.IO.File.WriteAllText(System.IO.Path.Combine(output,"map-hashes.json"),VectorLogistics.Infrastructure.SystemJson.Write(new{platform=Application.platform.ToString(),generatorVersion=3,maps}));Application.Quit(0);}catch(Exception e){Debug.LogException(e);Application.Quit(1);}return;
            }
            #endif
            if(FindFirstObjectByType<GameHost>()!=null){Destroy(gameObject);return;}
            Application.runInBackground=true;var host=gameObject.AddComponent<GameHost>();try{host.Initialize(Content);}catch(Exception e){Debug.LogException(e);Application.Quit(1);return;}
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(gameObject.scene.name=="M0Benchmark" && !Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--m0-",StringComparison.Ordinal)))gameObject.AddComponent<ReplayRunner>().Initialize(host,new[]{"--m0-benchmark=synthetic"});
#endif
        }
    }
}
