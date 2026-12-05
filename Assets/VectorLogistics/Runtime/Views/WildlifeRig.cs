using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace VectorLogistics.Runtime
{
    public sealed class WildlifeRig : MonoBehaviour
    {
        internal const string Crow="wildlife.Crow",Deer="wildlife.RoeDeer";
        internal static readonly string[] CrowClips={"GroundIdle","Peck","Flap","Glide","Takeoff","Land"};
        internal static readonly string[] DeerClips={"Idle","Graze","Walk","Trot","Alert","Turn"};
        internal static readonly Bounds CrowBounds=new Bounds(new Vector3(0,.20f,0),new Vector3(1.05f,.95f,.90f));
        public Animator Animator;
        public AnimationClip[] Clips;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable[] tracks;
        private int current=-1,previous=-1;
        private float time,blend;

        internal static bool IsWildlife(string id)=>id==Crow||id==Deer;

        internal bool IsReady(string id)
        {
            if(Animator==null||Animator.avatar==null||!Animator.avatar.isValid||Animator.avatar.isHuman||
                Animator.applyRootMotion||!Animator.transform.IsChildOf(transform)||Clips==null||Clips.Length!=6)return false;
            var names=id==Crow?CrowClips:DeerClips;
            for(int i=0;i<names.Length;i++)
                if(Clips[i]==null||Clips[i].legacy||Clips[i].isHumanMotion||Clips[i].length<=0||
                    !string.Equals(ClipName(Clips[i].name),names[i],StringComparison.Ordinal))return false;
            return true;
        }

        internal static string ClipName(string name)=>name.StartsWith("Rig|",StringComparison.Ordinal)?name.Substring(4):name;

        private void Awake()
        {
            if(Clips==null||Clips.Length==0||Clips[0]==null||ClipName(Clips[0].name)!=CrowClips[0])return;
            // Catalog bundles authored before the pose audit used a shorter envelope.
            foreach(var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))skin.localBounds=CrowBounds;
        }

        private void Prepare()
        {
            if(graph.IsValid())return;
            Animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            graph=PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer=AnimationMixerPlayable.Create(graph,Clips.Length);
            tracks=new AnimationClipPlayable[Clips.Length];
            for(int i=0;i<tracks.Length;i++)
            {
                tracks[i]=AnimationClipPlayable.Create(graph,Clips[i]);
                tracks[i].SetSpeed(0);
                graph.Connect(tracks[i],0,mixer,i);
            }
            AnimationPlayableOutput.Create(graph,"Wildlife",Animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        internal void Pose(int clip,float phase,float delta)
        {
            Prepare();
            if(clip!=current)
            {
                if(previous>=0)mixer.SetInputWeight(previous,0);
                previous=current;current=clip;blend=previous<0?1:0;
            }
            blend=Mathf.Min(1,blend+delta*6);
            if(previous>=0)
            {
                tracks[previous].SetTime(time);
                mixer.SetInputWeight(previous,1-blend);
                if(blend>=1)previous=-1;
            }
            float next=Mathf.Clamp01(phase)*Clips[clip].length;
            tracks[clip].SetTime(next);
            mixer.SetInputWeight(clip,blend);
            graph.Evaluate(0);
            if(previous<0)time=next;
        }

        internal void Release(){if(graph.IsValid())graph.Destroy();}
        private void OnDestroy()=>Release();
    }
}
