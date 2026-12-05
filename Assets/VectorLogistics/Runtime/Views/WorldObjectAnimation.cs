using System;
using System.Collections.Generic;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    /// <summary>Cached presentation rig. Never writes simulation state or root navigation transforms.</summary>
    public sealed class WorldObjectAnimation
    {
        private sealed class Joint
        {
            public Transform Transform,Leg;public string Name;public Vector3 Position;public Quaternion Rotation;public Bounds Foot;
        }
        private readonly Transform root;
        private readonly Joint[] joints;
        private readonly bool person,truck,machine;
        private readonly WorldActivityEffect effect;
        private Vector3 previous;
        private const float UnloadGateAngle = -90f;
        private float phase,clock,moving,working,service,wheelAngle,rollerAngle,mechanismAngle,carryingBlend,tailgateAngle;
        private bool workTarget,serviceTarget;
        public CargoAnimation Cargo {get;}
        public bool IsPerson=>person;
        public float TravelPhase=>phase;
        public float MotionBlend=>moving;
        public float ServiceBlend=>service;
        public WorldObjectAnimation(GameObject obj,string model,long id,Material activityMaterial=null,Func<Vector3,float> groundHeight=null)
        {
            root=obj.transform;previous=root.position;person=model.StartsWith("Worker",StringComparison.Ordinal);truck=model=="Truck";machine=model=="ConstructionMachine";
            // Static roads, stock markers and walls have no rig work in the frame loop.
            if(!person&&!truck&&!machine&&model!="RecruitmentBus"&&model!="OreMine"&&model!="Steelworks"){joints=Array.Empty<Joint>();return;}
            phase=(id%29)*.217f;clock=(id%37)*.131f;
            var list=new List<Joint>();
            foreach(var t in obj.GetComponentsInChildren<Transform>(true))
            {
                if(t==root)continue;string name=t.name;
                if(name.StartsWith("LOD",StringComparison.Ordinal))name=name.Substring(5);
                var joint=new Joint{Transform=t,Name=name,Position=t.localPosition,Rotation=t.localRotation};
                if(name=="LeftShin"||name=="RightShin"){joint.Leg=t.parent;joint.Foot=t.GetComponent<MeshFilter>().sharedMesh.bounds;}
                if(name=="Tailgate")joint.Foot=t.GetComponent<MeshFilter>().sharedMesh.bounds;
                list.Add(joint);
            }
            joints=list.ToArray();var cargo=root.Find("Cargo");if(cargo!=null)Cargo=new CargoAnimation(cargo,truck,groundHeight);
            if(activityMaterial!=null&&(truck||machine||model=="OreMine"||model=="Steelworks"))effect=WorldActivityEffect.Create(root,model,id,activityMaterial);
        }
        public void SetActivity(bool work,bool servicing=false){workTarget=work;serviceTarget=servicing;}
        public void ResetPosition(){previous=root.position;}
        public void StepCoarse(float dt,bool paused,float decoration=1)
        {
            if(paused||dt<=0)return;Cargo?.Step(dt,decoration);previous=root.position;
        }
        public void Step(float dt,int speed,bool paused,float decoration=1)
            =>Step(dt,speed,paused,decoration,null);

        internal void Step(float dt,int speed,bool paused,float decoration,HighDetail detailed)
        {
            if(paused||dt<=0||joints.Length==0)return;
            var delta=root.position-previous;delta.y=0;previous=root.position;float distance=delta.magnitude;
            float velocity=distance/dt;bool walking=distance>.00002f;
            moving=Mathf.MoveTowards(moving,walking?1:0,dt*7);
            working=Mathf.MoveTowards(working,workTarget&&!walking?1:0,dt*3);
            service=Mathf.MoveTowards(service,serviceTarget||Cargo!=null&&Cargo.InTransition?1:0,dt*2);
            if(truck)
            {
                float gateTarget=Cargo?.UnloadingBoards==true?UnloadGateAngle:-service*38f;
                tailgateAngle=Mathf.MoveTowards(tailgateAngle,gateTarget,dt*400f);
            }
            // Steps follow actual travel; cap cadence at acceleration so feet remain readable.
            phase=Mathf.Repeat(phase+Mathf.Min(distance/1.18f*Mathf.PI*2,dt*15.5f),Mathf.PI*2);
            clock=Mathf.Repeat(clock+dt*Mathf.Min(Mathf.Max(1,speed),1.65f),Mathf.PI*200);
            mechanismAngle=Mathf.Repeat(mechanismAngle+dt*30*working,360);
            wheelAngle=Mathf.Repeat(wheelAngle+Vector3.Dot(delta,root.forward)/.34f*Mathf.Rad2Deg,360);
            rollerAngle=Mathf.Repeat(rollerAngle+Vector3.Dot(delta,root.forward)/.24f*Mathf.Rad2Deg,360);
            Cargo?.Step(dt,decoration,tailgateAngle==UnloadGateAngle);
            carryingBlend=Mathf.MoveTowards(carryingBlend,Cargo!=null&&Cargo.Visible?1:0,dt*4);
            effect?.Step(dt,truck?walking:workTarget&&!walking,decoration);
            float run=Mathf.Clamp01((velocity-2.4f)/3),swing=Mathf.Sin(phase),other=Mathf.Sin(phase+Mathf.PI);
            float gait=moving*(decoration==0?.35f:1),breathe=Mathf.Sin(clock*2.1f)*decoration;
            foreach(var joint in joints)
            {
                var t=joint.Transform;var pos=joint.Position;var rotation=Vector3.zero;
                bool left=joint.Name.StartsWith("Left",StringComparison.Ordinal);float step=left?swing:other;
                if(person)
                {
                    switch(joint.Name)
                    {
                        case "LeftLeg":case "RightLeg":rotation.x=step*19*gait;break;
                        case "LeftShin":case "RightShin":rotation.x=Mathf.Max(0,-step)*(24+run*10)*gait;break;
                        case "LeftArm":case "RightArm":
                            rotation.x=Mathf.Lerp(-step*15*gait,-24,carryingBlend);
                            rotation.x=Mathf.Lerp(rotation.x,-28+Mathf.Sin(clock*6+(left?0:.4f))*16,working);
                            break;
                        case "LeftForearm":case "RightForearm":rotation.x=Mathf.Lerp(-8-run*12*moving,-48,carryingBlend);rotation.x=Mathf.Lerp(rotation.x,-42+Mathf.Sin(clock*6+1)*12,working);break;
                        case "Torso":rotation.x=working*3;rotation.z=swing*1.2f*moving*decoration;pos.y+=breathe*.004f+(1-Mathf.Cos(phase*2))*.008f*moving*decoration;break;
                        case "Head":rotation.y=Mathf.Sin(clock*.67f)*5*(1-moving)*decoration;rotation.x=-working*5;break;
                    }
                }
                else
                {
                    if(joint.Name.EndsWith("Wheel",StringComparison.Ordinal))rotation.x=wheelAngle;
                    if(joint.Name.Contains("TrackRoller"))rotation.x=rollerAngle;
                    if(joint.Name=="Tailgate")
                    {
                        rotation.x=tailgateAngle;
                        var upperHinge=Vector3.up*joint.Foot.max.y;
                        pos+=joint.Rotation*(upperHinge-Quaternion.Euler(rotation)*upperHinge);
                    }
                    if(machine)
                    {
                        float cycle=(.5f+.5f*Mathf.Sin(clock*1.4f))*working;
                        if(joint.Name=="Boom")rotation.x=-cycle*4;
                        if(joint.Name=="Stick")rotation.x=cycle*7;
                        if(joint.Name=="Bucket")rotation.x=-cycle*12;
                    }
                    if(joint.Name=="Fan"||joint.Name=="Pulley")rotation.z=mechanismAngle*(joint.Name=="Fan"?7:3);
                }
                // Cargo owns its local pose, including transfer and carry settling.
                if(joint.Name=="Cargo")continue;
                if(detailed!=null)
                {
                    float strength=person?moving*(1-carryingBlend):machine?working:0;
                    if(strength>0)
                        rotation.x+=strength*decoration*detailed.SecondaryPitch(joint.Name,
                            (person?phase:clock*1.4f)/(2*Mathf.PI));
                }
                t.localPosition=pos;t.localRotation=joint.Rotation*Quaternion.Euler(rotation);
            }
            if(person)
            {
                // Ground the complete boot envelope for each LOD, including its toe and heel.
                // Only lift the swing leg when needed; navigation remains the sole root owner.
                var inverse=root.worldToLocalMatrix;
                foreach(var joint in joints)if(joint.Leg!=null)
                {
                    var matrix=inverse*joint.Transform.localToWorldMatrix;var ext=joint.Foot.extents;
                    float bottom=matrix.MultiplyPoint3x4(joint.Foot.center).y-Mathf.Abs(matrix.m10)*ext.x-Mathf.Abs(matrix.m11)*ext.y-Mathf.Abs(matrix.m12)*ext.z;
                    if(bottom<0)joint.Leg.localPosition+=Vector3.up*-bottom;
                }
            }
        }
    }

    /// <summary>One coalesced target, no unbounded event queue. Transfer takes real time at every game speed.</summary>
    public sealed class CargoAnimation
    {
        public const float TransferSeconds=.8f;
        private readonly Transform cargo;private readonly MeshFilter filter;private readonly Vector3 bindPosition,bindScale;
        private readonly bool truck;
        private readonly Func<Vector3,float> groundHeight;
        private Mesh targetMesh;
        private long targetQuantity;
        private float from,target,current,elapsed=TransferSeconds;
        private bool initialized,shownBoards,targetBoards;
        private Resource? shownResource,targetResource;
        private Transform outgoing;
        private MeshFilter outgoingFilter;
        private MeshRenderer outgoingRenderer;
        private float exitAge,exitBottom;
        private Vector3 fallStart,fallEnd;
        private Quaternion fallRotation;
        private const float SlideSeconds = .44f, FallSeconds = .30f, SettleSeconds = .12f;
        // Leave room for the top-hinged panel to swing over the back of the bed.
        private const float BoardBedOffset = .17f;
        public bool Visible=>cargo.gameObject.activeSelf;
        internal MeshRenderer Renderer { get; }
        internal Resource? ShownResource=>shownResource;
        internal MeshRenderer DepartingBoards=>BoardBundleActive?outgoingRenderer:null;
        private bool BoardBundleActive => outgoing != null && outgoing.gameObject.activeSelf;
        public bool UnloadingBoards => BoardBundleActive || shownBoards && target < current;
        public bool InTransition=>UnloadingBoards||elapsed<TransferSeconds||filter.sharedMesh!=targetMesh&&current>0;
        public float Fill=>current;
        public CargoAnimation(Transform node,bool vehicle,Func<Vector3,float> groundHeight=null)
        {
            cargo=node;truck=vehicle;filter=node.GetComponent<MeshFilter>();bindPosition=node.localPosition;bindScale=node.localScale;
            Renderer=node.GetComponent<MeshRenderer>();
            this.groundHeight=groundHeight;
        }
        public void SetTarget(Mesh mesh,long quantity,bool snap=false,Resource? resource=null)
        {
            quantity=Math.Max(0,quantity);if(quantity==0)mesh=null;
            if(initialized&&mesh==targetMesh&&quantity==targetQuantity&&!snap)
            {
                targetResource=mesh!=null?resource:null;
                if(filter.sharedMesh==mesh)shownResource=targetResource;
                return;
            }
            bool retiring=initialized&&mesh==targetMesh&&filter.sharedMesh!=mesh&&current>.001f;
            initialized=true;targetMesh=mesh;targetQuantity=quantity;targetBoards=truck&&mesh!=null&&resource==Resource.Boards;
            targetResource=mesh!=null?resource:null;
            if(retiring&&!snap)return;
            float fill=quantity==0?0:truck?Mathf.Clamp(.28f+Mathf.Sqrt(quantity)*.13f,.28f,1):1;
            if(current<=.001f)ShowTargetMesh();
            from=current;target=filter.sharedMesh!=mesh&&current>.001f?0:fill;elapsed=0;
            if(snap)
            {
                if(BoardBundleActive)outgoing.gameObject.SetActive(false);
                ShowTargetMesh();from=current=target=fill;elapsed=TransferSeconds;Apply(0);
            }
            else if(filter.sharedMesh==mesh)shownResource=targetResource;
        }
        private void ShowTargetMesh()
        {
            filter.sharedMesh=targetMesh;
            shownBoards=targetBoards;
            shownResource=targetResource;
        }
        public void Step(float dt,float decoration=1,bool gateOpen=false)
        {
            if(!initialized)return;
            if(BoardBundleActive)
            {
                StepBoardBundle(dt);
                return;
            }
            if(shownBoards&&target<current)
            {
                if(gateOpen)StartBoardBundle();
                return;
            }
            elapsed=Mathf.Min(TransferSeconds,elapsed+dt);float t=elapsed/TransferSeconds;t=t*t*(3-2*t);current=Mathf.Lerp(from,target,t);
            if(elapsed>=TransferSeconds&&filter.sharedMesh!=targetMesh)
            {
                ShowTargetMesh();from=current=0;target=targetQuantity==0?0:truck?Mathf.Clamp(.28f+Mathf.Sqrt(targetQuantity)*.13f,.28f,1):1;elapsed=target>0?0:TransferSeconds;
            }
            Apply(decoration);
        }
        private void StartBoardBundle()
        {
            if(outgoing==null)
            {
                var obj=new GameObject("Unloading boards",typeof(MeshFilter),typeof(MeshRenderer));
                outgoing=obj.transform;
                outgoing.SetParent(cargo.parent,false);
                outgoingFilter=obj.GetComponent<MeshFilter>();
                outgoingRenderer=obj.GetComponent<MeshRenderer>();
                outgoingRenderer.sharedMaterial=Renderer.sharedMaterial;
            }
            var mesh=filter.sharedMesh;
            outgoingFilter.sharedMesh=mesh;
            outgoing.localScale=Vector3.Scale(bindScale,new Vector3(1,current-target,1));
            // Split the load at the current height. The departing piece keeps this shape for the whole trip.
            exitBottom=bindPosition.y+mesh.bounds.size.y*bindScale.y*target;
            exitAge=0;
            current=from=target;
            elapsed=TransferSeconds;
            Apply(0);
            outgoing.gameObject.SetActive(true);
            StepBoardBundle(0);
        }
        private void StepBoardBundle(float dt)
        {
            float nextAge=exitAge+dt;
            var parent=cargo.parent;
            float bottomOffset=outgoingFilter.sharedMesh.bounds.min.y*outgoing.localScale.y;
            if(exitAge<SlideSeconds)
            {
                // The front of the stack must clear the bed before the drop begins.
                float rear=-1.57f-outgoingFilter.sharedMesh.bounds.max.z*outgoing.localScale.z-.05f;
                float slide=Mathf.Clamp01(nextAge/SlideSeconds);
                var local=new Vector3(bindPosition.x,exitBottom-bottomOffset,Mathf.Lerp(bindPosition.z+BoardBedOffset,rear,slide*slide));
                fallRotation=parent.rotation;
                outgoing.SetPositionAndRotation(parent.TransformPoint(local),fallRotation);
                if(nextAge>=SlideSeconds)
                {
                    fallStart=outgoing.position;
                    fallEnd=parent.TransformPoint(local+Vector3.back*.65f);
                    float ground=groundHeight?.Invoke(fallEnd)??parent.position.y;
                    fallEnd.y=Mathf.Min(fallStart.y,ground-bottomOffset);
                }
            }
            if(nextAge>=SlideSeconds)
            {
                float fall=Mathf.Clamp01((nextAge-SlideSeconds)/FallSeconds);
                float travel=1f-(1f-fall)*(1f-fall);
                var position=Vector3.Lerp(fallStart,fallEnd,travel);
                position.y=Mathf.Lerp(fallStart.y,fallEnd.y,fall*fall);
                outgoing.SetPositionAndRotation(position,fallRotation);
            }
            exitAge=nextAge;
            if(exitAge>=SlideSeconds+FallSeconds+SettleSeconds)outgoing.gameObject.SetActive(false);
        }
        private void Apply(float decoration)
        {
            cargo.gameObject.SetActive(current>.0001f&&filter.sharedMesh!=null);
            // Payload layers settle vertically; a small bounded lift/slide reads as pallet handling.
            float lift=Mathf.Sin(Mathf.PI*elapsed/TransferSeconds)*.12f*decoration;
            // Resource meshes have different pivots: keep the bottom on the bed as fill changes.
            float support=truck&&filter.sharedMesh!=null?-filter.sharedMesh.bounds.min.y*bindScale.y*Mathf.Max(.001f,current):0;
            float longitudinalOffset=shownBoards?BoardBedOffset:truck?-lift*.7f:0;
            cargo.localPosition=bindPosition+new Vector3(0,support+lift,longitudinalOffset);
            cargo.localScale=Vector3.Scale(bindScale,new Vector3(1,Mathf.Max(.001f,current),1));
        }
    }
}
