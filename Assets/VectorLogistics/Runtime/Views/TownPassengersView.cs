using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        private sealed class TownPersonView {public Worker Worker;public long Group;public bool Ending,Spawn;}
        private sealed class TownBusPose {public Vector3 Position;public Quaternion Heading;public long Unload,Board;}
        private readonly Dictionary<long,TownPersonView> townPeopleViews=new Dictionary<long,TownPersonView>();
        private readonly Dictionary<long,Queue<TownBusPose>> townBusPoses=new Dictionary<long,Queue<TownBusPose>>();
        private readonly Dictionary<long,TownBusPose> townBusFinishedPoses=new Dictionary<long,TownBusPose>();
        private readonly HashSet<long> townUnloaded=new HashSet<long>(),townBoarded=new HashSet<long>(),townUnloadQueued=new HashSet<long>(),townBoardQueued=new HashSet<long>(),townGroupSeen=new HashSet<long>();
        private readonly HashSet<long> townHouseholdShown=new HashSet<long>();
        private readonly HashSet<long> townEnteredProxies=new HashSet<long>();
        private readonly HashSet<long> townBoardedPeople=new HashSet<long>();
        private readonly List<object> townPresentationTransitions=new List<object>();
        private readonly HashSet<long> townReturning=new HashSet<long>();
        private readonly List<Worker> townVisiblePeople=new List<Worker>();
        private readonly HashSet<long> townAnimatedPeople=new HashSet<long>();
        private readonly HashSet<long> townSpawnedPeople=new HashSet<long>();
        private readonly List<long> townProxyIds=new List<long>();
        private Vector3 TownDoor=>Position(state.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access)+Offset(new Vector3(0,0,1.05f));
        private Vector3 TownBoardDoor=>Position(state.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access)+Offset(new Vector3(0,0,-3.2f));
        private long townBoardingAtDoor;
        private Vector3 TownBoardingGoal(long group)=>TownBoardDoor+(group!=0&&group==townBoardingAtDoor?Vector3.zero:Offset(Vector3.back*10));
        private void PrepareTownPassengers(bool snap)
        {
            townSpawnedPeople.Clear();if(state.Town==null)return;
            if(snap){townPeopleViews.Clear();townBusPoses.Clear();townUnloaded.Clear();townBoarded.Clear();townUnloadQueued.Clear();townBoardQueued.Clear();townGroupSeen.Clear();townHouseholdShown.Clear();foreach(var g in state.Town.Passengers){if(g.Stage==PassengerStage.Walking||g.Stage==PassengerStage.Completed)townUnloaded.Add(g.Id);if(g.Outgoing&&g.Stage==PassengerStage.Outbound||g.Stage==PassengerStage.Completed)townBoarded.Add(g.Id);if(!g.Outgoing&&g.Stage==PassengerStage.Completed)townHouseholdShown.Add(g.Id);}}
            if(snap){townBoardingAtDoor=0;townReturning.Clear();townBusFinishedPoses.Clear();townEnteredProxies.Clear();townBoardedPeople.Clear();townPresentationTransitions.Clear();}foreach(var g in state.Town.Passengers.Where(g=>g.Stage==PassengerStage.Returning||g.Stage==PassengerStage.ReturningBus)){townReturning.Add(g.Id);if(snap&&g.Stage==PassengerStage.Returning)townUnloaded.Add(g.Id);if(snap&&g.Stage==PassengerStage.ReturningBus)townBoarded.Add(g.Id);}
            var metadata=state.Town.People.ToDictionary(p=>p.WorkerId);
            var groups=state.Town.Recruitment.SelectMany(o=>o.Seats).Where(b=>b.WorkerId!=0).ToDictionary(b=>b.WorkerId,b=>b.GroupId);
            var current=state.Workers.ToDictionary(w=>w.Id);townVisiblePeople.Clear();
            foreach(var w in state.Workers)
            {
                var p=metadata[w.Id];townPeopleViews.TryGetValue(w.Id,out var view);
                if(p.Presence==Presence.OnMap)
                {
                    long group=groups.TryGetValue(w.Id,out long incoming)?incoming:0;
                    if(group!=0&&!townUnloaded.Contains(group))continue;
                    if(view==null)view=new TownPersonView{Spawn=group!=0&&!snap};view.Worker=w;view.Ending=false;view.Group=0;townPeopleViews[w.Id]=view;townVisiblePeople.Add(w);
                }
                else if(view!=null&&p.Employment==Employment.Leaving&&!townBoarded.Contains(p.GroupId)&&!townBoardedPeople.Contains(w.Id))
                {view.Ending=true;view.Group=p.GroupId;townVisiblePeople.Add(view.Worker);}
            }
            foreach(var pair in townPeopleViews.ToArray())
            {
                if(!current.ContainsKey(pair.Key)&&pair.Value.Ending&&!townBoarded.Contains(pair.Value.Group)&&!townBoardedPeople.Contains(pair.Key))townVisiblePeople.Add(pair.Value.Worker);
                else if(!townVisiblePeople.Any(w=>w.Id==pair.Key))townPeopleViews.Remove(pair.Key);
            }
        }
        private IEnumerable<Worker> PresentationWorkers()=>state.Town==null?state.Workers.Where(w=>w.Employed):townVisiblePeople;
        private Vector3 TownPersonPosition(Worker w,Vector3 normal)
        {
            if(state.Town!=null&&townPeopleViews.TryGetValue(w.Id,out var view)){if(view.Ending)return TownBoardingGoal(view.Group);if(view.Spawn)return TownBoardDoor;}return normal;
        }
        private bool TownPersonSpawning(long id)=>state.Town!=null&&townPeopleViews.TryGetValue(id,out var view)&&view.Spawn&&!view.Ending;
        private bool TownPersonEnding(long id)=>state.Town!=null&&townPeopleViews.TryGetValue(id,out var view)&&view.Ending;
        private void PresentTownGroups(bool snap)
        {
            townProxyIds.Clear();if(state.Town==null)return;
            foreach(var g in state.Town.Passengers.Where(g=>g.WorkerIds.Count==0&&g.Slots.Count>0&&(g.Stage!=PassengerStage.Cancelled||townGroupSeen.Contains(g.Id))))
            {
                bool returning=townReturning.Contains(g.Id);bool walking=(g.Stage==PassengerStage.Walking||g.Stage==PassengerStage.Returning)&&(g.Outgoing||townUnloaded.Contains(g.Id));
                bool delayed=!g.Outgoing&&g.Stage==PassengerStage.Completed&&townUnloaded.Contains(g.Id)&&!townHouseholdShown.Contains(g.Id);
                if(!walking&&!delayed&&!townGroupSeen.Contains(g.Id))continue;
                if((g.Outgoing||returning)&&townBoarded.Contains(g.Id)){townGroupSeen.Remove(g.Id);continue;}
                var destination=g.Outgoing||returning?TownBoardingGoal(g.Id):Position(state.Buildings.Single(b=>b.Id==g.HouseId).Access);
                bool ending=g.Stage!=PassengerStage.Walking&&g.Stage!=PassengerStage.Returning;
                int count=Mathf.Min(3,g.Slots.Count);
                for(int i=0;i<count;i++)
                {
                    long id=long.MinValue/2+g.Id*8+i;if(townEnteredProxies.Contains(id)||townBoardedPeople.Contains(id))continue;var offset=Offset(new Vector3((i-(count-1)*.5f)*.85f,0,.1f*(i%2)));
                    // The travelling formation fans out, but its final queue
                    // shares the actual entrance. Body-safe goal reservations
                    // choose distinct nearby positions for every visible person.
                    Vector3 raw=ending?destination:MotionPosition(g.Motion,false)+offset;
                    bool spawn=!townGroupSeen.Contains(g.Id)&&!snap;var obj=View(id,7,spawn?TownBoardDoor+offset:raw,transform.rotation,"town passenger",snap);positions[id]=raw;if(spawn)townSpawnedPeople.Add(id);obj.GetComponent<EntityIdentity>().Id=id;townProxyIds.Add(id);
                }
                townGroupSeen.Add(g.Id);
            }
            foreach(var view in townPeopleViews.Values)view.Spawn=false;
        }
        private void BindTownGroups()
        {
            foreach(long id in townProxyIds)if(entities.TryGetValue(id,out var obj))traffic.Bind(id,obj,positions[id],obj.transform.rotation,true,false,false,presentationConfig.WorkerSpeed*.01f,coherentWalk:true,preserveSpawn:townSpawnedPeople.Contains(id),compactQueue:true);
        }
        private void EnqueueTownBus(Vehicle bus,ref Vector3 position,ref Quaternion heading,bool snap)
        {
            if(state.Town==null||bus.Kind!=VehicleKind.Bus)return;
            if(!townBusPoses.TryGetValue(bus.Id,out var queue)){queue=new Queue<TownBusPose>();townBusPoses[bus.Id]=queue;}
            var group=state.Town.Passengers.FirstOrDefault(g=>g.Id==bus.OrderId);
            if(snap)
            {
                queue.Clear();
                if(group!=null&&(group.Stage==PassengerStage.Walking||group.Stage==PassengerStage.Completed))townUnloadQueued.Add(group.Id);
                if(group!=null&&(group.Stage==PassengerStage.Outbound||group.Stage==PassengerStage.ReturningBus))townBoardQueued.Add(group.Id);
                queue.Enqueue(new TownBusPose{Position=position,Heading=heading});return;
            }
            var camp=Position(state.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access)+Offset(new Vector3(0,0,-1.1f));
            Quaternion arrivalHeading=queue.Count>0?queue.Last().Heading:townBusFinishedPoses.TryGetValue(bus.Id,out var previous)?previous.Heading:heading;
            if(group!=null&&!group.Outgoing&&(group.Stage==PassengerStage.Walking||group.Stage==PassengerStage.Completed)&&townUnloadQueued.Add(group.Id))queue.Enqueue(new TownBusPose{Position=camp,Heading=arrivalHeading,Unload=group.Id});
            if(group!=null&&group.Outgoing&&group.Stage==PassengerStage.Outbound&&townBoardQueued.Add(group.Id))queue.Enqueue(new TownBusPose{Position=camp,Heading=arrivalHeading,Board=group.Id});
            if(group!=null&&group.Stage==PassengerStage.ReturningBus&&townBoardQueued.Add(group.Id))queue.Enqueue(new TownBusPose{Position=camp,Heading=arrivalHeading,Board=group.Id});
            var last=queue.LastOrDefault();if(last==null||(last.Position-position).sqrMagnitude>.001f||Quaternion.Angle(last.Heading,heading)>1)
            {
                // Keep the corner and first sample of a new lane, plus every
                // boarding/unloading marker. Merge only the rest of a straight
                // run, so a local body-safe bypass can target its clear end
                // instead of an intermediate sample inside a stopped truck.
                bool merged=false;if(queue.Count>=3&&last.Unload==0&&last.Board==0&&Quaternion.Angle(last.Heading,heading)<.01f)
                {
                    var tail=queue.Skip(queue.Count-3).ToArray();var a=tail[1].Position-tail[0].Position;var b=last.Position-tail[1].Position;var c=position-last.Position;
                    if(a.sqrMagnitude>.0001f&&b.sqrMagnitude>.0001f&&c.sqrMagnitude>.0001f&&Quaternion.Angle(tail[0].Heading,heading)<.01f&&Quaternion.Angle(tail[1].Heading,heading)<.01f&&Vector3.Dot(a.normalized,b.normalized)>.99999f&&Vector3.Dot(b.normalized,c.normalized)>.99999f)
                    {last.Position=position;merged=true;}
                }
                if(!merged)queue.Enqueue(new TownBusPose{Position=position,Heading=heading});
            }
            if(queue.Count>0){position=queue.Peek().Position;heading=queue.Peek().Heading;}
        }
        private bool TownReadyToBoard(long group,out bool changed)
        {
            bool boarded=false;
            bool Ready(long id)
            {
                if(townBoardedPeople.Contains(id))return true;
                if(!entities.TryGetValue(id,out var obj))return false;
                var agent=traffic.Agents.FirstOrDefault(a=>a.Id==id);
                if(agent==null||(agent.Position-agent.Goal).sqrMagnitude>=.12f||(obj.transform.position-TownBoardDoor).sqrMagnitude>=16)return false;
                townBoardedPeople.Add(id);boarded=true;townPresentationTransitions.Add(new{tick=state.Tick,group,person=id,kind="board",position=obj.transform.position.ToString("F4"),entryDistance=Vector3.Distance(obj.transform.position,TownBoardDoor),goalDistance=Vector2.Distance(agent.Position,agent.Goal)});return true;
            }
            bool all=true;var passenger=state.Town.Passengers.Single(g=>g.Id==group);
            foreach(long id in passenger.WorkerIds)if(!Ready(id))all=false;
            for(int i=0;i<Mathf.Min(3,passenger.Slots.Count);i++)if(!Ready(long.MinValue/2+group*8+i))all=false;
            changed=boarded;return all;
        }
        private void AdvanceTownBusGoals()
        {
            if(state.Town==null||Paused)return;
            bool refresh=false;
            foreach(var pair in townBusPoses)
            {
                if(!entities.TryGetValue(pair.Key,out var bus))continue;var queue=pair.Value;
                while(queue.Count>0&&(bus.transform.position-queue.Peek().Position).sqrMagnitude<.12f&&Quaternion.Angle(bus.transform.rotation,queue.Peek().Heading)<5)
                {
                    var pose=queue.Peek();if(pose.Board!=0){if(townBoardingAtDoor!=pose.Board){townBoardingAtDoor=pose.Board;refresh=true;}bool all=TownReadyToBoard(pose.Board,out bool boarded);refresh|=boarded;if(!all)break;townBoardingAtDoor=0;}
                    bool unloaded=pose.Unload!=0&&townUnloaded.Add(pose.Unload);refresh|=unloaded;if(pose.Board!=0)refresh|=townBoarded.Add(pose.Board);queue.Dequeue();townBusFinishedPoses[pair.Key]=pose;if(unloaded)break;
                }
                if(queue.Count>0){var pose=queue.Peek();traffic.UpdatePinnedGoal(pair.Key,pose.Position,pose.Heading,presentationConfig.BusSpeed*.01f,turnSoon:true);}
                else if(townBusFinishedPoses.TryGetValue(pair.Key,out var finished))traffic.UpdatePinnedGoal(pair.Key,finished.Position,finished.Heading,presentationConfig.BusSpeed*.01f,true,finalRoadStop:true);
            }
            foreach(long id in townGroupSeen.ToArray())
            {
                var group=state.Town.Passengers.Single(g=>g.Id==id);if(group.Outgoing||townReturning.Contains(id)||group.Stage!=PassengerStage.Completed)continue;
                var target=Position(state.Buildings.Single(b=>b.Id==group.HouseId).Access);
                // Residents enter one by one. Waiting for all proxies at once
                // can fill a narrow doorway with the group's own first arrivals.
                // Check the prior completed movement before removing an entrant.
                bool all=true;for(int i=0;i<Mathf.Min(3,group.Slots.Count);i++)
                {
                    long proxy=long.MinValue/2+id*8+i;if(townEnteredProxies.Contains(proxy))continue;
                    var agent=traffic.Agents.FirstOrDefault(a=>a.Id==proxy);
                    if(entities.TryGetValue(proxy,out var obj)&&(obj.transform.position-target).sqrMagnitude<100&&agent!=null&&!agent.GoalUnavailable&&(agent.Position-agent.Goal).sqrMagnitude<.12f)
                    {townEnteredProxies.Add(proxy);refresh=true;townPresentationTransitions.Add(new{tick=state.Tick,group=id,person=proxy,kind="home",position=obj.transform.position.ToString("F4"),entryDistance=Vector3.Distance(obj.transform.position,target),goalDistance=Vector2.Distance(agent.Position,agent.Goal)});}else all=false;
                }
                if(all){townGroupSeen.Remove(id);townHouseholdShown.Add(id);refresh=true;}
            }
            if(refresh){lastPresentedTick=-1;Present(state);}
        }
        public long[] TownPendingPresentationGoals()
        {
            if(state?.Town==null)return new long[0];
            var missing=state.Workers.Where(w=>state.Town.People.Any(p=>p.WorkerId==w.Id&&p.Presence==Presence.OnMap)&&!townPeopleViews.ContainsKey(w.Id)).Select(w=>w.Id);
            var households=state.Town.Passengers.Where(g=>!g.Outgoing&&g.WorkerIds.Count==0&&g.Slots.Count>0&&g.Stage==PassengerStage.Completed&&!townHouseholdShown.Contains(g.Id)).Select(g=>g.Id);
            return townBusPoses.Where(p=>p.Value.Count>0).Select(p=>p.Key).Concat(missing).Concat(households).Concat(townPeopleViews.Where(p=>p.Value.Ending).Select(p=>p.Key)).Distinct().ToArray();
        }
        public bool HasPendingTownPresentation=>state?.Town!=null&&(TownPendingPresentationGoals().Length!=0||
            traffic.HasRoadYield||
            traffic.Agents.Any(a=>a.GoalUnavailable||a.Person&&a.YieldTime>0||(a.Position-a.Goal).sqrMagnitude>.2025f||a.PinnedRoute&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>2)||
            freightObjects.Values.Any(v=>v.RoadPath.Count!=0||v.RailPath.Count!=0));
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        public object[] TownPassengerTransitionDiagnostics()=>townPresentationTransitions.ToArray();
        public object[] TownBusQueueDiagnostics()=>townBusPoses.Select(p=>{
            var head=p.Value.FirstOrDefault();return (object)new{Id=p.Key,count=p.Value.Count,position=head?.Position.ToString("F4"),heading=head?.Heading.eulerAngles.y,unload=head?.Unload,board=head?.Board};}).ToArray();
#endif
    }
}
