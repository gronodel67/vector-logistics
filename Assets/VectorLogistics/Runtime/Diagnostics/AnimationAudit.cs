#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed class AnimationAudit : MonoBehaviour
    {
        private GameHost host;private string output;private readonly List<object> clips=new List<object>();
        private readonly List<GameObject> fixtures=new List<GameObject>();private float windTime=31;private bool passed=true;
        public void Initialize(GameHost game,string directory){host=game;output=directory;StartCoroutine(Run());}
        private IEnumerator Capture(string directory,int frame)
        {
            yield return new WaitForEndOfFrame();var pixels=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(directory,frame.ToString("D3")+".png"),pixels.EncodeToPNG());Destroy(pixels);
        }
        private GameObject Fixture(int model,Vector3 position,int lod)
        {
            var obj=Instantiate(host.Content.Models[model]);fixtures.Add(obj);obj.transform.SetPositionAndRotation(position,Quaternion.identity);obj.GetComponent<LODGroup>().ForceLOD(lod);return obj;
        }
        private void Clear(){foreach(var obj in fixtures)Destroy(obj);fixtures.Clear();}
        private IEnumerator Clip(string name,int model,int lod,int speed,string action)
        {
            Clear();var obj=Fixture(model,Vector3.zero,lod);var rig=new WorldObjectAnimation(obj,host.Content.Models[model].name,101,host.Content.ActivityMaterial);
            bool person=model==7||model==35,industrial=model==3||model==4;var focus=industrial?new Vector3(4,4,4):new Vector3(0,person?1:1.3f,0);
            var offset=industrial?new Vector3(16,11,-18):person?new Vector3(3.6f,1.8f,4.3f):new Vector3(5,3.5f,-6);
            var camera=Camera.main;camera.transform.position=focus+offset;camera.transform.LookAt(focus);
            rig.SetActivity(action=="work",action=="unload");
            if(action=="carry"||action=="unload")rig.Cargo.SetTarget(host.Content.Models[18].GetComponent<MeshFilter>().sharedMesh,10,true,Resource.Boards);
            string path=Path.Combine(output,name);Directory.CreateDirectory(path);var samples=new List<object>();bool held=true;
            for(int frame=0;frame<30;frame++)
            {
                if(action=="unload"&&frame==8)rig.Cargo.SetTarget(null,0);
                if(action=="unload"&&frame==16)rig.SetActivity(false,false);
                bool pause=action=="unload"?frame>=13&&frame<17:frame>=20&&frame<24;var before=obj.GetComponentsInChildren<Transform>(true).Select(t=>t.localToWorldMatrix).ToArray();
                for(int step=0;step<5;step++)
                {
                    if(!pause&&(action=="walk"||action=="carry")){var delta=Vector3.forward*.022f*speed;obj.transform.position+=delta;camera.transform.position+=delta;}
                    rig.Step(.02f,speed,pause);windTime+=.02f;
                }
                if(pause){var after=obj.GetComponentsInChildren<Transform>(true);for(int i=0;i<after.Length;i++)if(after[i].name!="Activity dust"&&after[i].name!="Process vapour")held&=before[i]==after[i].localToWorldMatrix;}
                Shader.SetGlobalFloat("_VLWindTime",windTime);Shader.SetGlobalFloat("_VLWindStrength",1);
                samples.Add(new{frame,presentationSeconds=(frame+1)*.1f,paused=pause,phase=rig.TravelPhase,move=rig.MotionBlend,cargo=rig.Cargo?.Fill,service=rig.ServiceBlend});
                yield return null;yield return Capture(path,frame);
            }
            clips.Add(new{name,model=host.Content.Models[model].name,lod,speed,action,frames=30,fps=10,pauseHeld=held,samples});
            passed&=held;if(action=="unload")passed&=!rig.Cargo.Visible;
        }
        private IEnumerator Foliage(int lod)
        {
            Clear();Fixture(19,Vector3.zero,lod);Fixture(26,new Vector3(5,0,2),lod);
            for(int i=0;i<30;i++){var obj=Fixture(27+i%7,new Vector3(i%6-2.5f,0,-2-i/6*.65f),lod);obj.transform.localScale=Vector3.one*1.6f;}
            var camera=Camera.main;camera.transform.position=new Vector3(10,6,-12);camera.transform.LookAt(new Vector3(1,2.5f,0));string name="wind-lod"+lod;string path=Path.Combine(output,name);Directory.CreateDirectory(path);
            for(int frame=0;frame<30;frame++){windTime+=.1f;Shader.SetGlobalFloat("_VLWindTime",windTime);Shader.SetGlobalFloat("_VLWindStrength",1);yield return null;yield return Capture(path,frame);}
            clips.Add(new{name,lod,frames=30,fps=10,scope="static roots; shader wind continues while gameplay paused"});
        }
        private IEnumerator Run()
        {
            host.HarnessMode=true;host.NewM0DiagnosticGame(20261101);host.SetSpeed(0);host.Ui.Close();host.Settings.Animations=0;host.Settings.ReducedMotion=false;UiTheme.MotionMode=0;
            host.Settings.Quality=GraphicsPreset.Medium;host.Settings.Width=1280;host.Settings.Height=720;host.ApplyDiagnosticSettings();
            host.World.gameObject.SetActive(false);host.Ui.Canvas.gameObject.SetActive(false);host.CameraController.enabled=false;host.DayNight.Apply(.5);
            Screen.SetResolution(1280,720,false);QualitySettings.vSyncCount=0;Application.targetFrameRate=60;for(int i=0;i<5;i++)yield return null;
            var floorMaterial=new Material(host.Content.Palette[0]);floorMaterial.SetTexture("_BaseMap",Texture2D.whiteTexture);floorMaterial.SetColor("_BaseColor",new Color(.25f,.31f,.32f));
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Animation review platform";floor.transform.position=new Vector3(0,-.12f,5);floor.transform.localScale=new Vector3(160,.2f,160);floor.GetComponent<Renderer>().sharedMaterial=floorMaterial;
            foreach(int lod in new[]{0,1})foreach(int speed in new[]{1,2,4})yield return Clip("walk-lod"+lod+"-x"+speed,7,lod,speed,"walk");
            yield return Clip("carry-lod1",35,1,1,"carry");yield return Clip("worker-build",7,0,1,"work");
            foreach(int speed in new[]{1,2,4})yield return Clip("truck-unload-x"+speed,5,0,speed,"unload");
            yield return Clip("truck-drive",5,1,1,"walk");yield return Clip("excavator-work",6,0,1,"work");
            yield return Clip("mine-work",3,1,1,"work");yield return Clip("steelworks-work",4,0,1,"work");
            yield return Foliage(0);yield return Foliage(1);Clear();Destroy(floor);Destroy(floorMaterial);
            // A separate integrated gameplay sequence uses unchanged simulation and navigation.
            host.World.gameObject.SetActive(true);host.Ui.Canvas.gameObject.SetActive(true);host.CameraController.enabled=true;
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};while(driver.Simulation.CurrentTick<3200)driver.Step();
            host.InstallSimulation(driver.Simulation);host.SetSpeed(0);host.Ui.Close();host.World.ManualPresentation=true;host.World.Paused=false;host.World.SimulationSpeed=4;host.CameraController.Distance=42;host.CameraController.Target=host.World.Position(new CellPos(14,17));host.CameraController.Snap();
            string gameplay=Path.Combine(output,"gameplay-x4");Directory.CreateDirectory(gameplay);
            for(int frame=0;frame<60;frame++){for(int i=0;i<4;i++){driver.Step();host.InstallHarnessReference(driver.Simulation);host.RefreshState();host.World.Paused=false;host.World.StepPresentation(.025f);}yield return null;yield return Capture(gameplay,frame);}
            File.WriteAllText(Path.Combine(output,"animation.json"),SystemJson.Write(new{build=host.Content.BuildId,width=Screen.width,height=Screen.height,passed,clips,gameplay=new{speed=4,frames=60,fps=10,tick=driver.Simulation.CurrentTick,hash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash())},scope="native framebuffer sequences; fixture poses sampled at 10 Hz with five 20 ms presentation substeps; separate integrated gameplay; no target hardware qualification"}));Application.Quit(passed?0:1);
        }
    }
}
#endif
