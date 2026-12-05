using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    // Kinematic presentation navigation. No writes to Core, reservations or logical clocks.
    public sealed class PresentationTraffic
    {
        public struct Box
        {
            public Vector2 Center,Half;public float Yaw,Bottom,Top;public long Owner;public bool Reservation;
            internal bool AxisCached;internal float AxisYaw;internal Vector2 Axis;
            internal int SpatialId;
            public Vector2 Right=>Yaw==0?Vector2.right:AxisCached&&AxisYaw==Yaw?Axis:new Vector2(Mathf.Cos(Yaw*Mathf.Deg2Rad),-Mathf.Sin(Yaw*Mathf.Deg2Rad));
            public Vector2 Forward {get{if(Yaw==0)return Vector2.up;var right=Right;return new Vector2(-right.y,right.x);}}
            public bool Overlaps(Box b,float margin=0)
            {
                if(Top<=b.Bottom+.01f||b.Top<=Bottom+.01f)return false;
                var d=b.Center-Center;
                if(Yaw==0&&b.Yaw==0)return Mathf.Abs(d.x)<Half.x+b.Half.x+margin&&Mathf.Abs(d.y)<Half.y+b.Half.y+margin;
                var r=Right;var f=new Vector2(-r.y,r.x);var br=b.Right;var bf=new Vector2(-br.y,br.x);var half=Half;
                bool Axis(Vector2 axis)=>Mathf.Abs(Vector2.Dot(d,axis))<Mathf.Abs(Vector2.Dot(r,axis))*half.x+Mathf.Abs(Vector2.Dot(f,axis))*half.y+Mathf.Abs(Vector2.Dot(br,axis))*b.Half.x+Mathf.Abs(Vector2.Dot(bf,axis))*b.Half.y+margin;
                // Most navigation obstacles are world-aligned. Test those two
                // axes first, then retain the body's two exact SAT axes.
                // Use the same projections and strict margin comparisons.
                if(b.Yaw==0)
                {
                    if(Mathf.Abs(d.x)>=Mathf.Abs(r.x)*half.x+Mathf.Abs(f.x)*half.y+b.Half.x+margin||
                        Mathf.Abs(d.y)>=Mathf.Abs(r.y)*half.x+Mathf.Abs(f.y)*half.y+b.Half.y+margin)return false;
                    return Axis(r)&&Axis(f);
                }
                if(Yaw==0)
                {
                    if(Mathf.Abs(d.x)>=half.x+Mathf.Abs(br.x)*b.Half.x+Mathf.Abs(bf.x)*b.Half.y+margin||
                        Mathf.Abs(d.y)>=half.y+Mathf.Abs(br.y)*b.Half.x+Mathf.Abs(bf.y)*b.Half.y+margin)return false;
                    return Axis(br)&&Axis(bf);
                }
                return Axis(r)&&Axis(f)&&Axis(br)&&Axis(bf);
            }
            public float Depth(Box b)
            {
                var d=b.Center-Center;var r=Right;var f=new Vector2(-r.y,r.x);var br=b.Right;var bf=new Vector2(-br.y,br.x);var half=Half;
                float Axis(Vector2 axis)=>Mathf.Abs(Vector2.Dot(r,axis))*half.x+Mathf.Abs(Vector2.Dot(f,axis))*half.y+Mathf.Abs(Vector2.Dot(br,axis))*b.Half.x+Mathf.Abs(Vector2.Dot(bf,axis))*b.Half.y-Mathf.Abs(Vector2.Dot(d,axis));
                return Mathf.Min(Mathf.Min(Top-b.Bottom,b.Top-Bottom),Mathf.Min(Mathf.Min(Axis(r),Axis(f)),Mathf.Min(Axis(br),Axis(bf))));
            }
        }
        public sealed class Agent
        {
            private bool bodyValid,poseValid;
            private Bounds cachedBody;
            private float poseYaw,bodyRadius,bodyBottom,bodyTop;
            private Vector2 poseOffset,poseRight,bodyHalf;
            public long Id;public Transform Root;public Bounds Body;public Box CurrentBox;public Vector2 Position,Raw,Goal,Anchor;public float Yaw,DesiredYaw,Speed,Blocked,Waiting,YieldTime;
            public bool GoalUnavailable;
            public bool Person,Machine,Standing,DesignatedBay,PinnedRoute,CoherentWalk,LocalWalkLeg,PreserveSpawn,CompactQueue,Fresh=true,Detour,Moving,EnvelopeExit;public readonly List<Waypoint> Path=new List<Waypoint>();public Vector2 Planned;public float Replan;public IEnumerator Search;public int SearchNodes;
            internal Vector2Int BinMinimum,BinMaximum;internal bool Indexed;internal long QueryStamp;
            internal bool TrackWalking;
            internal Vector2 WalkProgressGoal;internal float WalkClosest=float.MaxValue,WalkNoProgress;internal bool FullWalkRoute;internal Vector2? WalkSearchTarget;
            internal float PassageRetry,MachineGoalRetry,EndpointPassageRetry;internal IEnumerator CourtesySearch;
            internal Vector2? CourtesyReturnGoal;internal Vector2 CourtesyReturnRaw;
            internal int BackoffVisits,BackoffLocalSkips,BackoffPlans;
            internal long BackoffTurn;
            internal Vector2 SearchGoal,SearchDestination;internal int SearchPoints,SearchFailures;
            internal int GridNodes,GridLimit,GridRemaining;internal bool GridReached,GridBoundary;
            internal bool FlexibleRoute;
            internal Vector2 StepOrigin;internal float StepYaw;internal Box StepBox;internal bool StepReserved;
            internal Box CollisionBox=>StepReserved?StepBox:CurrentBox;
            internal bool RoadYield,TerminalStop,ManualYieldReturn,TurnSoon;internal Vector2 YieldReturn,YieldSpot,YieldOrigin;internal float YieldReturnYaw,YieldSpotYaw;
            internal bool ShortRoadYield;internal long YieldBlocker;internal Vector2 YieldBlockerOrigin;
            internal bool AdmissionHold;
            internal float ReservationRadius,CachedGoalYaw;internal bool CachedGoalValid;internal Vector2 CachedGoal;internal Box CachedGoalBox;
            internal float BodyRadius { get { CacheBody(); return bodyRadius; } }
            private void CacheBody()
            {
                if(bodyValid&&cachedBody.Equals(Body))return;
                bodyValid=true;
                poseValid=false;
                cachedBody=Body;
                bodyHalf=new Vector2(Body.extents.x,Body.extents.z);
                bodyRadius=bodyHalf.magnitude+new Vector2(Body.center.x,Body.center.z).magnitude;
                bodyBottom=Mathf.Max(.23f,Body.min.y);
                bodyTop=Body.max.y;
            }
            public Box At(Vector2 p,float yaw,float ground)
            {
                // An orientation-independent envelope contains the pedestrian, including
                // the forward body offset. Walking searches need one state per cell;
                // rotating a person cannot make a reserved passage narrower.
                if(Person)
                {
                    CacheBody();
                    return new Box{Center=p,Half=Vector2.one*bodyRadius,Yaw=0,Bottom=ground+bodyBottom,Top=ground+bodyTop,Owner=Id};
                }
                return BodyAt(p,yaw,ground);
            }
            public Box BodyAt(Vector2 p,float yaw,float ground)
            {
                CacheBody();
                if(!poseValid||poseYaw!=yaw)
                {
                    var q=Quaternion.Euler(0,yaw,0);var c=q*Body.center;
                    poseOffset=new Vector2(c.x,c.z);poseRight=new Vector2(Mathf.Cos(yaw*Mathf.Deg2Rad),-Mathf.Sin(yaw*Mathf.Deg2Rad));
                    poseYaw=yaw;poseValid=true;
                }
                return new Box{Center=p+poseOffset,Half=bodyHalf,Yaw=yaw,Bottom=ground+bodyBottom,Top=ground+bodyTop,Owner=Id,AxisCached=true,AxisYaw=yaw,Axis=poseRight};
            }
        }
        public struct Waypoint
        {
            public Vector2 Position;public float Yaw;
            public override string ToString()=>Position+" @ "+Yaw.ToString("F1");
        }
        private readonly Transform world;private readonly Func<Vector3,float> ground;private readonly Func<Vector2,bool> land,machineLand;
        private readonly Func<Vector2,Vector2,Vector2?> pedestrianHint;
        private readonly Func<Vector2,Vector2,Vector2> terrainHeightRange;
        private const float WalkLookahead=10;
        private readonly Dictionary<long,Agent> agents=new Dictionary<long,Agent>();private List<Box> solids=new List<Box>(),previousSolids=new List<Box>();private bool reuseSolidPrefix;
        private readonly List<Box> movingSolids=new List<Box>();
        private readonly Dictionary<Vector2Int,List<Box>> roadClearance=new Dictionary<Vector2Int,List<Box>>();
        private readonly Dictionary<Vector2Int,List<Box>> movingSolidBins=new Dictionary<Vector2Int,List<Box>>();
        private readonly Dictionary<Vector2Int,List<Box>> bins=new Dictionary<Vector2Int,List<Box>>(SpatialKeys.Cells);private readonly List<Vector2[]> roads=new List<Vector2[]>();
        private readonly List<long> solidQueryStamps=new List<long>();private long solidQuerySerial;
        private readonly Dictionary<Vector2Int,List<Agent>> actorBins=new Dictionary<Vector2Int,List<Agent>>(SpatialKeys.Cells);private long actorQuerySerial;
        private readonly HashSet<(Vector2,Vector2)> roadSegments=new HashSet<(Vector2,Vector2)>();
        private readonly Dictionary<Vector2Int,List<Vector2[]>> roadBins=new Dictionary<Vector2Int,List<Vector2[]>>(SpatialKeys.Cells);
        private readonly List<Vector2> roadNormals=new List<Vector2>();private readonly HashSet<Vector2> uniqueRoadNormals=new HashSet<Vector2>(SpatialKeys.Points);
        private readonly HashSet<long> live=new HashSet<long>();private readonly List<Agent> ordered=new List<Agent>();
        private readonly Dictionary<Vector2Int,List<long>> goalBins=new Dictionary<Vector2Int,List<long>>(SpatialKeys.Cells);
        private readonly HashSet<long> legacyAssignedGoals=new HashSet<long>();
        private float maximumGoalRadius;
        private bool goalBinsDirty,assigningGoals;
        private readonly Dictionary<Vector2Int,List<Box>> railBins=new Dictionary<Vector2Int,List<Box>>(SpatialKeys.Cells);
        private readonly Dictionary<Vector2,int> roadDegree=new Dictionary<Vector2,int>(SpatialKeys.Points);
        private readonly Dictionary<Vector2,Vector2> roadAxes=new Dictionary<Vector2,Vector2>(SpatialKeys.Points);
        private readonly HashSet<Vector2> roadBends=new HashSet<Vector2>(SpatialKeys.Points);
        private readonly HashSet<(Vector2,Vector2)> junctionEdges=new HashSet<(Vector2,Vector2)>();
        private readonly List<Vector2> junctions=new List<Vector2>();
        private readonly Dictionary<Vector2,long> junctionOwners=new Dictionary<Vector2,long>(SpatialKeys.Points);
        private readonly Dictionary<long,Box> roadEntries=new Dictionary<long,Box>();
        private int searchCursor,courtesyCursor,machineSearchCursor;
        private bool freeRingsReady;
        public int CourtesyWorkThisTick {get;private set;}
        private bool reservingMovement;
        private float roadBackoffDelay;
        private long backoffTurn;
        private readonly Dictionary<Vector2,float> phaseHeights=new Dictionary<Vector2,float>(SpatialKeys.Points);
        private bool coherentQueries;
        public bool ContinuousActorReservations {get;set;}
        public bool AllowTerminalRoadYield {get;set;}
        public bool ProfileNavigation {get;set;}
        public bool HasRoadYield=>ordered.Any(a=>a.RoadYield);
        private Agent terminalApproachRequester;
        private long terminalApproachBlocker;
        public void RequestTerminalRoadRoom(long id,long blockerId=0)
        {
            if(!AllowTerminalRoadYield||!agents.TryGetValue(id,out var actor))return;
            // The yard has verified a leading body on its future approach.
            // Its held requester temporarily has a zero-distance goal, so
            // that goal cannot describe the explicit approach being cleared.
            actor.Waiting=Mathf.Max(actor.Waiting,1.01f);var previous=terminalApproachRequester;var previousBlocker=terminalApproachBlocker;
            terminalApproachRequester=actor;terminalApproachBlocker=blockerId;
            try{RequestRoadYield(actor,48);}finally{terminalApproachRequester=previous;terminalApproachBlocker=previousBlocker;}
        }
        public bool TryTerminalParkingYield(long id,Vector3 target)
        {
            if(!AllowTerminalRoadYield||!agents.TryGetValue(id,out var a)||!a.TerminalStop||a.RoadYield)return false;
            var local=world.InverseTransformPoint(target);var point=ResolvePinnedPoint(a,new Vector2(local.x,local.z),a.DesiredYaw);
            if(!Clear(a,point,a.DesiredYaw,true))return false;
            a.YieldOrigin=a.Position;a.YieldReturn=a.Raw;a.YieldReturnYaw=a.YieldSpotYaw=a.DesiredYaw;a.YieldSpot=a.Goal=point;a.RoadYield=a.ManualYieldReturn=true;a.Standing=false;a.Path.Clear();a.Search=null;goalBinsDirty=true;Plan(a,true);return true;
        }
        public void ReturnTerminalParkingYield(long id)
        {
            if(!agents.TryGetValue(id,out var a)||!a.RoadYield||!a.ManualYieldReturn)return;
            a.RoadYield=a.ManualYieldReturn=a.ShortRoadYield=false;a.Raw=a.YieldReturn;a.DesiredYaw=a.YieldReturnYaw;a.Goal=ResolvePinnedPoint(a,a.Raw,a.DesiredYaw);a.Standing=false;a.Path.Clear();a.Search=null;goalBinsDirty=true;Plan(a,true);
        }
        public IEnumerable<Agent> Agents=>ordered;
        public object NavigationContext()=>new{
            scope="Read-only local navigation state: virtual right of way, physical actor boxes and original body bounds. No Core mutations.",
            roads=roads.Select(r=>new[]{r[0].x,r[0].y,r[1].x,r[1].y}).ToArray(),
            entries=roadEntries.Select(e=>new{owner=e.Key,x=e.Value.Center.x,z=e.Value.Center.y,hx=e.Value.Half.x,hz=e.Value.Half.y,e.Value.Yaw,e.Value.Bottom,e.Value.Top}).ToArray(),
            rails=railBins.Values.SelectMany(b=>b).Distinct().Select(b=>new{b.Owner,x=b.Center.x,z=b.Center.y,hx=b.Half.x,hz=b.Half.y,b.Yaw,b.Bottom,b.Top}).ToArray(),
            actors=ordered.Select(a=>new{a.Id,a.Person,a.Machine,a.Standing,a.TrackWalking,a.Waiting,a.YieldTime,
                position=new[]{a.Position.x,a.Position.y},goal=new[]{a.Goal.x,a.Goal.y},raw=new[]{a.Raw.x,a.Raw.y},a.Yaw,a.DesiredYaw,
                bodyCenter=new[]{a.Body.center.x,a.Body.center.y,a.Body.center.z},bodyHalf=new[]{a.Body.extents.x,a.Body.extents.y,a.Body.extents.z},
                box=new{a.CurrentBox.Owner,x=a.CurrentBox.Center.x,z=a.CurrentBox.Center.y,hx=a.CurrentBox.Half.x,hz=a.CurrentBox.Half.y,a.CurrentBox.Yaw,a.CurrentBox.Bottom,a.CurrentBox.Top},
                planned=new[]{a.Planned.x,a.Planned.y},searchDestination=new[]{a.SearchDestination.x,a.SearchDestination.y},
                a.PinnedRoute,a.AdmissionHold,a.TerminalStop,a.ManualYieldReturn,a.RoadYield,a.ShortRoadYield,a.YieldBlocker,a.YieldReturnYaw,a.YieldSpotYaw,
                yieldReturn=new[]{a.YieldReturn.x,a.YieldReturn.y},yieldOrigin=new[]{a.YieldOrigin.x,a.YieldOrigin.y},yieldSpot=new[]{a.YieldSpot.x,a.YieldSpot.y},
                yieldBlockerOrigin=new[]{a.YieldBlockerOrigin.x,a.YieldBlockerOrigin.y},a.StepReserved,stepOrigin=new[]{a.StepOrigin.x,a.StepOrigin.y},a.StepYaw}).ToArray()};
        public object[] NavigationGeometry()=>solids.Concat(movingSolids).Select(b=>(object)new{b.Owner,x=b.Center.x,z=b.Center.y,hx=b.Half.x,hz=b.Half.y,b.Yaw,b.Bottom,b.Top,b.Reservation}).ToArray();
        public readonly Dictionary<string,double> Timings=new Dictionary<string,double>();
        public sealed class GoalSearchStats {public long Id,Calls,Candidates,ClearRejected,ReservationRejected;public double Milliseconds;}
        public readonly Dictionary<long,GoalSearchStats> GoalSearches=new Dictionary<long,GoalSearchStats>();
        private static long NavStamp()=>System.Diagnostics.Stopwatch.GetTimestamp();
        private long NavMeasure(string name,long start){long now=NavStamp();Timings.TryGetValue(name,out double previous);Timings[name]=previous+(now-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;return now;}
        public int DeferredMoves {get;private set;}public int Plans {get;private set;}public int PlanFailures {get;private set;}
        private readonly float mapLimit;
        private readonly bool expandedMap;
        public PresentationTraffic(Transform frame,Func<Vector3,float> sampler,Func<Vector2,bool> walkable,
            Func<Vector2,bool> machineWalkable=null,Func<Vector2,Vector2,Vector2?> pedestrianHint=null,
            Func<Vector2,Vector2,Vector2> terrainHeightRange=null,int mapSize=128)
        {
            world=frame;ground=sampler;land=walkable;machineLand=machineWalkable??walkable;
            this.pedestrianHint=pedestrianHint;this.terrainHeightRange=terrainHeightRange;
            mapLimit=mapSize*4+6;expandedMap=mapSize>128;
        }
        private bool OutsideMap(Vector2 p)=>p.x < -10||p.y < -10||p.x>mapLimit||p.y>mapLimit;
        private void ClearBins<T>(Dictionary<Vector2Int,List<T>> index)
        {if(ContinuousActorReservations)foreach(var list in index.Values)list.Clear();else index.Clear();}
        public void Begin()=>Begin(false);
        internal void Begin(bool keepRoadGeometry)
        {
            if(ContinuousActorReservations&&!freeRingsReady)freeRingsReady=FreeRingCache.Offsets.Length==13;
            phaseHeights.Clear();coherentQueries=false;reservingMovement=false;
            foreach(var a in ordered)a.StepReserved=false;
            live.Clear();var previous=previousSolids;previousSolids=solids;solids=previous;solids.Clear();reuseSolidPrefix=ContinuousActorReservations;
            ClearMovingSolids();if(!reuseSolidPrefix)ClearBins(bins);junctions.Clear();
            if(keepRoadGeometry)return;
            ClearBins(railBins);
            roads.Clear();roadSegments.Clear();ClearBins(roadBins);ClearBins(roadClearance);roadNormals.Clear();uniqueRoadNormals.Clear();
            roadDegree.Clear();roadAxes.Clear();roadBends.Clear();junctionEdges.Clear();
        }
        internal long MovingSolidsVersion { get; private set; }
        public void ClearMovingSolids(){movingSolids.Clear();ClearBins(movingSolidBins);MovingSolidsVersion++;}
        public void MovingSolid(Bounds bounds,long owner)
        {
            var center=world.InverseTransformPoint(bounds.center);var x=world.InverseTransformVector(new Vector3(bounds.extents.x,0,0));var z=world.InverseTransformVector(new Vector3(0,0,bounds.extents.z));
            var box=new Box{Center=new Vector2(center.x,center.z),Half=new Vector2(Mathf.Abs(x.x)+Mathf.Abs(z.x),Mathf.Abs(x.z)+Mathf.Abs(z.z)),Bottom=bounds.min.y,Top=bounds.max.y,Owner=owner};
            movingSolids.Add(box);
            MovingSolidsVersion++;
            if(expandedMap)IndexBox(movingSolidBins,box,Vector2.one*.1f);
        }
        private static void IndexBox(Dictionary<Vector2Int,List<Box>> index,Box box,Vector2 margin)
        {
            var extent=Extent(box)+margin;var min=box.Center-extent;var max=box.Center+extent;
            for(int x=Mathf.FloorToInt(min.x/8);x<=Mathf.FloorToInt(max.x/8);x++)
            for(int y=Mathf.FloorToInt(min.y/8);y<=Mathf.FloorToInt(max.y/8);y++)
            {
                var key=new Vector2Int(x,y);
                if(!index.TryGetValue(key,out var found))index[key]=found=new List<Box>();
                found.Add(box);
            }
        }
        public void RailCorridor(Vector3 from,Vector3 to,bool corner)
        {
            var a=world.InverseTransformPoint(from);var b=world.InverseTransformPoint(to);
            var axis=new Vector2(b.x-a.x,b.z-a.z);
            // Cab half-extents .85 x 1.56 have a 1.777m turning radius.
            var box=new Box{Center=new Vector2((a.x+b.x)/2,(a.z+b.z)/2),Half=new Vector2(corner?1.8f:1.2f,axis.magnitude/2+(corner?1.8f:.1f)),
                Yaw=axis.sqrMagnitude<.001f?0:Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg,Bottom=-100,Top=300};
            box.Axis=box.Right;box.AxisYaw=box.Yaw;box.AxisCached=true;
            var extent=Extent(box);
            for(int x=Mathf.FloorToInt((box.Center.x-extent.x)/8);x<=Mathf.FloorToInt((box.Center.x+extent.x)/8);x++)
            for(int z=Mathf.FloorToInt((box.Center.y-extent.y)/8);z<=Mathf.FloorToInt((box.Center.y+extent.y)/8);z++)
            {
                var key=new Vector2Int(x,z);if(!railBins.TryGetValue(key,out var entries))railBins[key]=entries=new List<Box>();entries.Add(box);
            }
        }
        public void Road(Vector3 a,Vector3 b)
        {
            a=world.InverseTransformPoint(a);b=world.InverseTransformPoint(b);
            var from=new Vector2(Mathf.Round(a.x*1000)/1000,Mathf.Round(a.z*1000)/1000);
            var to=new Vector2(Mathf.Round(b.x*1000)/1000,Mathf.Round(b.z*1000)/1000);
            var first=new Vector2(a.x,a.z);var second=new Vector2(b.x,b.z);
            // Preserve first-occurrence order and exact directional floats.
            // Reversed or merely close segments are distinct inputs.
            if(ContinuousActorReservations&&!roadSegments.Add((first,second)))return;
            var segment=new[]{first,second};roads.Add(segment);
            if(expandedMap)
            {
                var delta=second-first;
                var lane=new Box{Center=(first+second)*.5f,Half=new Vector2(3.4f,delta.magnitude*.5f+.15f),
                    Yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg,Bottom=-100,Top=300};
                lane.Axis=lane.Right;lane.AxisYaw=lane.Yaw;lane.AxisCached=true;
                IndexBox(roadClearance,lane,Vector2.one*.2f);
            }
            var direction=(segment[1]-segment[0]).normalized;var normal=new Vector2(-direction.y,direction.x);
            if(uniqueRoadNormals.Add(normal))roadNormals.Add(normal);
            var lower=Vector2.Min(segment[0],segment[1])-Vector2.one*8;var upper=Vector2.Max(segment[0],segment[1])+Vector2.one*8;
            for(int x=Mathf.FloorToInt(lower.x/8);x<=Mathf.FloorToInt(upper.x/8);x++)for(int y=Mathf.FloorToInt(lower.y/8);y<=Mathf.FloorToInt(upper.y/8);y++)
            {var key=new Vector2Int(x,y);if(!roadBins.TryGetValue(key,out var list)){list=new List<Vector2[]>();roadBins[key]=list;}list.Add(segment);}
            var edge=from.x<to.x||from.x==to.x&&from.y<to.y?(from,to):(to,from);
            if(junctionEdges.Add(edge))foreach(var p in new[]{from,to})
            {
                roadDegree[p]=roadDegree.TryGetValue(p,out int count)?count+1:1;
                if(roadAxes.TryGetValue(p,out var axis)){if(Mathf.Abs(Vector2.Dot(axis,direction))<.999f)roadBends.Add(p);}
                else roadAxes.Add(p,direction);
            }
        }
        private float Height(Vector2 p)
        {
            if(!ContinuousActorReservations&&!coherentQueries)return ground(world.TransformPoint(new Vector3(p.x,0,p.y)));
            if(phaseHeights.TryGetValue(p,out float value))return value;
            value=ground(world.TransformPoint(new Vector3(p.x,0,p.y)));if(phaseHeights.Count<8192)phaseHeights.Add(p,value);return value;
        }
        internal Box ToLocalSolid(Bounds bounds)
        {
            var c=world.InverseTransformPoint(bounds.center);var ex=world.InverseTransformVector(new Vector3(bounds.extents.x,0,0));var ez=world.InverseTransformVector(new Vector3(0,0,bounds.extents.z));
            return new Box{Center=new Vector2(c.x,c.z),Half=new Vector2(Mathf.Abs(ex.x)+Mathf.Abs(ez.x),Mathf.Abs(ex.z)+Mathf.Abs(ez.z)),Bottom=bounds.min.y,Top=bounds.max.y};
        }
        public void Solid(Bounds bounds,long owner,bool reservation=false)=>SolidLocal(ToLocalSolid(bounds),owner,reservation);
        internal void SolidLocal(Box box,long owner,bool reservation=false)
        {
            box.Owner=owner;box.Reservation=reservation;
            box.SpatialId=solids.Count;if(solidQueryStamps.Count<=box.SpatialId)solidQueryStamps.Add(0);
            if(reuseSolidPrefix)
            {
                // Prefix queries see only boxes already supplied this frame.
                // Keep an unchanged exact prefix in the existing spatial index.
                if(box.SpatialId<previousSolids.Count&&SameSolid(previousSolids[box.SpatialId],box))
                {solids.Add(box);return;}
                int firstChanged=box.SpatialId;System.Predicate<Box> stale=b=>b.SpatialId>=firstChanged;
                foreach(var bucket in bins.Values)bucket.RemoveAll(stale);
                reuseSolidPrefix=false;
            }
            solids.Add(box);var min=box.Center-box.Half;var max=box.Center+box.Half;
            for(int z=Mathf.FloorToInt(min.y/8);z<=Mathf.FloorToInt(max.y/8);z++)for(int x=Mathf.FloorToInt(min.x/8);x<=Mathf.FloorToInt(max.x/8);x++){var key=new Vector2Int(x,z);if(!bins.TryGetValue(key,out var list)){list=new List<Box>();bins[key]=list;}list.Add(box);}
        }
        private static bool SameSolid(Box a,Box b)
            =>a.Center.Equals(b.Center)&&a.Half.Equals(b.Half)&&a.Yaw==b.Yaw&&a.Bottom==b.Bottom&&a.Top==b.Top&&
                a.Owner==b.Owner&&a.Reservation==b.Reservation&&a.AxisCached==b.AxisCached&&a.AxisYaw==b.AxisYaw&&a.Axis.Equals(b.Axis);
        public void Bind(long id,GameObject obj,Vector3 raw,Quaternion rotation,bool person,bool machine,bool standing,float speed,bool designatedBay=false,bool pinnedRoute=false,bool coherentWalk=false,bool preserveSpawn=false,bool compactQueue=false,bool trackWalking=false,bool flexibleRoute=false)
        {
            coherentQueries|=coherentWalk;
            var p=world.InverseTransformPoint(raw);float yaw=(Quaternion.Inverse(world.rotation)*rotation).eulerAngles.y;
            if(!agents.TryGetValue(id,out var agent)){var spawn=preserveSpawn?world.InverseTransformPoint(obj.transform.position):p;agent=new Agent{Id=id,Position=new Vector2(spawn.x,spawn.z),Yaw=yaw,PreserveSpawn=preserveSpawn};agents[id]=agent;}
            bool wasWalking=agent.CoherentWalk&&!agent.Standing;
            agent.Root=obj.transform;agent.Body=obj.GetComponent<VisualGeometry>().Body;
            // Imported animation envelope includes gait, hand-held cargo and head motion.
            agent.Person=person;agent.Machine=machine;agent.Standing=standing;agent.DesignatedBay=designatedBay;agent.PinnedRoute=pinnedRoute;agent.CoherentWalk=coherentWalk;agent.CompactQueue=compactQueue;agent.TrackWalking=trackWalking;agent.FlexibleRoute=flexibleRoute;agent.Speed=speed;agent.Raw=new Vector2(p.x,p.z);agent.DesiredYaw=yaw;live.Add(id);
            // An unfinished search has not committed a walking corner. Replace
            // its old destination when the logical walk ends or moves beyond
            // the local horizon, rather than searching an obsolete pocket.
            if(coherentWalk&&agent.Search!=null&&(standing&&wasWalking||(agent.Raw-agent.Planned).sqrMagnitude>WalkLookahead*WalkLookahead))
            {agent.Search=null;agent.Path.Clear();agent.Detour=false;agent.Replan=0;}
            agent.CurrentBox=agent.At(agent.Position,agent.Yaw,Height(agent.Position));
            agent.ReservationRadius=agent.CurrentBox.Half.magnitude+(person?0:new Vector2(agent.Body.center.x,agent.Body.center.z).magnitude);agent.CachedGoalValid=false;
        }
        public void UpdatePinnedGoal(long id,Vector3 raw,Quaternion heading,float speed,bool? standing=null,bool finalRoadStop=false,bool turnSoon=false,bool admissionHold=false)
        {
            if(!agents.TryGetValue(id,out var a))return;
            if(a.AdmissionHold&&!admissionHold&&a.RoadYield)
            {a.RoadYield=a.ManualYieldReturn=a.ShortRoadYield=false;a.Path.Clear();a.Search=null;}
            a.AdmissionHold=admissionHold;
            var point=world.InverseTransformPoint(raw);a.Raw=a.Goal=new Vector2(point.x,point.z);
            a.DesiredYaw=(Quaternion.Inverse(world.rotation)*heading).eulerAngles.y;a.Speed=speed;a.Anchor=a.Raw;a.TerminalStop=finalRoadStop;a.TurnSoon=turnSoon;if(standing.HasValue)a.Standing=standing.Value;
            if(a.RoadYield)
            {
                // A newly held arrival samples the body's current steering,
                // not a different queued road manoeuvre. Finish its courtesy
                // before returning to that requested hold position and heading.
                bool heldCourtesy=ContinuousActorReservations&&admissionHold&&!a.ManualYieldReturn;
                if(!heldCourtesy&&Mathf.Abs(Mathf.DeltaAngle(a.DesiredYaw,a.YieldReturnYaw))>.5f||a.ManualYieldReturn&&(a.Raw-a.YieldReturn).sqrMagnitude>.01f)
                {a.RoadYield=a.ManualYieldReturn=a.ShortRoadYield=false;a.Path.Clear();a.Search=null;a.Detour=false;}
                else
                {
                    a.YieldReturn=a.Raw;if(heldCourtesy)a.YieldReturnYaw=a.DesiredYaw;
                    a.Goal=a.YieldSpot;a.DesiredYaw=a.YieldSpotYaw;a.Standing=(a.Position-a.YieldSpot).sqrMagnitude<.01f;
                }
            }
            if(!a.RoadYield)ResolvePinnedEndpoint(a);
            goalBinsDirty=true;
        }
        private Vector2 ResolvePinnedPoint(Agent a,Vector2 point,float yaw)
        {
            if(!ContinuousActorReservations||!a.PinnedRoute||a.Person||Clear(a,point,yaw,false))return point;
            // Core interpolation can put an endpoint fractions of a millimetre
            // inside the navigation margin. Stay within 1cm of that exact source
            // pose (the view accepts 4cm), without weakening any body sweep.
            float radians=yaw*Mathf.Deg2Rad;var behind=point-new Vector2(Mathf.Sin(radians),Mathf.Cos(radians))*.01f;
            if(Clear(a,behind,yaw,false))return behind;
            foreach(var direction in Directions)
            {
                var candidate=point+(Vector2)direction*(.01f/direction.magnitude);
                if(Clear(a,candidate,yaw,false))return candidate;
            }
            // Keep the complete clearance margin where a turn is tangent to
            // a building. Both offsets remain inside the 4 cm road-pose gate.
            if(expandedMap)
                foreach(float inset in new[]{.025f,.035f})
                    foreach(var direction in Directions)
                    {
                        var candidate=point+(Vector2)direction*(inset/direction.magnitude);
                        if(Clear(a,candidate,yaw,false))return candidate;
                    }
            return point;
        }
        private void ResolvePinnedEndpoint(Agent a)
        {
            var point=ResolvePinnedPoint(a,a.Goal,a.DesiredYaw);
            if(point==a.Goal)return;
            if(a.Search!=null&&(a.SearchDestination-a.Goal).sqrMagnitude<.00000001f){a.Search=null;a.Path.Clear();a.Detour=false;a.Replan=0;}
            a.Goal=point;
        }
        public bool Contains(long id)=>agents.ContainsKey(id);
        internal bool TryGetAgent(long id,out Agent agent)=>agents.TryGetValue(id,out agent);
        internal bool CanLeaveShelter(long id,GameObject obj,Quaternion rotation)
        {
            var point=world.InverseTransformPoint(obj.transform.position);
            float yaw=(Quaternion.Inverse(world.rotation)*rotation).eulerAngles.y;
            var person=new Agent{Id=id,Person=true,Body=obj.GetComponent<VisualGeometry>().Body};
            return Clear(person,new Vector2(point.x,point.z),yaw,true);
        }
        private static Vector2 Extent(Box box)
        {
            var axis=box.Right;
            var right=axis*box.Half.x;var forward=new Vector2(-axis.y,axis.x)*box.Half.y;
            return new Vector2(Mathf.Abs(right.x)+Mathf.Abs(forward.x),Mathf.Abs(right.y)+Mathf.Abs(forward.y));
        }
        private void IndexAgent(Agent a)
        {
            var box=a.CollisionBox;var extent=Extent(box)+Vector2.one*.1f;var lower=box.Center-extent;var upper=box.Center+extent;
            var minimum=new Vector2Int(Mathf.FloorToInt(lower.x/8),Mathf.FloorToInt(lower.y/8));var maximum=new Vector2Int(Mathf.FloorToInt(upper.x/8),Mathf.FloorToInt(upper.y/8));
            if(a.Indexed&&minimum==a.BinMinimum&&maximum==a.BinMaximum)return;
            if(a.Indexed)for(int x=a.BinMinimum.x;x<=a.BinMaximum.x;x++)for(int y=a.BinMinimum.y;y<=a.BinMaximum.y;y++)
            {var key=new Vector2Int(x,y);if(actorBins.TryGetValue(key,out var list)){list.Remove(a);if(list.Count==0)actorBins.Remove(key);}}
            a.BinMinimum=minimum;a.BinMaximum=maximum;a.Indexed=true;
            for(int x=minimum.x;x<=maximum.x;x++)for(int y=minimum.y;y<=maximum.y;y++)
            {var key=new Vector2Int(x,y);if(!actorBins.TryGetValue(key,out var list)){list=new List<Agent>();actorBins[key]=list;}list.Add(a);}
        }
        private IEnumerable<Agent> NearbyActors(Vector2 lower,Vector2 upper)
        {
            bool deduplicate=ContinuousActorReservations;long query=deduplicate?++actorQuerySerial:0;
            for(int x=Mathf.FloorToInt(lower.x/8);x<=Mathf.FloorToInt(upper.x/8);x++)for(int y=Mathf.FloorToInt(lower.y/8);y<=Mathf.FloorToInt(upper.y/8);y++)
                if(actorBins.TryGetValue(new Vector2Int(x,y),out var list))foreach(var a in list)
                {
                    if(deduplicate){if(a.QueryStamp==query)continue;a.QueryStamp=query;}
                    yield return a;
                }
        }
        private IEnumerable<Box> NearbySolids(Vector2 lower,Vector2 upper)
        {
            long query=ContinuousActorReservations||coherentQueries?++solidQuerySerial:0;
            for(int x=Mathf.FloorToInt(lower.x/8);x<=Mathf.FloorToInt(upper.x/8);x++)for(int y=Mathf.FloorToInt(lower.y/8);y<=Mathf.FloorToInt(upper.y/8);y++)
                if(bins.TryGetValue(new Vector2Int(x,y),out var list))foreach(var box in list)
                {if(reuseSolidPrefix&&box.SpatialId>=solids.Count)continue;if(ContinuousActorReservations||coherentQueries){if(solidQueryStamps[box.SpatialId]==query)continue;solidQueryStamps[box.SpatialId]=query;}yield return box;}
            foreach(var box in movingSolids)if(box.Center.x+box.Half.x>=lower.x&&box.Center.x-box.Half.x<=upper.x&&box.Center.y+box.Half.y>=lower.y&&box.Center.y-box.Half.y<=upper.y)yield return box;
        }
        public bool IsMoving(long id)=>agents.TryGetValue(id,out var agent)&&agent.Moving;
        // An unused station admission must not freeze the held arrival occupying
        // its owner's actual next pose. This is a scheduling query only: physical
        // motion still goes through the same full-body dynamic sweeps.
        public bool StoppedArrivalBlockedBy(long ownerId,long heldId)
        {
            return ContinuousActorReservations&&agents.TryGetValue(ownerId,out var owner)&&agents.TryGetValue(heldId,out var held)&&
                owner!=held&&!owner.Person&&owner.PinnedRoute&&!owner.Moving&&owner.Waiting>=(expandedMap?.25f:.8f)&&!owner.RoadYield&&!owner.ManualYieldReturn&&
                !held.Person&&held.PinnedRoute&&held.AdmissionHold&&!held.Moving&&!held.RoadYield&&!held.ManualYieldReturn&&BlocksPinnedIntent(owner,held);
        }
        public bool DepartureBlockedByParkedTruck(long ownerId,long parkedId)
        {
            if(!AllowTerminalRoadYield||!agents.TryGetValue(ownerId,out var owner)||!agents.TryGetValue(parkedId,out var parked)||
                !owner.PinnedRoute||owner.Moving||owner.RoadYield||owner.Waiting<.25f||
                !parked.PinnedRoute||!parked.TerminalStop||!parked.DesignatedBay||parked.Moving||parked.RoadYield)return false;
            if(BlocksPinnedIntent(owner,parked))return true;
            if(Mathf.Abs(Mathf.DeltaAngle(owner.Yaw,owner.DesiredYaw))>.1f)return false;
            // A reverse leg can stop short of a parked cab that sits between
            // its two poses. Check the aligned corridor as well as either end.
            var half=(owner.Goal-owner.Position)*.5f;
            var target=owner.At(owner.Goal,owner.Yaw,Height(owner.Goal));
            var corridor=owner.CurrentBox;corridor.Center+=half;
            corridor.Half+=new Vector2(Mathf.Abs(Vector2.Dot(half,corridor.Right)),Mathf.Abs(Vector2.Dot(half,corridor.Forward)));
            corridor.Bottom=Mathf.Min(corridor.Bottom,target.Bottom);corridor.Top=Mathf.Max(corridor.Top,target.Top);
            return corridor.Overlaps(parked.CurrentBox,.1f);
        }
        public void ClearRoadEntries()=>roadEntries.Clear();
        private bool SettledEntryYield(Agent a)=>ContinuousActorReservations&&a.PinnedRoute&&!a.Machine&&
            a.RoadYield&&!a.ShortRoadYield&&!a.ManualYieldReturn&&!a.Moving&&a.Search==null&&a.Path.Count==0&&
            (a.Position-a.YieldSpot).sqrMagnitude<.0004f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.YieldSpotYaw))<.5f;
        public bool ReserveRoadEntry(long id,Vector3 at,bool existing=false,bool includeYard=false,Vector3? roadAxis=null,bool acceptOccupant=false)
        {
            var p=world.InverseTransformPoint(at);
            var area=new Box{Center=new Vector2(p.x,p.z-(includeYard?6.6f:0)),Half=includeYard?new Vector2(8,9.4f):new Vector2(6,2.8f),Bottom=-100,Top=300,Owner=id,Reservation=true};
            if(roadAxis.HasValue)
            {
                var axis=world.InverseTransformVector(roadAxis.Value);
                area.Half=expandedMap?new Vector2(5,2.65f):new Vector2(8,3.4f);
                area.Yaw=Mathf.Abs(axis.x)>=Mathf.Abs(axis.z)?0:90;
            }
            // A completed ordinary shoulder stop can occupy the edge of this
            // virtual area while its return waits for the arriving queue.
            // Lend only the unused reserve; Clear/Sweep retain its actual body.
            // Moving, unfinished, manual and short promises keep admission closed.
            bool alreadyInApproach=acceptOccupant&&agents.TryGetValue(id,out var requester)&&requester.AdmissionHold&&area.Overlaps(requester.CurrentBox);
            if(!existing&&!alreadyInApproach&&ordered.Any(a=>a.Id!=id&&!a.Person&&!a.Fresh&&!(a.DesignatedBay&&(a.Position-a.Goal).sqrMagnitude<.04f)&&!SettledEntryYield(a)&&area.Overlaps(a.CurrentBox,.1f)))return false;
            roadEntries[id]=area;return true;
        }
        public bool StaticFree(Agent a)=>Clear(a,a.Position,a.Yaw,false);
        private object RoadBackoffProbe(Agent a)
        {
            if(!a.PinnedRoute||a.Person||a.RoadYield||a.Waiting<8)return null;
            var delta=a.Goal-a.Position;float desired=delta.sqrMagnitude<.04f?a.DesiredYaw:Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
            if(delta.sqrMagnitude>=.04f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired+180))<Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired)))desired+=180;
            float yaw=Mathf.MoveTowardsAngle(a.Yaw,desired,3);var point=a.Position+Vector2.ClampMagnitude(delta,.3f);
            return new{a.PinnedRoute,roadDistance=RoadDistance(a.Position),ownsJunction=junctionOwners.Values.Contains(a.Id),ownsEntry=roadEntries.ContainsKey(a.Id),localBlocker=RoadSweepBlocker(a,point,yaw),queueRoom=QueueRoom(a,point,yaw),
                reverse=new[]{2.5f,2f,1.5f,1f,.5f}.Select(length=>{var target=a.Position-a.CurrentBox.Forward*length;return new{length,to=target.ToString("F4"),blocker=RoadSweepBlocker(a,target,a.Yaw)};}).ToArray()};
        }
        private object RoadSweepBlocker(Agent a,Vector2 to,float toYaw)
        {
            var from=a.Position;float angle=Mathf.DeltaAngle(a.Yaw,toYaw);int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(from,to)/.18f),Mathf.CeilToInt(Mathf.Abs(angle)/3));
            float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
            float arc=radius*Mathf.Abs(angle)*Mathf.Deg2Rad/(2*count);var halfTranslation=(to-from)/(2*count);
            var rails=railBins.Values.SelectMany(x=>x).Distinct().ToArray();
            object Hit(string kind,Box b,int step)=>new{kind,b.Owner,step,x=b.Center.x,z=b.Center.y,hx=b.Half.x,hz=b.Half.y,b.Yaw,b.Bottom,b.Top};
            for(int i=1;i<=count;i++)
            {
                float t=(i-.5f)/count;float yaw=a.Yaw+angle*t;var position=Vector2.Lerp(from,to,t);
                float radians=yaw*Mathf.Deg2Rad;var right=new Vector2(Mathf.Cos(radians),-Mathf.Sin(radians));var forward=new Vector2(-right.y,right.x);
                var padding=new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,right)),Mathf.Abs(Vector2.Dot(halfTranslation,forward)))+Vector2.one*arc;
                var box=a.At(position,yaw,Height(position));box.Half+=padding;
                if(OutsideMap(position)||!land(position)||!land(Vector2.Lerp(from,to,i/(float)count)))return new{kind="terrain",step=i};
                foreach(var entry in roadEntries)if(entry.Key!=a.Id&&box.Overlaps(entry.Value,.08f)&&!a.CurrentBox.Overlaps(entry.Value,.08f)&&!EntryYieldedTo(entry.Key,a))return Hit("roadEntry",entry.Value,i);
                foreach(var rail in rails)if(box.Overlaps(rail,.05f))return Hit("rail",rail,i);
                foreach(var obstacle in solids)if(box.Overlaps(obstacle,.05f)&&!ExitsVolume(a,obstacle,box,padding))return Hit("solid",obstacle,i);
                foreach(var obstacle in movingSolids)if(box.Overlaps(obstacle,.05f)&&!ExitsVolume(a,obstacle,box,padding))return Hit("moving",obstacle,i);
                var extent=Extent(box)+Vector2.one*.1f;
                foreach(var other in NearbyActors(box.Center-extent,box.Center+extent))if(other!=a&&!other.Fresh&&box.Overlaps(other.CollisionBox,.08f))return Hit("actor",other.CollisionBox,i);
            }
            return null;
        }
        public object Describe(Agent a)=>new{a.Id,a.Person,a.Yaw,a.DesiredYaw,a.Standing,a.Blocked,a.Waiting,a.RoadYield,a.ManualYieldReturn,a.ShortRoadYield,a.YieldBlocker,a.DesignatedBay,a.TurnSoon,a.AdmissionHold,a.TerminalStop,a.Detour,a.Replan,a.GoalUnavailable,a.SearchNodes,a.SearchPoints,a.SearchFailures,a.GridNodes,a.GridLimit,a.GridRemaining,a.GridReached,a.GridBoundary,courtesyPending=a.CourtesySearch!=null,a.FullWalkRoute,a.WalkClosest,a.WalkNoProgress,a.BackoffVisits,a.BackoffLocalSkips,a.BackoffPlans,a.BackoffTurn,backoff=RoadBackoffProbe(a),searchGoal=a.SearchGoal.ToString("F4"),half=a.CurrentBox.Half.ToString("F4"),pending=a.Search!=null,positionExact=new[]{a.Position.x,a.Position.y},goalExact=new[]{a.Goal.x,a.Goal.y},rawExact=new[]{a.Raw.x,a.Raw.y},bodyBottom=a.CurrentBox.Bottom,bodyTop=a.CurrentBox.Top,position=a.Position.ToString("F4"),goal=a.Goal.ToString("F4"),raw=a.Raw.ToString("F4"),staticDirect=Sweep(a,a.Position,a.Yaw,a.Goal,a.Yaw,false),dynamicDirect=Sweep(a,a.Position,a.Yaw,a.Goal,a.Yaw,true),roadBlocker=expandedMap&&a.PinnedRoute&&!a.Person&&(a.Goal-a.Position).sqrMagnitude>.04f?RoadSweepBlocker(a,a.Goal,a.Yaw):null,rotation=DescribeRotation(a),walkingStep=DescribeWalkingStep(a),currentHits=Blockers(a),goalHits=Blockers(a,true),junctions=junctionOwners.Where(p=>(p.Key-a.Position).sqrMagnitude<225).Select(p=>new{at=p.Key.ToString(),owner=p.Value}).ToArray(),path=a.Path.Select(p=>new{position=p.Position.ToString("F4"),p.Yaw}).ToArray()};
        private object DescribeRotation(Agent a)
        {
            float angle=Mathf.MoveTowardsAngle(a.Yaw,a.DesiredYaw,3);
            float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
            var swept=a.At(a.Position,Mathf.LerpAngle(a.Yaw,angle,.5f),Height(a.Position));swept.Half+=Vector2.one*(radius*Mathf.Abs(Mathf.DeltaAngle(a.Yaw,angle))*Mathf.Deg2Rad*.5f);
            return new{staticClear=Sweep(a,a.Position,a.Yaw,a.Position,angle,false),dynamicClear=Sweep(a,a.Position,a.Yaw,a.Position,angle,true),
                actors=ordered.Where(b=>b!=a&&!b.Fresh&&swept.Overlaps(b.CurrentBox,.08f)).Select(b=>new{b.Id,position=b.Position.ToString("F4"),b.Yaw,center=b.CurrentBox.Center.ToString("F4"),half=b.CurrentBox.Half.ToString("F4"),b.CurrentBox.Bottom,b.CurrentBox.Top}).ToArray(),
                statics=solids.Where(b=>swept.Overlaps(b,.05f)).Select(b=>new{b.Owner,center=b.Center.ToString("F4"),half=b.Half.ToString("F4")}).ToArray()};
        }
        private object DescribeWalkingStep(Agent a)
        {
            if(!a.Person)return null;
            var target=a.Path.Count>0?a.Path[0].Position:a.Goal;var next=Vector2.MoveTowards(a.Position,target,.25f);
            return new{to=next.ToString("F4"),staticClear=PedestrianLine(a,a.Position,next,false),dynamicClear=PedestrianLine(a,a.Position,next,true),
                aheadStatic=PedestrianLine(a,a.Position,WalkAhead(a.Position,a.Goal),false),aheadDynamic=PedestrianLine(a,a.Position,WalkAhead(a.Position,a.Goal),true),
                nearby=ordered.Where(b=>b!=a&&(b.Position-a.Position).sqrMagnitude<64).Select(b=>new{b.Id,b.Person,b.Machine,b.Standing,b.Waiting,b.YieldTime,name=b.Root==null?null:b.Root.name,position=b.Position.ToString("F4"),goal=b.Goal.ToString("F4"),raw=b.Raw.ToString("F4"),half=b.CurrentBox.Half.ToString("F4")}).ToArray()};
        }
        public object[] Blockers(Agent a,bool goal=false){var point=goal?a.Raw:a.Position;var box=a.At(point,goal?a.DesiredYaw:a.Yaw,Height(point));return solids.Concat(movingSolids).Where(b=>box.Overlaps(b,.05f)).Select(b=>(object)new{b.Owner,center=b.Center.ToString(),half=b.Half.ToString(),b.Bottom,b.Top}).ToArray();}
        public bool Vacant(Bounds bounds)
        {
            var p=world.InverseTransformPoint(bounds.center);var ex=world.InverseTransformVector(new Vector3(bounds.extents.x,0,0));var ez=world.InverseTransformVector(new Vector3(0,0,bounds.extents.z));
            var box=new Box{Center=new Vector2(p.x,p.z),Half=new Vector2(Mathf.Abs(ex.x)+Mathf.Abs(ez.x),Mathf.Abs(ex.z)+Mathf.Abs(ez.z)),Bottom=bounds.min.y,Top=bounds.max.y};
            if (!expandedMap) return !ordered.Any(a => box.Overlaps(a.CollisionBox, .1f));
            var extent = box.Half + Vector2.one * .1f;
            foreach (var actor in NearbyActors(box.Center - extent, box.Center + extent))
                if (box.Overlaps(actor.CollisionBox, .1f)) return false;
            return true;
        }
        public bool RequestRailRoom(Bounds bounds,Vector3 sideways)
        {
            long stamp=ProfileNavigation?NavStamp():0;
            try{return RequestRailRoomUnprofiled(bounds,sideways);}finally{if(ProfileNavigation)NavMeasure("Move.courtesy.rail",stamp);}
        }
        private bool RequestRailRoomUnprofiled(Bounds bounds,Vector3 sideways)
        {
            var center=world.InverseTransformPoint(bounds.center);var x=world.InverseTransformVector(new Vector3(bounds.extents.x,0,0));var z=world.InverseTransformVector(new Vector3(0,0,bounds.extents.z));
            var passage=new Box{Center=new Vector2(center.x,center.z),Half=new Vector2(Mathf.Abs(x.x)+Mathf.Abs(z.x),Mathf.Abs(x.z)+Mathf.Abs(z.z)),Bottom=bounds.min.y,Top=bounds.max.y};
            var local=world.InverseTransformVector(sideways);var side=new Vector2(local.x,local.z).normalized;if(side.sqrMagnitude<.5f)return false;
            foreach(var actor in ordered)
            {
                if(!actor.Person||actor.Fresh||actor.YieldTime>0||actor.PassageRetry>0||
                    !(actor.Standing||(actor.Position-actor.Goal).sqrMagnitude<.04f||actor.Waiting>.8f)||!passage.Overlaps(actor.CurrentBox,.1f))continue;
                actor.PassageRetry=.25f;
                foreach(float sign in new[]{actor.Id%2==0?1f:-1f,actor.Id%2==0?-1f:1f})foreach(float length in new[]{3f,4.5f,6f})
                {
                    var point=actor.Position+side*(sign*length);
                    if(passage.Overlaps(actor.At(point,actor.Yaw,Height(point)),.15f)||!Sweep(actor,actor.Position,actor.Yaw,point,actor.Yaw,true))continue;
                    actor.Goal=point;actor.Path.Clear();actor.Search=null;actor.Detour=false;actor.Replan=0;actor.YieldTime=4;actor.Waiting=0;goalBinsDirty=true;return true;
                }
            }
            return false;
        }
        public Vector3 PlaceProp(GameObject obj,Vector3 preferred,Quaternion rotation,IReadOnlyList<Bounds> reserved=null)
        {
            var local=world.InverseTransformPoint(preferred);var temp=new Agent{Id=long.MinValue,Body=obj.GetComponent<VisualGeometry>().Body,Position=new Vector2(local.x,local.z)};
            bool Available(Vector2 p)
            {
                if(reserved==null)return true;
                var center=world.TransformPoint(new Vector3(p.x,0,p.y))+rotation*temp.Body.center;
                var right=rotation*Vector3.right*temp.Body.extents.x;var forward=rotation*Vector3.forward*temp.Body.extents.z;
                var box=new Bounds(center,new Vector3(Mathf.Abs(right.x)+Mathf.Abs(forward.x),temp.Body.extents.y,Mathf.Abs(right.z)+Mathf.Abs(forward.z))*2);
                return !reserved.Any(b=>b.Intersects(box));
            }
            float yaw=(Quaternion.Inverse(world.rotation)*rotation).eulerAngles.y;var point=Free(temp,temp.Position,yaw,true,false,Available);var result=world.TransformPoint(new Vector3(point.x,0,point.y));result.y=ground(result);return result;
        }
        private float RoadDistance(Vector2 p)
        {
            // All callers compare shoulder distances <=7.2m. Every segment within
            // 8m is indexed here; farther roads cannot change those comparisons.
            float distance=float.MaxValue;if(!roadBins.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/8),Mathf.FloorToInt(p.y/8)),out var nearby))return distance;
            foreach(var road in nearby){var d=road[1]-road[0];float t=Mathf.Clamp01(Vector2.Dot(p-road[0],d)/Mathf.Max(.001f,d.sqrMagnitude));distance=Mathf.Min(distance,(p-road[0]-d*t).sqrMagnitude);}return Mathf.Sqrt(distance);
        }
        private bool ConstrainedPedestrian(Agent a)
        {
            if(!a.Person)return false;
            var actual=a.BodyAt(a.Position,a.Yaw,Height(a.Position));
            var extent=Extent(a.CurrentBox)+Vector2.one*.1f;
            foreach(var b in NearbySolids(a.CurrentBox.Center-extent,a.CurrentBox.Center+extent))if(!b.Reservation&&a.CurrentBox.Overlaps(b,.05f)&&actual.Depth(b)<=.025f)return true;
            return false;
        }
        private bool ExitsVolume(Agent a,Box obstacle,Box candidate,Vector2 padding=default)
        {
            if(!obstacle.Reservation&&!(a.Person&&a.EnvelopeExit))return false;
            var start=a.At(a.Position,a.Yaw,Height(a.Position));start.Half+=padding;
            if(!start.Overlaps(obstacle,.05f))return false;
            float Extent(Box b,Vector2 axis)=>Mathf.Abs(Vector2.Dot(b.Right,axis))*b.Half.x+Mathf.Abs(Vector2.Dot(b.Forward,axis))*b.Half.y;
            var delta=start.Center-obstacle.Center;
            float x=obstacle.Half.x+Extent(start,Vector2.right)-Mathf.Abs(delta.x),z=obstacle.Half.y+Extent(start,Vector2.up)-Mathf.Abs(delta.y);
            var outward=x<z?Vector2.right*(delta.x<0?-1:1):Vector2.up*(delta.y<0?-1:1);
            // A newly placed virtual plot may surround an existing actor. Its nearest
            // exit plane permits only non-deepening egress, never entry from outside.
            if(Vector2.Dot(candidate.Center-obstacle.Center,outward)-Extent(candidate,outward)<Vector2.Dot(delta,outward)-Extent(start,outward)-.00001f)return false;
            if(obstacle.Reservation)return true;
            // The rotation-independent walking envelope can touch a new frame even
            // while the complete animated body is clear. Hold yaw during its retreat
            // and test the whole translated body sweep against the actual obstacle.
            var actual=a.BodyAt(a.Position,a.Yaw,Height(a.Position));float contact=actual.Depth(obstacle);
            if(contact>.025f)return false;
            var translation=(candidate.Center-start.Center)*.5f;
            actual.Center+=translation;
            actual.Half+=new Vector2(Mathf.Abs(Vector2.Dot(translation,actual.Right)),Mathf.Abs(Vector2.Dot(translation,actual.Forward)));
            actual.Bottom=Mathf.Min(actual.Bottom,candidate.Bottom);actual.Top=Mathf.Max(actual.Top,candidate.Top);
            // Preserve the existing 25 mm audit contact tolerance, without allowing
            // a new penetration or deepening an already touching body envelope.
            return actual.Depth(obstacle)<=Mathf.Max(0,contact)+.00001f;
        }
        private bool EntryYieldedTo(long ownerId,Agent mover)
        {
            if(!ContinuousActorReservations||!agents.TryGetValue(ownerId,out var owner))return false;
            if(owner.RoadYield&&owner.ShortRoadYield&&!owner.ManualYieldReturn&&owner.YieldBlocker==mover.Id&&(owner.Position-owner.YieldSpot).sqrMagnitude<.04f)return true;
            // A stopped entry owner may itself be blocked by a settled yield
            // for this mover. Lend only that beneficiary the unused reserve;
            // every real body and its complete motion remain checked below.
            if(owner.Person||!owner.PinnedRoute||owner.ManualYieldReturn||owner.Moving||owner.Waiting<.8f)return false;
            foreach(var blocker in ordered)
            {
                if(blocker.Person)break;
                if(blocker==owner||blocker.Moving||Mathf.Abs(Mathf.DeltaAngle(blocker.Yaw,blocker.YieldSpotYaw))>.5f||!blocker.RoadYield||!blocker.ShortRoadYield||blocker.ManualYieldReturn||blocker.YieldBlocker!=mover.Id||(blocker.Position-blocker.YieldSpot).sqrMagnitude>=.04f)continue;
                if(BlocksPinnedIntent(owner,blocker))return true;
            }
            return false;
        }
        private bool Clear(Agent a,Vector2 p,float yaw,bool dynamic,bool roadSpace=false,Vector2 sweepHalf=default,bool exiting=false)
        {
            if(OutsideMap(p)||!(a.Machine?machineLand(p):land(p)))return false;
            var box=a.At(p,yaw,Height(p));box.Half+=sweepHalf;float radius=box.Half.magnitude+.08f;
            // A temporary right of way is a wait, not a new static obstacle for
            // route planning. A settled short retreat lends its free space only
            // to the vehicle it is yielding for. Physical bodies and complete
            // sweeps below still guard both vehicles throughout that movement.
            if(dynamic&&!a.Person)
                foreach(var entry in roadEntries)
                    if(entry.Key!=a.Id&&box.Overlaps(entry.Value,.08f)&&!a.CurrentBox.Overlaps(entry.Value,.08f)&&!EntryYieldedTo(entry.Key,a))return false;
            int minX=Mathf.FloorToInt((box.Center.x-radius)/8),maxX=Mathf.FloorToInt((box.Center.x+radius)/8);
            int minZ=Mathf.FloorToInt((box.Center.y-radius)/8),maxZ=Mathf.FloorToInt((box.Center.y+radius)/8);
            if(!a.Person && !a.Machine && railBins.Count>0)
                for(int z=minZ;z<=maxZ;z++)
                for(int x=minX;x<=maxX;x++)
                    if(railBins.TryGetValue(new Vector2Int(x,z),out var rails))foreach(var rail in rails)if(box.Overlaps(rail,.05f))return false;
            bool deduplicate=ContinuousActorReservations||coherentQueries;
            long query=deduplicate?++solidQuerySerial:0;
            for(int z=minZ;z<=maxZ;z++)for(int x=minX;x<=maxX;x++)
                if(bins.TryGetValue(new Vector2Int(x,z),out var list))foreach(var obstacle in list)
                {
                    if(reuseSolidPrefix&&obstacle.SpatialId>=solids.Count)continue;
                    if(deduplicate){if(solidQueryStamps[obstacle.SpatialId]==query)continue;solidQueryStamps[obstacle.SpatialId]=query;}
                    if(box.Overlaps(obstacle,.05f)&&!(exiting&&ExitsVolume(a,obstacle,box,sweepHalf)))return false;
                }
            if(expandedMap)
            {
                var extent=Extent(box);var min=box.Center-extent;var max=box.Center+extent;
                for(int z=Mathf.FloorToInt(min.y/8);z<=Mathf.FloorToInt(max.y/8);z++)
                for(int x=Mathf.FloorToInt(min.x/8);x<=Mathf.FloorToInt(max.x/8);x++)
                    if(movingSolidBins.TryGetValue(new Vector2Int(x,z),out var obstacles))
                        foreach(var obstacle in obstacles)
                            if(box.Overlaps(obstacle,.05f)&&!(exiting&&ExitsVolume(a,obstacle,box,sweepHalf)))return false;
            }
            else foreach(var obstacle in movingSolids)
                if(box.Overlaps(obstacle,.05f)&&!(exiting&&ExitsVolume(a,obstacle,box,sweepHalf)))return false;
            if(roadSpace)
            {
                if(a.Person&&RoadDistance(p)<2.55f)return false;
                if(!a.Person&&TouchesRoad(box))return false;
            }
            return !dynamic||!ActorOverlaps(a,box);
        }
        // Wildlife only reads these indices. It never acquires an admission or an actor slot.
        internal bool WildlifeBlocked(Box box,bool grounded,float setback,bool predict)
        {
            float radius=box.Half.magnitude+setback+(predict?22:0);
            int minX=Mathf.FloorToInt((box.Center.x-radius)/8),maxX=Mathf.FloorToInt((box.Center.x+radius)/8);
            int minY=Mathf.FloorToInt((box.Center.y-radius)/8),maxY=Mathf.FloorToInt((box.Center.y+radius)/8);
            var probe=box;
            if(grounded){probe.Bottom=-100;probe.Top=500;}
            for(int x=minX;x<=maxX;x++)for(int y=minY;y<=maxY;y++)
            {
                var cell=new Vector2Int(x,y);
                if(bins.TryGetValue(cell,out var geometry))
                    foreach(var solid in geometry)
                        if((!reuseSolidPrefix||solid.SpatialId<solids.Count)&&probe.Overlaps(solid,setback))return true;
                if(grounded&&railBins.TryGetValue(cell,out var track))
                    foreach(var rail in track)if(probe.Overlaps(rail,setback))return true;
                if(grounded&&roadBins.TryGetValue(cell,out var road))
                    foreach(var segment in road)
                    {
                        var delta=segment[1]-segment[0];
                        var lane=new Box{Center=(segment[0]+segment[1])*.5f,Half=new Vector2(3.4f,delta.magnitude*.5f+.15f),
                            Yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg,Bottom=-100,Top=500};
                        if(probe.Overlaps(lane,setback))return true;
                    }
                if(expandedMap&&movingSolidBins.TryGetValue(cell,out var mobile))
                    foreach(var solid in mobile)if(box.Overlaps(solid,grounded&&predict?6:0))return true;
                if(actorBins.TryGetValue(cell,out var actors))
                    foreach(var actor in actors)
                    {
                        if(actor.Fresh)continue;
                        var other=actor.CurrentBox;
                        float margin=grounded&&predict?(actor.Person?3:6):0;
                        if(box.Overlaps(other,margin))return true;
                        if(!predict||!actor.Moving)continue;
                        var target=actor.Path.Count>0?actor.Path[0].Position:actor.Goal;
                        var advance=Vector2.ClampMagnitude(target-actor.Position,actor.Speed);
                        var heading=advance.sqrMagnitude>.001f?Mathf.Atan2(advance.x,advance.y)*Mathf.Rad2Deg:actor.Yaw;
                        var offset=actor.CurrentBox.Center-actor.Position;
                        for(int i=1;i<=4;i++)
                        {
                            float t=i*.25f;
                            other.Yaw=Mathf.LerpAngle(actor.CurrentBox.Yaw,heading,t);
                            var rotated=Quaternion.Euler(0,Mathf.DeltaAngle(actor.CurrentBox.Yaw,other.Yaw),0)*
                                new Vector3(offset.x,0,offset.y);
                            other.Center=actor.Position+advance*t+new Vector2(rotated.x,rotated.z);
                            if(box.Overlaps(other,margin+advance.magnitude*.125f))return true;
                        }
                    }
            }
            if(!expandedMap)
                foreach(var solid in movingSolids)if(box.Overlaps(solid,grounded&&predict?6:0))return true;
            return false;
        }

        private bool ActorOverlaps(Agent agent,Box box)
        {
            var extent=Extent(box)+Vector2.one*.1f;
            var lower=box.Center-extent;
            var upper=box.Center+extent;
            int minX=Mathf.FloorToInt(lower.x/8),maxX=Mathf.FloorToInt(upper.x/8);
            int minY=Mathf.FloorToInt(lower.y/8),maxY=Mathf.FloorToInt(upper.y/8);
            bool deduplicate=ContinuousActorReservations;
            long query=deduplicate?++actorQuerySerial:0;
            for(int x=minX;x<=maxX;x++)for(int y=minY;y<=maxY;y++)
                if(actorBins.TryGetValue(new Vector2Int(x,y),out var actors))
                    foreach(var other in actors)
                    {
                        if(deduplicate)
                        {
                            if(other.QueryStamp==query)continue;
                            other.QueryStamp=query;
                        }
                        if(other!=agent&&!other.Fresh&&box.Overlaps(other.CollisionBox,.08f))return true;
                    }
            return false;
        }
        private bool TouchesRoad(Box box)
        {
            if(expandedMap)
            {
                var extent=Extent(box);var min=box.Center-extent;var max=box.Center+extent;
                for(int x=Mathf.FloorToInt(min.x/8);x<=Mathf.FloorToInt(max.x/8);x++)
                for(int y=Mathf.FloorToInt(min.y/8);y<=Mathf.FloorToInt(max.y/8);y++)
                    if(roadClearance.TryGetValue(new Vector2Int(x,y),out var lanes))
                        foreach(var lane in lanes)if(box.Overlaps(lane,.1f))return true;
                return false;
            }
            foreach(var road in roads)
            {
                var delta=road[1]-road[0];
                var lane=new Box{Center=(road[0]+road[1])*.5f,Half=new Vector2(3.4f,delta.magnitude*.5f+.15f),
                    Yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg,Bottom=-100,Top=300};
                if(box.Overlaps(lane,.1f))return true;
            }
            return false;
        }
        private static class FreeRingCache
        {
            // The same ordered offsets are reused by M2's many courtesy searches.
            // Keep the original float expression, including negative identifier
            // phases; only the desired point varies between calls.
            internal static readonly Vector2[][][] Offsets=Create();
            private static Vector2[][][] Create()
            {
                var phases=new Vector2[13][][];
                for(int phase=-6;phase<=6;phase++)
                {
                    var rings=phases[phase+6]=new Vector2[24][];
                    for(int ring=1;ring<=24;ring++)
                    {
                        int count=8*ring;float radius=ring*.7f;var points=rings[ring-1]=new Vector2[count];
                        for(int n=0;n<count;n++)
                        {
                            float angle=(n/(float)count)*Mathf.PI*2+phase*.21f;
                            points[n]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                        }
                    }
                }
                return phases;
            }
        }
        private Vector2 Free(Agent a,Vector2 desired,float yaw,bool roadSpace,bool reserved,Func<Vector2,bool> available=null,bool avoidActors=true,bool goalRequest=false,Func<Vector2,bool> reachable=null)
        {
            long started=NavStamp();if(!GoalSearches.TryGetValue(a.Id,out var stats)){stats=new GoalSearchStats{Id=a.Id};GoalSearches[a.Id]=stats;}stats.Calls++;
            bool Candidate(Vector2 p)
            {
                stats.Candidates++;if(available!=null&&!available(p)||!Clear(a,p,yaw,avoidActors,roadSpace)){stats.ClearRejected++;return false;}
                if(reserved&&!ReservationFree(a,p,yaw)){stats.ReservationRejected++;return false;}
                if(reachable!=null&&!reachable(p)){stats.ClearRejected++;return false;}
                return true;
            }
            try{
            if(Candidate(desired)){if(goalRequest)a.GoalUnavailable=false;return desired;}
            for(int ring=1;ring<=24;ring++)
            {
                int count=8*ring;float radius=ring*.7f;
                var offsets=ContinuousActorReservations?FreeRingCache.Offsets[(int)(a.Id%7)+6][ring-1]:null;
                for(int n=0;n<count;n++)
                {
                    Vector2 p;
                    if(offsets!=null)p=desired+offsets[n];
                    else{float angle=(n/(float)count)*Mathf.PI*2+(a.Id%7)*.21f;p=desired+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;}
                    if(Candidate(p)){if(goalRequest)a.GoalUnavailable=false;return p;}
                }
            }
            if(goalRequest)a.GoalUnavailable=true;
            return a.Position;
            }finally{stats.Milliseconds+=(NavStamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;}
        }
        private static bool InCompactQueue(Agent a)=>a.CompactQueue&&(a.Position-a.Raw).sqrMagnitude<=16f;
        private bool ReservationFree(Agent a,Vector2 p,float yaw)=>ReservationFreeCore(a,p,yaw,false);
        private bool PassageReservationFree(Agent a,Vector2 p,float yaw)=>ReservationFreeCore(a,p,yaw,ContinuousActorReservations&&a.Person&&!a.CompactQueue);
        private bool ReservationFreeCore(Agent a,Vector2 p,float yaw,bool temporaryPassage)
        {
            if(ContinuousActorReservations&&goalBinsDirty&&!assigningGoals)
            {
                goalBins.Clear();maximumGoalRadius=ordered.Count==0?0:ordered.Max(actor=>actor.ReservationRadius);
                foreach(var actor in ordered)if(!actor.Fresh)AssignGoal(actor);goalBinsDirty=false;
            }
            var box=a.At(p,yaw,Height(p));
            // Group arrivals can fill a body-safe gap instead of reserving the
            // additional decorative spacing of a dispersed workplace assembly.
            foreach(long id in ContinuousActorReservations?NearbyGoals(p,a.ReservationRadius+maximumGoalRadius+1.6f*1.414214f+.01f):legacyAssignedGoals)
            {
                var other=agents[id];if(other==a||other.Fresh)continue;
                float margin=a.Person&&other.Person&&!a.CompactQueue&&!temporaryPassage?1.6f:.14f;
                // Conservative circles include both body offsets and the diagonal
                // of the SAT margin. Far goals need no terrain/transform query.
                float radius=a.ReservationRadius+other.ReservationRadius+margin*1.414214f+.01f;
                if((other.Goal-p).sqrMagnitude>radius*radius)continue;
                if(!other.CachedGoalValid||!other.CachedGoal.Equals(other.Goal)||other.CachedGoalYaw!=other.DesiredYaw)
                {other.CachedGoal=other.Goal;other.CachedGoalYaw=other.DesiredYaw;other.CachedGoalBox=other.At(other.Goal,other.DesiredYaw,Height(other.Goal));other.CachedGoalValid=true;}
                if(box.Overlaps(other.CachedGoalBox,margin))return false;
            }
            return true;
        }
        private IEnumerable<long> NearbyGoals(Vector2 p,float radius)
        {
            for(int x=Mathf.FloorToInt((p.x-radius)/8);x<=Mathf.FloorToInt((p.x+radius)/8);x++)
            for(int y=Mathf.FloorToInt((p.y-radius)/8);y<=Mathf.FloorToInt((p.y+radius)/8);y++)
                if(goalBins.TryGetValue(new Vector2Int(x,y),out var list))foreach(long id in list)yield return id;
        }
        private void AssignGoal(Agent a)
        {
            if(!ContinuousActorReservations){legacyAssignedGoals.Add(a.Id);return;}
            var key=new Vector2Int(Mathf.FloorToInt(a.Goal.x/8),Mathf.FloorToInt(a.Goal.y/8));
            if(!goalBins.TryGetValue(key,out var list)){list=new List<long>();goalBins[key]=list;}list.Add(a.Id);
        }
        public void End(bool snap)
        {
            foreach(var id in agents.Keys.Where(id=>!live.Contains(id)).ToArray())agents.Remove(id);
            ordered.Clear();ordered.AddRange(agents.Values.OrderBy(a=>a.Person?2:a.Machine?1:0).ThenBy(a=>a.Id));
            ClearBins(actorBins);foreach(var a in ordered){a.Indexed=false;IndexAgent(a);}
            if(ordered.Any(a=>a.PinnedRoute))junctions.AddRange(roadDegree.Where(p=>p.Value==1||p.Value>=3||ContinuousActorReservations&&roadBends.Contains(p.Key)).Select(p=>p.Key));
            legacyAssignedGoals.Clear();ClearBins(goalBins);goalBinsDirty=false;maximumGoalRadius=ordered.Count==0?0:ordered.Max(a=>a.ReservationRadius);assigningGoals=true;
            try{
            foreach(var a in ordered)
            {
                long stamp=NavStamp();
                a.EnvelopeExit=ConstrainedPedestrian(a);
                stamp=NavMeasure("End.constraints",stamp);
                // A courteous sidestep is a presentation waypoint. A logical
                // snapshot every 100ms must not replace it with the original
                // crowded destination before the body has had time to yield.
                if((ContinuousActorReservations||a.CoherentWalk)&&a.Person&&!InCompactQueue(a)&&!a.Fresh&&a.YieldTime>0)
                {a.Anchor=a.Raw;Apply(a);AssignGoal(a);continue;}
                bool hold=(!ContinuousActorReservations||!a.RoadYield)&&a.YieldTime<=0&&a.Standing&&!a.Fresh&&(!a.CoherentWalk||(a.Position-a.Goal).sqrMagnitude<.04f)&&(a.Raw-a.Anchor).sqrMagnitude<.04f&&(a.Position-a.Raw).sqrMagnitude<(a.CompactQueue?12.25f:100)&&Clear(a,a.Position,a.Yaw,true,!a.DesignatedBay)&&(ReservationFree(a,a.Position,a.Yaw)||a.Person&&(a.Position-a.Raw).sqrMagnitude<4);
                stamp=NavMeasure("End.hold",stamp);if(hold&&!a.GoalUnavailable)
                {
                    // A worker already at the workplace may keep a physically clear pose.
                    // Desired waiting spacing must not send an arrived worker away again.
                    a.Goal=a.Position;a.DesiredYaw=a.Yaw;a.Path.Clear();a.Search=null;a.Blocked=0;Apply(a);AssignGoal(a);continue;
                }
                var desired=a.Raw;
                var continued=a.Goal+a.Raw-a.Anchor;
                if(a.Person&&a.TrackWalking&&!a.Standing&&!a.Fresh&&a.YieldTime<=0&&(a.Raw-a.Anchor).sqrMagnitude<4&&
                    (continued-a.Raw).sqrMagnitude<16&&Clear(a,continued,a.DesiredYaw,false,!ContinuousActorReservations))
                {a.GoalUnavailable=false;a.Goal=continued;a.Anchor=a.Raw;Apply(a);AssignGoal(a);continue;}
                // Foot traffic uses the road shoulders; assembly/service positions stay off lanes.
                if((a.Person||a.Machine)&&!(ContinuousActorReservations&&a.Person&&a.TrackWalking&&!a.Standing)&&RoadDistance(desired)<(a.Person?2.55f:7.1f))
                {
                    float best=float.MaxValue;Vector2 chosen=desired;
                    foreach(var n in roadNormals)foreach(float side in new[]{-1f,1f}){var p=desired+n*((a.Person?2.65f:7.2f)*side);if(Clear(a,p,a.DesiredYaw,false)&&RoadDistance(p)>=(a.Person?2.4f:6.9f)){float score=(p-a.Position).sqrMagnitude;if(score<best){chosen=p;best=score;}}}desired=chosen;
                }
                stamp=NavMeasure("End.shoulder",stamp);
                bool keep=!a.GoalUnavailable&&a.Standing&&!a.Fresh&&(a.Raw-a.Anchor).sqrMagnitude<.04f&&(!a.CompactQueue||(a.Goal-a.Raw).sqrMagnitude<12.25f)&&Clear(a,a.Goal,a.DesiredYaw,true,!a.DesignatedBay)&&ReservationFree(a,a.Goal,a.DesiredYaw);
                if(a.PinnedRoute){a.GoalUnavailable=false;if(a.RoadYield&&(a.Raw-a.YieldReturn).sqrMagnitude>.01f){a.RoadYield=a.ManualYieldReturn=a.ShortRoadYield=false;a.Path.Clear();a.Search=null;a.Detour=false;}a.Goal=a.RoadYield?a.YieldSpot:desired;if(a.RoadYield)a.DesiredYaw=a.YieldSpotYaw;}
                // A walking target is a path sample, not an assembly slot. Its
                // future position may still be occupied; execution keeps the
                // complete dynamic body sweep and queues until it is clear.
                else if(a.Person&&a.TrackWalking&&!a.Standing&&!a.CompactQueue)a.Goal=Free(a,desired,a.DesiredYaw,!ContinuousActorReservations,false,avoidActors:false,goalRequest:ContinuousActorReservations);
                else if(a.DesignatedBay && Clear(a,desired,a.DesiredYaw,false) && ReservationFree(a,desired,a.DesiredYaw)){a.GoalUnavailable=false;a.Goal=desired;}
                else if(!keep)a.Goal=Free(a,desired,a.DesiredYaw,a.Standing&&!a.DesignatedBay||a.Person,a.Standing||a.Person,goalRequest:ContinuousActorReservations);
                if(a.PinnedRoute&&!a.RoadYield)ResolvePinnedEndpoint(a);
                a.Anchor=a.Raw;
                RefreshWalkingSearch(a);
                stamp=NavMeasure("End.goal",stamp);
                if(a.Fresh||snap){bool lane=ContinuousActorReservations&&a.PinnedRoute;a.Position=Free(a,a.PreserveSpawn&&!snap?a.Position:a.Goal,a.DesiredYaw,a.Person||a.Standing&&!a.DesignatedBay&&!lane,!lane);a.Yaw=a.DesiredYaw;a.Path.Clear();a.Search=null;a.Fresh=false;a.PreserveSpawn=false;}Apply(a);AssignGoal(a);
                NavMeasure("End.spawn",stamp);
            }
            }finally{assigningGoals=false;}
        }
        private bool Sweep(Agent a,Vector2 from,float fromYaw,Vector2 to,float toYaw,bool dynamic)
        {
            if(!ProfileNavigation){return SweepUnprofiled(a,from,fromYaw,to,toYaw,dynamic);}
            long started=NavStamp();try{return SweepUnprofiled(a,from,fromYaw,to,toYaw,dynamic);}finally{NavMeasure(a.Person?"Move.sweep.walk":"Move.sweep.vehicle",started);}
        }
        // A conservative broad phase may accept only a wholly empty sweep.
        // Its conservative bounds contain the original padded subsegment OBBs.
        // Any possible planar contact retains the old complete test.
        private bool EmptySweepEnvelope(Agent a,Vector2 from,float fromYaw,Vector2 to,float angle,int count,float radius,bool dynamic)
        {
            var halfTranslation=(to-from)*.5f;var envelopeBox=a.At((from+to)*.5f,fromYaw+angle*.5f,0);Vector2 sweepExtent;
            if(angle==0)
            {
                // For a fixed heading this single oriented rectangle contains
                // every ORIGINAL padded translation subsegment rectangle.
                envelopeBox.Half+=new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,envelopeBox.Right)),Mathf.Abs(Vector2.Dot(halfTranslation,envelopeBox.Forward)));
                sweepExtent=Extent(envelopeBox)+Vector2.one*.16f;
            }
            else
            {
                // Every actual corner stays within R*halfAngle of its middle
                // pose. Add the entire original subsegment padding as well.
                float halfAngle=radius*Mathf.Abs(angle)*Mathf.Deg2Rad*.5f;
                float originalPadding=halfTranslation.magnitude/count+1.414214f*halfAngle/count;
                sweepExtent=Extent(envelopeBox)+new Vector2(Mathf.Abs(halfTranslation.x),Mathf.Abs(halfTranslation.y))+Vector2.one*(halfAngle+originalPadding+.16f);
            }
            var lower=envelopeBox.Center-sweepExtent;var upper=envelopeBox.Center+sweepExtent;
            bool Touches(Box box)
            {var extent=Extent(box);return lower.x<=box.Center.x+extent.x&&upper.x>=box.Center.x-extent.x&&lower.y<=box.Center.y+extent.y&&upper.y>=box.Center.y-extent.y;}
            foreach(var box in NearbySolids(lower,upper))if(Touches(box))return false;
            if(dynamic)
            {
                foreach(var entry in roadEntries)if(entry.Key!=a.Id&&Touches(entry.Value))return false;
                foreach(var other in NearbyActors(lower,upper))if(other!=a&&!other.Fresh&&Touches(other.CollisionBox))return false;
            }
            if(!a.Machine)
                for(int x=Mathf.FloorToInt(lower.x/8);x<=Mathf.FloorToInt(upper.x/8);x++)for(int z=Mathf.FloorToInt(lower.y/8);z<=Mathf.FloorToInt(upper.y/8);z++)
                    if(railBins.TryGetValue(new Vector2Int(x,z),out var entries))foreach(var box in entries)if(Touches(box))return false;
            return true;
        }
        private bool SweepUnprofiled(Agent a,Vector2 from,float fromYaw,Vector2 to,float toYaw,bool dynamic)
        {
            if(a.Person)return PedestrianLine(a,from,to,dynamic);
            float angle=Mathf.DeltaAngle(fromYaw,toYaw);
            int count=Mathf.Max(1,Mathf.Max(Mathf.CeilToInt(Vector2.Distance(from,to)/.18f),Mathf.CeilToInt(Mathf.Abs(angle)/3)));
            float radius=a.BodyRadius;
            // The envelope contains every padded subsegment at any length.
            // A tiny heading round-off must not force hundreds of body queries.
            if(ContinuousActorReservations&&count>1&&EmptySweepEnvelope(a,from,fromYaw,to,angle,count,radius,dynamic))
            {
                for(int i=1;i<=count;i++)
                {
                    var p=Vector2.Lerp(from,to,(i-.5f)/count);
                    if(OutsideMap(p)||!(a.Machine?machineLand(p):land(p))||!land(Vector2.Lerp(from,to,i/(float)count)))return false;
                }
                return true;
            }
            float arc=radius*Mathf.Abs(angle)*Mathf.Deg2Rad/(2*count);
            var halfTranslation=(to-from)/(2*count);
            Vector2 constantPadding=angle==0?SweepPadding(halfTranslation,fromYaw,arc):default;
            for(int i=1;i<=count;i++)
            {
                float t=(i-.5f)/count;
                float yaw=fromYaw+angle*t;
                // This OBB contains the entire subsegment: exact linear translation
                // projections plus a bound on every corner's rotational arc length.
                // Sparse angle samples alone can accept a thin intersecting corner,
                // which short execution steps then repeatedly refuse to traverse.
                var swept=angle==0?constantPadding:SweepPadding(halfTranslation,yaw,arc);
                if(!Clear(a,Vector2.Lerp(from,to,t),yaw,dynamic,false,swept,true)||!land(Vector2.Lerp(from,to,i/(float)count)))return false;
            }
            return true;
        }
        private static Vector2 SweepPadding(Vector2 halfTranslation,float yaw,float arc)
        {
            float radians=yaw*Mathf.Deg2Rad;
            var right=new Vector2(Mathf.Cos(radians),-Mathf.Sin(radians));
            var forward=new Vector2(-right.y,right.x);
            return new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,right)),Mathf.Abs(Vector2.Dot(halfTranslation,forward)))+Vector2.one*arc;
        }
        private sealed class Node {public Vector2 Position;public int H,Parent;public float G,F;}
        private static readonly Vector2Int[] Directions={new Vector2Int(0,1),new Vector2Int(1,1),new Vector2Int(1,0),new Vector2Int(1,-1),new Vector2Int(0,-1),new Vector2Int(-1,-1),new Vector2Int(-1,0),new Vector2Int(-1,1)};
        private void Plan(Agent a,bool dynamic)
        {
            if(a.Search!=null)return;
            Vector2? corner=ContinuousActorReservations&&dynamic&&a.Person&&a.CoherentWalk&&!a.CompactQueue&&a.Path.Count>0&&(a.Path[0].Position-a.Position).sqrMagnitude>.01f?(Vector2?)a.Path[0].Position:null;
            Plans++;a.Path.Clear();a.LocalWalkLeg=false;a.Detour=dynamic;a.Planned=a.Raw;a.SearchDestination=a.Goal;a.SearchNodes=0;a.WalkSearchTarget=null;
            a.Search=a.Person?SearchPedestrian(a,dynamic,corner):SearchPath(a,dynamic);
        }
        private void RefreshWalkingSearch(Agent a)
        {
            if(a.Person&&a.CoherentWalk&&a.Standing&&a.Search!=null&&(a.Goal-a.SearchDestination).sqrMagnitude>.04f)
            {a.Search=null;a.Path.Clear();a.Detour=false;a.Replan=0;}
        }
        private void RequestPinnedEndpointRoom(Agent a,float dt)
        {
            if(!ContinuousActorReservations||!a.PinnedRoute||a.Person||a.Machine||a.RoadYield||a.ManualYieldReturn||a.AdmissionHold||a.GoalUnavailable||
                (a.Goal-a.Position).sqrMagnitude>64)return;
            a.EndpointPassageRetry-=dt;if(a.EndpointPassageRetry>0)return;a.EndpointPassageRetry=.25f;
            var target=a.Goal;float yaw=a.DesiredYaw;
            if(!Clear(a,target,yaw,false))return;
            var endpoint=a.At(target,yaw,Height(target));
            foreach(var b in ordered)
            {
                if(b==a||!b.Person||b.Moving||b.YieldTime>0||
                    (!b.Standing&&(b.Search!=null||b.Path.Count>0||(b.Position-b.Goal).sqrMagnitude>=.008f))||
                    (b.Position-a.Position).sqrMagnitude>64||!endpoint.Overlaps(b.CollisionBox,.1f))continue;
                var away=b.Position-endpoint.Center;if(away.sqrMagnitude<.0001f)away=endpoint.Right;away.Normalize();
                var side=new Vector2(-away.y,away.x);
                bool Available(Vector2 p)=>(p-b.Position).sqrMagnitude>=2.25f&&(p-b.Raw).sqrMagnitude<=100&&
                    !endpoint.Overlaps(b.At(p,b.Yaw,Height(p)),.1f);
                bool Reachable(Vector2 p)=>Sweep(b,b.Position,b.Yaw,p,b.Yaw,true);
                // Only seven bounded attempts here. The existing courtesy
                // scheduler remains responsible for broader failed searches.
                foreach(var point in new[]{b.Position+away*3,b.Position+away*2,b.Position+away*4,
                    b.Position+side*3,b.Position-side*3,b.Position+away*2+side*2,b.Position+away*2-side*2})
                {
                    if(!Available(point)||!Clear(b,point,b.Yaw,true,b.CompactQueue)||!ReservationFree(b,point,b.Yaw)||!Reachable(point))continue;
                    // This final footprint is distinct from an unfinished
                    // reverse waypoint. Preserve Raw and the timed return;
                    // only a complete live swept sidestep may be committed.
                    CommitPassage(a,b,point);return;
                }
            }
        }
        private void RefreshMachineGoal(Agent a,float dt)
        {
            if(!ContinuousActorReservations||!a.Machine||a.PinnedRoute||a.DesignatedBay||!a.Standing||a.RoadYield)return;
            a.MachineGoalRetry-=dt;if(a.MachineGoalRetry>0)return;a.MachineGoalRetry=.5f;
            if(Clear(a,a.Goal,a.DesiredYaw,true,true))return;
            // A distant worker can occupy the assembly marker temporarily.
            // Keep a pending search or verified approach until the machine is
            // inside the existing work-pose radius; local execution still
            // validates every dynamic sweep. Static invalidation stays immediate.
            if((a.Goal-a.Position).sqrMagnitude>16.8f*16.8f&&(a.Search!=null||a.Path.Count>0)&&
                Clear(a,a.Goal,a.DesiredYaw,false,true))return;
            // Core can stop before another body arrives at this worksite.
            // Maintain the existing free assembly pose without changing Raw;
            // reserving a distant occupied pose makes every path search fail.
            var point=Free(a,a.Raw,a.DesiredYaw,true,true,goalRequest:true);
            if((point-a.Goal).sqrMagnitude<.0001f)return;
            a.Goal=point;a.Path.Clear();a.Search=null;a.Detour=false;
            a.Replan=a.Blocked=0;goalBinsDirty=true;
        }
        private bool PedestrianLine(Agent a,Vector2 from,Vector2 to,bool dynamic)
            =>PedestrianLineQuery(a,from,to,dynamic);
        private bool PedestrianLineQuery(Agent a,Vector2 from,Vector2 to,bool dynamic,Box? only=null)
        {
            var delta=to-from;
            float length=delta.magnitude,half=a.CurrentBox.Half.x,bodyRadius=a.CurrentBox.Half.magnitude;
            var minimum=Vector2.Min(from,to);
            var maximum=Vector2.Max(from,to);
            bool Hits(Box b,float margin,bool stationary)
            {
                float radius=b.Half.magnitude+bodyRadius+margin;
                if(b.Center.x+radius<minimum.x||b.Center.x-radius>maximum.x||b.Center.y+radius<minimum.y||b.Center.y-radius>maximum.y)return false;
                if(stationary&&(b.Reservation||a.EnvelopeExit)&&ExitsVolume(a,b,a.At(from,a.Yaw,Height(from)))&&ExitsVolume(a,b,a.At(to,a.Yaw,Height(to))))return false;
                var right=b.Right;var forward=new Vector2(-right.y,right.x);
                var size=b.Half+new Vector2(half*(Mathf.Abs(right.x)+Mathf.Abs(right.y)),half*(Mathf.Abs(forward.x)+Mathf.Abs(forward.y)))+Vector2.one*margin;
                float enter=0,leave=1;
                bool Axis(Vector2 direction,float extent)
                {
                    float start=Vector2.Dot(from-b.Center,direction),speed=Vector2.Dot(delta,direction);
                    if(Mathf.Abs(speed)<.000001f)return Mathf.Abs(start)<extent;
                    float t1=(-extent-start)/speed,t2=(extent-start)/speed;if(t1>t2){float temp=t1;t1=t2;t2=temp;}enter=Mathf.Max(enter,t1);leave=Mathf.Min(leave,t2);return enter<=leave;
                }
                if(!Axis(right,size.x)||!Axis(forward,size.y)||!Axis(Vector2.right,Mathf.Abs(right.x)*b.Half.x+Mathf.Abs(forward.x)*b.Half.y+half+margin)||!Axis(Vector2.up,Mathf.Abs(right.y)*b.Half.x+Mathf.Abs(forward.y)*b.Half.y+half+margin))return false;
                // Reject a blocked edge before sampling its entire terrain profile.
                // Only the interval inside this inflated obstacle can collide with it.
                // The midpoint usually proves an ordinary ground-level obstruction;
                // raised geometry still gets the full conservative height-range check.
                float middle=Height(Vector2.Lerp(from,to,(enter+leave)*.5f));
                if(b.Top>middle+.24f&&b.Bottom<middle+a.Body.max.y-.01f)return true;
                float bottom=float.MaxValue,top=float.MinValue;int count=Mathf.Max(1,Mathf.CeilToInt(length*(leave-enter)/.18f));
                for(int i=0;i<=count;i++){float h=Height(Vector2.Lerp(from,to,Mathf.Lerp(enter,leave,i/(float)count)));bottom=Mathf.Min(bottom,h+.23f);top=Mathf.Max(top,h+a.Body.max.y);}
                return b.Top>bottom+.01f&&b.Bottom<top-.01f;
            }
            if(only.HasValue)return !Hits(only.Value,.08f,false);
            var lower=minimum-Vector2.one*(half+.1f);var upper=maximum+Vector2.one*(half+.1f);
            foreach(var b in NearbySolids(lower,upper))if(Hits(b,.05f,true))return false;
            if(dynamic)foreach(var b in NearbyActors(lower,upper))if(b!=a&&!b.Fresh&&Hits(b.CollisionBox,.08f,false))return false;
            return LandSegment(from,to,length);
        }
        private bool LandSegment(Vector2 from,Vector2 to,float length)
        {
            int samples=Mathf.Max(1,Mathf.CeilToInt(length/.18f));
            for(int i=0;i<=samples;i++){var p=Vector2.Lerp(from,to,i/(float)samples);if(!land(p)||OutsideMap(p))return false;}
            return true;
        }
        private static Vector2 WalkAhead(Vector2 from,Vector2 to)=>Vector2.MoveTowards(from,to,WalkLookahead);
        private IEnumerator SearchWalkingGrid(Agent a,Vector2 start,Vector2 goal,bool dynamic,float reach,List<Waypoint> result,float spacing=.5f)
        {
            // A dense grove can expose hundreds of corners. Try bounded local
            // half-metre steps first; the corner graph remains the fallback for
            // passages narrower than this lattice. Every edge uses the same
            // complete pedestrian/terrain sweep as execution.
            var nodes=new List<Node>();var open=new List<int>();var costs=new Dictionary<Vector2Int,float>(SpatialKeys.Cells);
            Vector2Int Key(Vector2 p)=>new Vector2Int(Mathf.RoundToInt((p.x-start.x)/spacing),Mathf.RoundToInt((p.y-start.y)/spacing));
            void Push(int value){open.Add(value);int i=open.Count-1;while(i>0){int p=(i-1)/2;if(nodes[open[p]].F<=nodes[value].F)break;open[i]=open[p];i=p;}open[i]=value;}
            int Pop(){int value=open[0],last=open[open.Count-1];open.RemoveAt(open.Count-1);if(open.Count==0)return value;int i=0;while(i*2+1<open.Count){int c=i*2+1;if(c+1<open.Count&&nodes[open[c+1]].F<nodes[open[c]].F)c++;if(nodes[last].F<=nodes[open[c]].F)break;open[i]=open[c];i=c;}open[i]=last;return value;}
            nodes.Add(new Node{Position=start,Parent=-1,F=Vector2.Distance(start,goal)});Push(0);costs[Key(start)]=0;
            float minX=Mathf.Min(start.x,goal.x)-reach,maxX=Mathf.Max(start.x,goal.x)+reach,minZ=Mathf.Min(start.y,goal.y)-reach,maxZ=Mathf.Max(start.y,goal.y)+reach;
            int found=-1,limit=reach<=3?1500:4500;
            // A global fallback can span hundreds of metres. Its bounded node
            // allowance must cover more than the original ten-metre local leg.
            if(a.CoherentWalk&&!a.LocalWalkLeg)limit=Mathf.Min(32768,Mathf.Max(limit,Mathf.CeilToInt(Vector2.Distance(start,goal))*128));
            if(spacing<.5f)limit*=2;
            a.GridLimit=limit;a.GridNodes=1;a.GridRemaining=1;a.GridReached=a.GridBoundary=false;
            while(open.Count>0&&nodes.Count<limit)
            {
                int index=Pop();var node=nodes[index];if(node.G>costs[Key(node.Position)])continue;a.SearchNodes++;
                if((goal-node.Position).sqrMagnitude<=4&&PedestrianLine(a,node.Position,goal,dynamic)){found=index;break;}
                foreach(var direction in Directions)
                {
                    var next=node.Position+(Vector2)direction*spacing;if(next.x<minX||next.x>maxX||next.y<minZ||next.y>maxZ){a.GridBoundary=true;continue;}
                    float cost=node.G+direction.magnitude*spacing;var key=Key(next);if(costs.TryGetValue(key,out float old)&&cost>=old)continue;
                    if(!PedestrianLine(a,node.Position,next,dynamic))continue;
                    costs[key]=cost;nodes.Add(new Node{Position=next,Parent=index,G=cost,F=cost+Vector2.Distance(next,goal)*1.15f});Push(nodes.Count-1);
                }
                a.GridNodes=nodes.Count;a.GridRemaining=open.Count;
                yield return null;
            }
            a.GridNodes=nodes.Count;a.GridRemaining=open.Count;a.GridReached=found>=0;
            if(found<0)yield break;
            var points=new List<Vector2>{goal};while(found>0){points.Add(nodes[found].Position);found=nodes[found].Parent;}points.Reverse();
            var previous=start;
            for(int i=0;i<points.Count;i++)
            {
                var point=points[i];var direction=point-previous;if(direction.sqrMagnitude<.000001f)continue;
                if(i+1<points.Count)
                {
                    var next=points[i+1]-point;
                    // The same straight path needs no braking at every lattice
                    // cell. Keep every change of direction and the final point.
                    if(Mathf.Abs(direction.x*next.y-direction.y*next.x)<.000001f&&Vector2.Dot(direction,next)>0)continue;
                }
                result.Add(new Waypoint{Position=point,Yaw=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg});previous=point;
            }
        }
        private IEnumerator SearchPedestrian(Agent a,bool dynamic,Vector2? verifiedCorner=null)
        {
            bool guidedWalking=ContinuousActorReservations||a.CoherentWalk;
            // Continuous corner graph: a metre lattice can miss a perfectly walkable
            // passage between waiting people. Inflated corners preserve those gaps.
            var start=a.Position;var goal=a.Goal;
            if(ContinuousActorReservations&&dynamic&&a.CoherentWalk&&!a.CompactQueue)
            {
                // Distant stationary people can close the final route while
                // they are still outside courtesy range. Solve the static
                // route first, then its next short full-body dynamic leg.
                // The original Goal/Raw remains pending throughout both jobs.
                if(!verifiedCorner.HasValue)
                {
                    var staticRoute=SearchPedestrian(a,false);
                    while(staticRoute.MoveNext())yield return null;
                    if(a.Path.Count>0)verifiedCorner=a.Path[0].Position;
                    a.Path.Clear();a.LocalWalkLeg=false;
                }
                start=a.Position;
                if(verifiedCorner.HasValue&&(verifiedCorner.Value-start).sqrMagnitude>.01f&&PedestrianLine(a,start,verifiedCorner.Value,false))
                {goal=Vector2.MoveTowards(start,verifiedCorner.Value,6);a.LocalWalkLeg=true;}
            }
            if(a.CoherentWalk&&!a.FullWalkRoute&&(goal-start).sqrMagnitude>WalkLookahead*WalkLookahead)
            {
                var aim=WalkAhead(start,goal);
                if(!LandSegment(start,aim,WalkLookahead)||guidedWalking&&!PedestrianLine(a,start,aim,false))aim=pedestrianHint?.Invoke(start,goal)??aim;
                var direction=(aim-start).normalized;
                // Solve the next useful step around the obstacle, not a line
                // to a changing destination several hundred metres away.
                var local=Free(a,aim,a.Yaw,false,false,p=>(p-start).sqrMagnitude<=256&&Vector2.Dot(p-start,direction)>1,avoidActors:dynamic);
                // A free point can belong to an isolated pocket in a grove.
                // Prefer a reachable advancing leg before spending the search
                // budget repeatedly trying to enter that same pocket. Retain
                // the corner/grid fallback when a wall needs a longer bypass.
                bool connected=PedestrianLine(a,start,local,dynamic);
                if(!connected)
                {
                    for(int ring=1;ring<=24&&!connected;ring++)
                    {
                        int count=8*ring;float radius=ring*.7f;
                        for(int n=0;n<count;n++)
                        {
                            float angle=n/(float)count*Mathf.PI*2+(a.Id%7)*.21f;
                            var point=aim+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                            if((point-start).sqrMagnitude<=256&&Vector2.Dot(point-start,direction)>1&&
                                Clear(a,point,a.Yaw,dynamic)&&PedestrianLine(a,start,point,dynamic))
                            {local=point;connected=true;break;}
                            yield return null;
                        }
                    }
                }
                // If the next patch has no visible advancing point, solve to
                // the real destination. A local pocket may require going away
                // from the short aim before the complete route can advance.
                if(connected&&(local-start).sqrMagnitude>.25f){goal=local;a.LocalWalkLeg=true;}
            }
            if(ContinuousActorReservations&&dynamic&&a.Person&&a.CoherentWalk&&!a.CompactQueue&&a.LocalWalkLeg&&
                Clear(a,goal,a.Yaw,false)&&PedestrianLine(a,start,goal,false))
            {
                var endpoint=a.At(goal,a.Yaw,Height(goal));var extent=Extent(endpoint)+Vector2.one*.1f;
                var occupants=NearbyActors(endpoint.Center-extent,endpoint.Center+extent).Where(b=>b!=a&&!b.Fresh&&endpoint.Overlaps(b.CollisionBox,.08f)).ToArray();
                if(occupants.Length>0&&occupants.All(b=>b.Person&&!b.CompactQueue))
                {
                    // No dynamic route can end inside a waiting worker. Retain
                    // this verified static leg for its actual courtesy request;
                    // execution still checks every full live sweep before moving.
                    a.WalkSearchTarget=goal;a.SearchGoal=goal;
                    var direction=goal-start;a.Path.Add(new Waypoint{Position=goal,Yaw=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg});yield break;
                }
            }
            if(ContinuousActorReservations&&a.CoherentWalk&&!a.CompactQueue)a.WalkSearchTarget=goal;
            a.SearchGoal=goal;
            // A clear guided leg needs no visibility graph. Use the same full
            // body/land check as graph edges and execution, including actors
            // for a dynamic detour. Dense crowds can take this identical leg
            // without first collecting irrelevant obstacle corners.
            if((guidedWalking||a.LocalWalkLeg)&&PedestrianLine(a,start,goal,dynamic))
            {
                var direction=goal-start;
                a.Path.Add(new Waypoint{Position=goal,Yaw=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg});yield break;
            }
            a.SearchGoal=goal;a.SearchPoints=2;
            // Most guided legs only need the corner beside the walker. Search
            // that window first, then retain the original wider graph when a
            // long wall or a crowded passage requires a larger detour.
            bool nearWalkingGoal=(a.Goal-start).sqrMagnitude<=WalkLookahead*WalkLookahead;
            foreach(float reach in guidedWalking&&(a.LocalWalkLeg||nearWalkingGoal)?
                nearWalkingGoal?new[]{3f,12f,24f,48f,96f}:new[]{3f,12f,24f,48f}:guidedWalking?new[]{24f,48f,96f}:new[]{a.LocalWalkLeg?12f:24f})
            {
            var points=new List<Vector2>{start,goal};var unique=new HashSet<Vector2Int>(SpatialKeys.Cells);
            float minX=Mathf.Min(start.x,goal.x)-reach,maxX=Mathf.Max(start.x,goal.x)+reach,minZ=Mathf.Min(start.y,goal.y)-reach,maxZ=Mathf.Max(start.y,goal.y)+reach;
            float low=Mathf.Min(Height(start),Height(goal))+.23f,high=Mathf.Max(Height(start),Height(goal))+a.Body.max.y;
            bool boundedHeight=!guidedWalking;
            if(guidedWalking&&terrainHeightRange!=null)
            {
                var range=terrainHeightRange(new Vector2(minX,minZ),new Vector2(maxX,maxZ));
                low=range.x+.23f;high=range.y+a.Body.max.y;boundedHeight=true;
            }
            var padding=Vector2.one*(2*a.CurrentBox.Half.x+.1f);
            var lower=new Vector2(minX,minZ)-padding;var upper=new Vector2(maxX,maxZ)+padding;
            // The existing spatial index contains every box intersecting this
            // window. Include the complete inflated-corner margin, and retain
            // full-world collision checks for every candidate and executed edge.
            var obstacles=guidedWalking?NearbySolids(lower,upper).ToList():new List<Box>(solids);
            if(dynamic)obstacles.AddRange((guidedWalking?NearbyActors(lower,upper).Distinct():ordered).Where(b=>b!=a&&!b.Fresh).Select(b=>b.CurrentBox));
            if(guidedWalking)
            {
                // The runtime supplies extrema of every terrain triangle and
                // deck inside the window, rather than just the two endpoints.
                // Without that guarantee retain all heights conservatively.
                obstacles.RemoveAll(b=>boundedHeight&&(b.Top<=low||b.Bottom>=high)||b.Center.x+b.Half.magnitude<minX||b.Center.x-b.Half.magnitude>maxX||b.Center.y+b.Half.magnitude<minZ||b.Center.y-b.Half.magnitude>maxZ);
                if(terrainHeightRange!=null)obstacles.RemoveAll(b=>
                {
                    // A distant hill must not retain every upper window of a
                    // low building. Only roots beside this obstacle can hit it;
                    // include their full body radius in the exact terrain bound.
                    var extent=Extent(b)+a.CurrentBox.Half+Vector2.one*.051f;
                    var lower=Vector2.Max(new Vector2(minX,minZ),b.Center-extent);
                    var upper=Vector2.Min(new Vector2(maxX,maxZ),b.Center+extent);
                    if(lower.x>upper.x||lower.y>upper.y)return true;
                    var range=terrainHeightRange(lower,upper);
                    return b.Top<=range.x+.23f||b.Bottom>=range.y+a.Body.max.y;
                });
                var startBox=a.At(start,a.Yaw,Height(start));
                var plots=obstacles.Where(b=>b.Reservation&&b.Yaw==0&&!startBox.Overlaps(b,.05f)).ToArray();
                // A forbidden plot already contains its interior walls. Their
                // corners cannot provide a legal walking edge from outside it.
                // Execution still tests every real wall and the whole plot;
                // a pedestrian starting inside retains all egress geometry.
                obstacles.RemoveAll(b=>!b.Reservation&&b.Yaw==0&&plots.Any(p=>p.Owner==b.Owner&&b.Bottom>=p.Bottom&&b.Top<=p.Top&&
                    b.Center.x-b.Half.x>=p.Center.x-p.Half.x&&b.Center.x+b.Half.x<=p.Center.x+p.Half.x&&b.Center.y-b.Half.y>=p.Center.y-p.Half.y&&b.Center.y+b.Half.y<=p.Center.y+p.Half.y));
            }
            foreach(var b in obstacles)
            {
                if(boundedHeight&&(b.Top<=low||b.Bottom>=high)||b.Center.x+b.Half.magnitude<minX||b.Center.x-b.Half.magnitude>maxX||b.Center.y+b.Half.magnitude<minZ||b.Center.y-b.Half.magnitude>maxZ)continue;
                var r=b.Right;var f=b.Forward;float half=a.CurrentBox.Half.x;
                var extent=b.Half+new Vector2(half*(Mathf.Abs(r.x)+Mathf.Abs(r.y)),half*(Mathf.Abs(f.x)+Mathf.Abs(f.y)))+Vector2.one*(dynamic&&agents.ContainsKey(b.Owner)?.081f:.051f);
                for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                {
                    var p=b.Center+r*(extent.x*x)+f*(extent.y*z);var key=new Vector2Int(Mathf.RoundToInt(p.x*1000),Mathf.RoundToInt(p.y*1000));
                    if(p.x>=minX&&p.x<=maxX&&p.y>=minZ&&p.y<=maxZ&&unique.Add(key)&&Clear(a,p,a.Yaw,dynamic))points.Add(p);
                }
                yield return null;
            }
            a.SearchPoints=points.Count;
            // A long coherent return can also need a terrain-height passage
            // that has no visible obstacle corner. Keep the same grid fallback
            // for that M1 case; ordinary M0 walking retains its previous graph.
            if((guidedWalking||a.CoherentWalk&&!a.LocalWalkLeg)&&points.Count>32)
            {
                var gridPath=new List<Waypoint>();var search=SearchWalkingGrid(a,start,goal,dynamic,reach,gridPath);
                while(search.MoveNext())yield return null;
                if(gridPath.Count>0){a.Path.AddRange(gridPath);yield break;}
                // A narrow passage can fall between the coarse lattice lines.
                // Refine the same full-body search before the corner fallback.
                if(a.CoherentWalk)
                {
                    search=SearchWalkingGrid(a,start,goal,dynamic,reach,gridPath,.25f);
                    while(search.MoveNext())yield return null;
                    if(gridPath.Count>0){a.Path.AddRange(gridPath);yield break;}
                    // A boundary-limited component must see the next window
                    // before spending its budget on all pairs of local corners.
                    if(a.GridBoundary&&reach<96)continue;
                }
            }
            var costs=Enumerable.Repeat(float.MaxValue,points.Count).ToArray();var parent=Enumerable.Repeat(-1,points.Count).ToArray();var closed=new bool[points.Count];costs[0]=0;int found=-1;
            while(true)
            {
                int best=-1;float score=float.MaxValue;
                for(int i=0;i<points.Count;i++)if(!closed[i]&&costs[i]<float.MaxValue){float f=costs[i]+Vector2.Distance(points[i],goal);if(f<score){score=f;best=i;}}
                if(best<0)break;if(best==1){found=1;break;}closed[best]=true;a.SearchNodes++;
                // Try the destination first. A visible continuation is sufficient for
                // presentation; simulation path costs and timing remain in Core.
                for(int order=1;order<=points.Count;order++)
                {
                    int i=order%points.Count;if(i==best||closed[i])continue;float cost=costs[best]+Vector2.Distance(points[best],points[i]);if(cost>=costs[i])continue;
                    if(PedestrianLine(a,points[best],points[i],dynamic))
                    {
                        costs[i]=cost;parent[i]=best;if(i==1){found=1;break;}
                        // A nearby tree/building corner often already exposes
                        // the local destination. Check that complete second
                        // edge before expanding the rest of the corner graph.
                        if(guidedWalking&&PedestrianLine(a,points[i],goal,dynamic))
                        {costs[1]=cost+Vector2.Distance(points[i],goal);parent[1]=i;found=1;break;}
                    }
                    yield return null;
                }
                if(found>=0)break;
            }
            if(found<0)continue;
            var path=new List<Waypoint>();while(found>0){var p=points[found];var previous=points[parent[found]];var direction=p-previous;path.Add(new Waypoint{Position=p,Yaw=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg});found=parent[found];}path.Reverse();a.Path.AddRange(path);
            yield break;
            }
            PlanFailures++;a.SearchFailures++;
        }
        private IEnumerator SearchPath(Agent a,bool dynamic)
        {
            // A distant free construction machine retains its global destination.
            // First try the bounded local dynamic bypass; if that window cannot
            // connect, do not restart it forever while blocking a junction.
            // A stopped logical worksite can still need a wide physical approach.
            // Keep the same full searches and reachable-work-pose fallback near it.
            bool longMachine=ContinuousActorReservations&&a.Machine&&!a.PinnedRoute&&!a.DesignatedBay&&((a.Goal-a.Position).sqrMagnitude>1024||a.Standing);
            if(longMachine&&dynamic)
            {
                var local=SearchVehicleLattice(a,true,1,4500,12);
                while(local.MoveNext())yield return null;
                if(a.Path.Count>0)yield break;
            }
            int limit=longMachine?Mathf.Min(32768,Mathf.Max(4500,Mathf.CeilToInt(Vector2.Distance(a.Position,a.Goal))*128)):4500;
            float reach=longMachine?48:12;
            if(longMachine)
            {
                var coarse=SearchVehicleLattice(a,dynamic,2,Mathf.Min(2048,limit),reach,false);
                while(coarse.MoveNext())yield return null;
                if(a.Path.Count>0)yield break;
            }
            // Offset openings still use the full-body metre lattice. The same
            // per-frame search budget serves local and global work fairly.
            var fine=SearchVehicleLattice(a,dynamic,1,limit,reach,!longMachine);
            while(fine.MoveNext())yield return null;
            if(a.Path.Count==0&&longMachine&&a.Standing)
            {
                // Free assembly poses need a reachable approach, not just an
                // unoccupied body at the final point. Try a bounded set inside
                // the existing16.8m Free radius, closest to this arriving body.
                var alternative=SearchMachineWorkPose(a,dynamic,limit,reach);
                while(alternative.MoveNext())yield return null;
            }
            if(a.Path.Count==0&&longMachine&&pedestrianHint!=null)
            {
                // Reuse the read-only dry cell route to choose a short aim.
                // It is only a hint: full body/terrain/dynamic sweeps still
                // decide every committed corner, never the logical path alone.
                var guided=SearchGuidedMachine(a,dynamic);
                while(guided.MoveNext())yield return null;
                if(a.Path.Count>0)yield break;
            }
            if(a.Path.Count==0)PlanFailures++;
        }
        private IEnumerator SearchGuidedMachine(Agent a,bool dynamic)
        {
            var hint=pedestrianHint(a.Position,a.Raw);
            if(!hint.HasValue||(hint.Value-a.Position).sqrMagnitude<1||(hint.Value-a.Position).sqrMagnitude>400)yield break;
            var direction=(hint.Value-a.Position).normalized;var side=new Vector2(-direction.y,direction.x);
            var raw=a.Raw;
            foreach(var point in new[]{hint.Value,hint.Value+side*2,hint.Value-side*2,hint.Value-direction*2})
            {
                if(a.Raw!=raw)yield break;
                bool legal=false;
                foreach(float yaw in new[]{a.Yaw,0,45,90,135,180,225,270,315})
                {if(Clear(a,point,yaw,dynamic)){legal=true;break;}yield return null;}
                if(!legal)continue;
                var route=SearchVehicleLattice(a,dynamic,1,4500,12,false,point);
                while(route.MoveNext())yield return null;
                if(a.Path.Count>0)yield break;
            }
        }
        private IEnumerator SearchMachineWorkPose(Agent a,bool dynamic,int limit,float reach)
        {
            var raw=a.Raw;var original=a.Goal;var origin=a.Position;
            var candidates=new List<Vector2>();var rings=FreeRingCache.Offsets[(int)(a.Id%7)+6];
            for(int ring=1;ring<=24;ring++)foreach(var offset in rings[ring-1])
            {
                if(a.Raw!=raw)yield break;
                var point=raw+offset;
                if((point-original).sqrMagnitude>=4&&(point-raw).sqrMagnitude<=16.8f*16.8f+.01f&&
                    Clear(a,point,a.DesiredYaw,true,true)&&ReservationFree(a,point,a.DesiredYaw))candidates.Add(point);
                yield return null;
            }
            var selected=new List<Vector2>();
            // Nearby free poses can all be inside the same inaccessible pocket.
            // Keep six attempts, but spread them around the existing worksite
            // circle before repeating the closest side. Every candidate still
            // needs a complete physical route and retains the original Raw.
            while(selected.Count<6)
            {
                bool found=false;var chosen=Vector2.zero;float widest=-1,closest=float.PositiveInfinity;
                foreach(var point in candidates)
                {
                    float spread=float.PositiveInfinity;
                    foreach(var prior in selected)spread=Mathf.Min(spread,(point-prior).sqrMagnitude);
                    if(selected.Count>0&&spread<16)continue;
                    float approach=(point-origin).sqrMagnitude;
                    bool better=selected.Count==0?approach<closest:spread>widest||spread==widest&&approach<closest;
                    if(!found||better){found=true;chosen=point;widest=spread;closest=approach;}
                }
                if(!found)break;selected.Add(chosen);
            }
            foreach(var point in selected)
            {
                if(a.Raw!=raw)yield break;
                if(!Clear(a,point,a.DesiredYaw,true,true)||!ReservationFree(a,point,a.DesiredYaw))continue;
                a.Goal=point;a.SearchDestination=point;goalBinsDirty=true;
                var coarse=SearchVehicleLattice(a,dynamic,2,Mathf.Min(2048,limit),reach,false);
                while(coarse.MoveNext())yield return null;
                if(a.Path.Count==0)
                {
                    var fine=SearchVehicleLattice(a,dynamic,1,limit,reach,false);
                    while(fine.MoveNext())yield return null;
                }
                if(a.Path.Count>0)yield break;
                if(a.Raw!=raw||a.Goal!=point)yield break;
                a.Goal=original;a.SearchDestination=original;goalBinsDirty=true;
            }
        }
        private IEnumerator SearchVehicleLattice(Agent a,bool dynamic,float spacing,int nodeLimit,float reach,bool localTarget=true,Vector2? guidedGoal=null)
        {
            var origin=a.Position;var goal=guidedGoal??a.Goal;float destinationYaw=a.DesiredYaw;
            // A free M2 machine may need to back out of an entire narrow
            // corridor, including a manoeuvre far from either endpoint.
            bool reverseMachine=ContinuousActorReservations&&a.Machine&&!a.PinnedRoute&&!a.DesignatedBay;
            // Keep the source destination on the global fallback. Every dynamic
            // edge still checks current physical bodies and the complete turn.
            if(localTarget&&dynamic&&(goal-origin).sqrMagnitude>144){var direction=(goal-origin).normalized;var intermediate=origin+direction*12;float localHeading=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;if(Clear(a,intermediate,localHeading,true)){goal=intermediate;destinationYaw=localHeading;}}
            var nodes=new List<Node>();var open=new List<int>();var best=new Dictionary<(int,int,int),float>();
            void Push(int value){open.Add(value);int i=open.Count-1;while(i>0){int p=(i-1)/2;if(nodes[open[p]].F<=nodes[value].F)break;open[i]=open[p];i=p;}open[i]=value;}
            int Pop(){int value=open[0],last=open[open.Count-1];open.RemoveAt(open.Count-1);if(open.Count==0)return value;int i=0;while(i*2+1<open.Count){int c=i*2+1;if(c+1<open.Count&&nodes[open[c+1]].F<nodes[open[c]].F)c++;if(nodes[last].F<=nodes[open[c]].F)break;open[i]=open[c];i=c;}open[i]=last;return value;}
            float startYaw=a.Yaw;nodes.Add(new Node{Position=origin,H=8,Parent=-1,F=Vector2.Distance(origin,goal)});Push(0);best[(0,0,8)]=0;int found=-1;float goalYaw=a.Yaw;
            (int,int,int) Key(Vector2 p,int h)=>(Mathf.RoundToInt((p.x-origin.x)*4),Mathf.RoundToInt((p.y-origin.y)*4),h);
            float minX=Mathf.Min(origin.x,goal.x)-reach,maxX=Mathf.Max(origin.x,goal.x)+reach,minZ=Mathf.Min(origin.y,goal.y)-reach,maxZ=Mathf.Max(origin.y,goal.y)+reach;
            while(open.Count>0&&nodes.Count<nodeLimit)
            {
                a.SearchNodes++;int index=Pop();var node=nodes[index];var p=node.Position;float nodeYaw=node.H==8?startYaw:node.H*45;
                var approach=goal-p;// Free construction machines have no assigned terminal berth heading.
                // Keep a legal arrival orientation; pinned road poses still require theirs.
                float finalYaw=ContinuousActorReservations&&a.Machine&&!a.PinnedRoute&&!a.DesignatedBay?nodeYaw:destinationYaw;
                // A short queued road pose can have a clear continuous turn
                // even when driving at the position first blocks its last angle.
                // Try that complete pose once from the start before the lattice.
                bool connect=approach.sqrMagnitude<2.1f*spacing*spacing||ContinuousActorReservations&&a.PinnedRoute&&index==0&&approach.sqrMagnitude<64&&Mathf.Abs(Vector2.Dot(approach.normalized,new Vector2(Mathf.Sin(finalYaw*Mathf.Deg2Rad),Mathf.Cos(finalYaw*Mathf.Deg2Rad))))>=.7071f;
                if(connect&&Sweep(a,p,nodeYaw,goal,finalYaw,dynamic)){found=index;goalYaw=finalYaw;break;}
                int successors=nodes.Count;
                // A body between a parked vehicle and a wall may have room to straighten
                // before translating. The continuous start angle is a distinct search pose.
                for(int orientation=0;!a.Person&&orientation<8;orientation++)
                {
                    float angle=Mathf.Abs(Mathf.DeltaAngle(nodeYaw,orientation*45));if(angle<.01f||angle>90.01f)continue;
                    float cost=node.G+.1f+angle/90;var key=Key(p,orientation);if(best.TryGetValue(key,out float old)&&cost>=old)continue;
                    if(!Sweep(a,p,nodeYaw,p,orientation*45,dynamic))continue;
                    best[key]=cost;nodes.Add(new Node{Position=p,H=orientation,Parent=index,G=cost,F=cost+approach.magnitude*1.35f});Push(nodes.Count-1);
                }
                for(int h=0;h<8;h++)
                for(int reverse=0;reverse<(!a.Person&&(!a.Machine||reverseMachine)&&(reverseMachine||(p-origin).sqrMagnitude<100||(p-goal).sqrMagnitude<100)?2:1);reverse++)
                {
                    int orientation=(h+reverse*4)%8;
                    if(!a.Person&&!a.Machine&&Mathf.Abs(Mathf.DeltaAngle(nodeYaw,orientation*45))>90.01f)continue;
                    var dir=Directions[h];var next=p+new Vector2(dir.x,dir.y)*spacing;if(next.x<minX||next.x>maxX||next.y<minZ||next.y>maxZ)continue;
                    float cost=node.G+dir.magnitude*spacing*(reverse==0?1:1.35f)+(a.Person?.01f:.15f)*Mathf.Abs(Mathf.DeltaAngle(nodeYaw,orientation*45))/45;
                    var key=Key(next,orientation);if(best.TryGetValue(key,out float old)&&cost>=old)continue;
                    if(!Sweep(a,p,nodeYaw,next,orientation*45,dynamic))continue;
                    best[key]=cost;nodes.Add(new Node{Position=next,H=orientation,Parent=index,G=cost,F=cost+Vector2.Distance(next,goal)*1.35f});Push(nodes.Count-1);
                }
                // A legal snap to a lattice angle can lead into a dead end.
                // Retain the bounded exact-heading line as an alternative: a
                // short reverse may be needed before that snap becomes useful.
                // Quarter-metre poses already have distinct lattice keys. A
                // tight M2 body can need that small opening before it can turn.
                // Every step and turn still uses the complete body sweep.
                if(node.H==8&&(ContinuousActorReservations||nodes.Count==successors)&&(reverseMachine||(p-origin).sqrMagnitude<64))
                {
                    var forward=new Vector2(Mathf.Sin(startYaw*Mathf.Deg2Rad),Mathf.Cos(startYaw*Mathf.Deg2Rad));
                    float headingSpacing=ContinuousActorReservations&&a.PinnedRoute?.25f:.5f;
                    foreach(float sign in new[]{1f,-1f})
                    {
                        var next=p+forward*(sign*headingSpacing);var key=Key(next,8);float cost=node.G+headingSpacing*(sign>0?1f:1.35f);
                        if(next.x<minX||next.x>maxX||next.y<minZ||next.y>maxZ||best.TryGetValue(key,out float old)&&cost>=old||!Sweep(a,p,nodeYaw,next,nodeYaw,dynamic))continue;
                        best[key]=cost;nodes.Add(new Node{Position=next,H=8,Parent=index,G=cost,F=cost+Vector2.Distance(next,goal)*1.35f});Push(nodes.Count-1);
                    }
                }
                yield return null;
            }
            if(found<0)yield break;
            var path=new List<Waypoint>{new Waypoint{Position=goal,Yaw=goalYaw}};while(found>0){var n=nodes[found];path.Add(new Waypoint{Position=n.Position,Yaw=n.H==8?startYaw:n.H*45});found=n.Parent;}path.Reverse();a.Path.AddRange(path);
        }
        private void AdvanceSearches(float clock)
        {
            if(!ProfileNavigation){AdvanceSearchesUnprofiled(clock);return;}
            long started=NavStamp();try{AdvanceSearchesUnprofiled(clock);}finally{NavMeasure("Move.searches",started);}
        }
        private void AdvanceSearchesUnprofiled(float clock)
        {
            // One shared budget for all bodies, with round-robin service. A difficult
            // manoeuvre must never monopolise the render thread or starve another search.
            var watch=System.Diagnostics.Stopwatch.StartNew();int idle=0;float budget=Mathf.Clamp(clock,1,4);
            if(ContinuousActorReservations)budget=Mathf.Max(budget,Mathf.Clamp(ordered.Count(a=>a.Search!=null)/64f,1,4));
            // A few difficult pedestrian returns need the same bounded service
            // already available to a dense crowd. Keep the existing 4ms cap;
            // do not leave a long global search at the minimum 1ms indefinitely.
            if(ordered.Any(a=>a.Person&&a.CoherentWalk&&a.Search!=null&&a.Waiting>2))budget=ContinuousActorReservations&&clock>=4&&ordered.Count(a=>a.Person&&a.Search!=null)>=16?8f:4f;
            if(ContinuousActorReservations&&ordered.Any(a=>a.Machine&&!a.PinnedRoute&&a.Search!=null))
            {
                // A full-body machine node must not wait behind hundreds of
                // crowd graph edges. Reserve a bounded share of the EXISTING
                // budget; the ordinary round robin keeps the remaining time.
                long machineStamp=ProfileNavigation?NavStamp():0;int visited=0,units=0;
                while(visited<ordered.Count&&units<8&&watch.Elapsed.TotalMilliseconds<Mathf.Min(.5f,budget))
                {
                    machineSearchCursor=(machineSearchCursor+1)%ordered.Count;var machine=ordered[machineSearchCursor];
                    if(!machine.Machine||machine.PinnedRoute||machine.Search==null){visited++;continue;}
                    visited=0;units++;if(!machine.Search.MoveNext())machine.Search=null;
                }
                if(ProfileNavigation)NavMeasure("Move.searches.machine",machineStamp);
            }
            while(ordered.Count>0&&watch.Elapsed.TotalMilliseconds<budget&&idle<ordered.Count)
            {
                searchCursor=(searchCursor+1)%ordered.Count;var a=ordered[searchCursor];
                if(a.Search==null){idle++;continue;}idle=0;
                // A vehicle yields per expanded node; a pedestrian yields per edge
                // or obstacle. Batch those cheaper units to avoid starving foot traffic.
                int quantum=a.Person?16:1;
                for(int i=0;i<quantum&&a.Search!=null;i++){if(!a.Search.MoveNext())a.Search=null;if(watch.Elapsed.TotalMilliseconds>=budget)break;}
            }
        }
        private void Apply(Agent a)
        {
            var p=world.TransformPoint(new Vector3(a.Position.x,0,a.Position.y));p.y=ground(p);a.CurrentBox=a.At(a.Position,a.Yaw,p.y);
            if(reservingMovement&&ContinuousActorReservations)
            {
                var start=a.At(a.StepOrigin,a.StepYaw,Height(a.StepOrigin));float angle=Mathf.DeltaAngle(a.StepYaw,a.Yaw);
                var middle=(a.StepOrigin+a.Position)*.5f;var box=a.At(middle,a.StepYaw+angle*.5f,Height(middle));var halfTranslation=(a.Position-a.StepOrigin)*.5f;
                float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
                box.Half+=a.Person?new Vector2(Mathf.Abs(halfTranslation.x),Mathf.Abs(halfTranslation.y)):
                    new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,box.Right)),Mathf.Abs(Vector2.Dot(halfTranslation,box.Forward)))+Vector2.one*(radius*Mathf.Abs(angle)*Mathf.Deg2Rad*.5f);
                box.Bottom=Mathf.Min(start.Bottom,a.CurrentBox.Bottom);box.Top=Mathf.Max(start.Top,a.CurrentBox.Top);a.StepBox=box;a.StepReserved=true;
            }
            IndexAgent(a);a.Root.SetPositionAndRotation(p,world.rotation*Quaternion.Euler(0,a.Yaw,0));
        }
        private bool QueueRoom(Agent a,Vector2 next,float yaw)
        {
            if(!ProfileNavigation){return QueueRoomUnprofiled(a,next,yaw);}
            long started=NavStamp();try{return QueueRoomUnprofiled(a,next,yaw);}finally{NavMeasure("Move.queue",started);}
        }
        private bool QueueRoomUnprofiled(Agent a,Vector2 next,float yaw)
        {
            // Straight M1 queues fit canonical four-metre slots. A turning lead
            // body still needs room for its rear corner to swing out.
            if(a.Person||a.Machine||a.RoadYield||a.Detour&&a.Path.Count>0)return true;
            // An admitted manoeuvre already owns its turning room. An additional
            // braking envelope must not prevent that owner from clearing the area.
            if(a.PinnedRoute&&(junctionOwners.Values.Contains(a.Id)||ContinuousActorReservations&&roadEntries.ContainsKey(a.Id)))return true;
            var box=a.At(next,yaw,Height(next));float forward=Vector2.Dot(next-a.Position,box.Forward);
            if(forward<=.00001f&&!a.PinnedRoute)return true;
            // Preserve manoeuvring room before a direct approach compresses a queue.
            // A validated detour/reverse uses the actual body, not this braking envelope.
            box.Center+=box.Forward*(forward<0?-.8f:.8f);box.Half.y+=.8f;
            foreach(var b in ordered)
            {
                if(b==a||b.Person||b.Machine||b.Fresh||b.RoadYield)continue;
                float alignment=Mathf.Abs(Mathf.DeltaAngle(yaw,b.Yaw));
                bool turningRoom=!(ContinuousActorReservations&&SettledRoadPose(b))&&a.PinnedRoute&&b.PinnedRoute&&(b.Position-a.Position).sqrMagnitude<100&&junctions.Any(p=>roadDegree[p]>1&&(p-b.Position).sqrMagnitude<64);
                if(a.PinnedRoute && Mathf.Min(alignment,Mathf.Abs(180-alignment))<5&&!turningRoom)continue;
                if(box.Overlaps(b.CurrentBox,.08f))return false;
            }
            return true;
        }
        private bool CanDetour(Agent a)
        {
            if(!a.PinnedRoute||a.RoadYield)return true;
            if(ContinuousActorReservations&&a.FlexibleRoute)return true;
            // A moving freight queue keeps its order. Workers, construction
            // machinery and parked bodies can require a local bypass instead.
            return ordered.Any(b=>b!=a && !b.Fresh && (b.Person||b.Machine||b.Standing) &&
                (b.Position-a.Position).sqrMagnitude<49);
        }
        private Box Junction(Vector2 position)=>new Box{Center=position,Half=Vector2.one*(roadDegree.TryGetValue(position,out int degree)&&degree==1?2.8f:3.5f),Bottom=-100,Top=300};
        private static bool PositionedLaneStop(Agent a)=>a.PinnedRoute&&a.Standing&&!a.Fresh&&(a.Position-a.Goal).sqrMagnitude<.0025f;
        private static bool SettledLaneStop(Agent a)=>PositionedLaneStop(a)&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<.5f;
        private bool SettledRoadPose(Agent a)=>SettledLaneStop(a)||ContinuousActorReservations&&a.PinnedRoute&&a.TerminalStop&&!a.Fresh&&!a.RoadYield&&!a.ManualYieldReturn&&
            (a.Goal-a.Raw).sqrMagnitude<.0001f&&(a.Position-a.Goal).sqrMagnitude<.0025f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<.5f;
        private bool CompatibleLanes(Agent a,Vector2 next,float yaw,Agent b)
        {
            if(!b.PinnedRoute||b.Fresh)return false;
            var move=next-a.Position;var other=b.Goal-b.Position;
            if(move.sqrMagnitude<1e-8f)return false;
            // A completed or held straight pose still has a lane direction. It
            // must not reserve the disjoint opposing lane indefinitely. Turning
            // and body sweeps remain mandatory for both participants.
            if(other.sqrMagnitude<1e-6f){if(!b.Standing||b.Path.Count!=0)return false;other=b.CurrentBox.Forward;}
            move.Normalize();other.Normalize();
            float parallel=Vector2.Dot(move,other);
            if(parallel<0&&(a.TurnSoon||b.TurnSoon)&&
                (!ContinuousActorReservations||!DisjointStraightLegs(a,b)))return false;
            if(Mathf.Abs(parallel)<.999f || Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw))>=.5f ||
                Mathf.Abs(Mathf.DeltaAngle(b.Yaw,b.DesiredYaw))>=.5f)return false;
            var side=new Vector2(-move.y,move.x);
            var proposed=a.At(next,yaw,0);var current=b.CurrentBox;
            if(Vector2.Dot(move,proposed.Forward)<.999f || Vector2.Dot(other,current.Forward)<.999f)return false;
            float separation=Mathf.Abs(Vector2.Dot(proposed.Center-current.Center,side));
            // Let a straight queue follow its leader through an intersection.
            // Different lanes must be disjoint; every body still sweeps its move.
            if(parallel>0 && separation<.1f && Vector2.Dot(current.Center-proposed.Center,move)>0)return true;
            float span(Box box)=>Mathf.Abs(Vector2.Dot(box.Right,side))*box.Half.x+Mathf.Abs(Vector2.Dot(box.Forward,side))*box.Half.y;
            return separation>=span(proposed)+span(current)+.08f;
        }
        private static bool DisjointStraightLegs(Agent a,Agent b)
        {
            // A future queued turn must not reserve the opposing lane before
            // either straight leg has finished. Bound BOTH complete current
            // legs, including their body offsets and tiny heading round-off.
            // Actual turns, intermediate detours and M1 keep serial admission.
            bool Straight(Agent actor)
            {
                if(Mathf.Abs(Mathf.DeltaAngle(actor.Yaw,actor.DesiredYaw))>.01f)return false;
                var delta=actor.Goal-actor.Position;
                var forward=actor.CurrentBox.Forward;
                if(delta.sqrMagnitude>1e-6f&&Vector2.Dot(delta.normalized,forward)<.999999f)return false;
                return actor.Path.All(p=>(p.Position-actor.Goal).sqrMagnitude<1e-8f&&Mathf.Abs(Mathf.DeltaAngle(p.Yaw,actor.DesiredYaw))<.01f);
            }
            if(!Straight(a)||!Straight(b))return false;
            Box Envelope(Agent actor)
            {
                var middle=(actor.Position+actor.Goal)*.5f;
                var box=actor.At(middle,actor.Yaw,0);var translation=(actor.Goal-actor.Position)*.5f;
                float radius=new Vector2(actor.Body.extents.x,actor.Body.extents.z).magnitude+new Vector2(actor.Body.center.x,actor.Body.center.z).magnitude;
                float arc=radius*Mathf.Abs(Mathf.DeltaAngle(actor.Yaw,actor.DesiredYaw))*Mathf.Deg2Rad;
                box.Half+=new Vector2(Mathf.Abs(Vector2.Dot(translation,box.Right)),Mathf.Abs(Vector2.Dot(translation,box.Forward)))+Vector2.one*arc;
                box.Bottom=-100;box.Top=300;return box;
            }
            return !Envelope(a).Overlaps(Envelope(b),.08f);
        }
        private bool JunctionRoom(Agent a,Vector2 next,float yaw)
        {
            if(!ProfileNavigation){return JunctionRoomUnprofiled(a,next,yaw);}
            long started=NavStamp();try{return JunctionRoomUnprofiled(a,next,yaw);}finally{NavMeasure("Move.junction",started);}
        }
        private bool JunctionRoomUnprofiled(Agent a,Vector2 next,float yaw)
        {
            if(!a.PinnedRoute||a.RoadYield)return true;
            var proposed=a.At(next,yaw,Height(next));List<Vector2> enter=null;
            foreach(var position in junctions)
            {
                var area=Junction(position);
                if(!proposed.Overlaps(area)||a.CurrentBox.Overlaps(area))continue;
                if(junctionOwners.TryGetValue(position,out long owner)&&owner!=a.Id)
                {
                    if(!agents.TryGetValue(owner,out var leading)||!CompatibleLanes(a,next,yaw,leading))return false;
                    if(ordered.Any(b=>b!=a&&!b.Person&&!b.Fresh&&!SettledRoadPose(b)&&b.CurrentBox.Overlaps(area)&&!CompatibleLanes(a,next,yaw,b)))return false;
                    continue;
                }
                if(ordered.Any(b=>b!=a&&!b.Person&&!b.Fresh&&!SettledRoadPose(b)&&b.CurrentBox.Overlaps(area)&&!CompatibleLanes(a,next,yaw,b)))return false;
                if(enter==null)enter=new List<Vector2>();enter.Add(position);
            }
            if(enter!=null)foreach(var position in enter)junctionOwners[position]=a.Id;
            return true;
        }
        private void RequestPassage(Agent a){TryRequestPassage(a);}
        private bool TryRequestPassage(Agent a,Vector2? targetOverride=null)
        {
            if(!ProfileNavigation)return RequestPassageUnprofiled(a,targetOverride);
            long started=NavStamp();try{return RequestPassageUnprofiled(a,targetOverride);}finally{NavMeasure("Move.courtesy.walk",started);}
        }
        private bool RequestPassageUnprofiled(Agent a,Vector2? targetOverride)
        {
            if(a.Waiting<.8f)return false;
            // A failed request can examine every nearby assembly slot. A dense
            // crowd needs a bounded retry rate, rather than repeating that same
            // search every visual substep. Movement still sweeps every substep.
            if((ContinuousActorReservations||a.CoherentWalk)&&!targetOverride.HasValue){if(a.PassageRetry>0)return false;a.PassageRetry=ContinuousActorReservations?.25f:.5f;}
            var target=targetOverride??(a.Path.Count>0?a.Path[0].Position:a.Goal);var direction=target-a.Position;if(direction.sqrMagnitude<.1f)return false;direction.Normalize();var side=new Vector2(-direction.y,direction.x);
            var passageEnd=a.Position+direction*Mathf.Min(8,Vector2.Distance(a.Position,target));
            foreach(var b in ordered)
            {
                if(b==a||!b.Person)continue;
                // A blocked on-map walker can also clear a vehicle's verified
                // reverse. Keep its walking flag and original logical target.
                bool walkingConflict=(ContinuousActorReservations||a.CoherentWalk&&b.CoherentWalk)&&a.Person&&!InCompactQueue(a)&&!InCompactQueue(b)&&b.Waiting>.8f||
                    ContinuousActorReservations&&(a.PinnedRoute||a.Machine)&&!a.Person&&b.CoherentWalk&&!b.CompactQueue&&((b.TrackWalking&&!b.Standing)||(b.Standing&&(b.Position-b.Goal).sqrMagnitude>.01f))&&b.Waiting>.8f;
                // A completed visual path sample can still be marked walking
                // in Core, especially after its last snapshot. It can yield
                // like an arrived body without changing that logical flag.
                bool snapshotArrival=ContinuousActorReservations&&!b.Standing&&!b.Moving&&b.Search==null&&b.Path.Count==0&&(b.Position-b.Goal).sqrMagnitude<.008f;
                if((!b.Standing&&!walkingConflict&&!snapshotArrival)||b.YieldTime>0||!walkingConflict&&(b.Position-b.Goal).sqrMagnitude>.01f||(b.Position-a.Position).sqrMagnitude>64)continue;
                if(ContinuousActorReservations)
                {
                    bool blocksPassage=a.Person?!PedestrianLineQuery(a,a.Position,passageEnd,false,b.CollisionBox):BlocksPinnedIntent(a,b,targetOverride);
                    if(!blocksPassage)continue;
                }
                float along=Vector2.Dot(b.Position-a.Position,direction);float across=Mathf.Abs(Vector2.Dot(b.Position-a.Position,side));
                // A neighbour behind the desired leg can block the only exit
                // from a grove. Try both members of a stuck walking pair; the
                // first feasible sidestep gets the existing timed right of way.
                // A yielded vehicle cannot leave its shoulder until its return
                // pose is free. The endpoint occupant is a genuine blocker even
                // if the direct old-heading segment crosses a building corner;
                // the vehicle plans and sweeps its return after that pose clears.
                bool returnOccupant=ContinuousActorReservations&&a.PinnedRoute&&!a.Person&&a.RoadYield&&!a.ManualYieldReturn&&
                    target.Equals(a.YieldReturn)&&a.At(target,a.YieldReturnYaw,Height(target)).Overlaps(b.CollisionBox,.1f)&&Clear(a,target,a.YieldReturnYaw,false);
                if(!returnOccupant&&(!walkingConflict&&(along<-.5f||along>Vector2.Distance(a.Position,target)+1)||across>2.3f||
                    !Sweep(a,a.Position,a.Yaw,targetOverride??b.Position,a.Yaw,false)))continue;
                // A free endpoint may be behind a wall or another body. In M2
                // keep enumerating until the complete approach is also clear,
                // rather than discarding the entire side after its first point.
                bool Eligible(Vector2 p)=>(p-b.Position).sqrMagnitude>=2.25f&&Mathf.Abs(Vector2.Dot(p-a.Position,side))>=(a.Person?2:2.5f)&&(p-(walkingConflict?b.Position:b.Raw)).sqrMagnitude<=100;
                Func<Vector2,bool> available=(ContinuousActorReservations||b.CoherentWalk)?Eligible:(Func<Vector2,bool>)null;
                Func<Vector2,bool> reachable=(ContinuousActorReservations||b.CoherentWalk)?(Func<Vector2,bool>)(p=>Sweep(b,b.Position,b.Yaw,p,b.Yaw,true)):null;
                foreach(float sign in new[]{1f,-1f})
                {
                    var point=Free(b,b.Position+side*(sign*4),b.Yaw,!ContinuousActorReservations||b.CompactQueue,true,available,reachable:reachable);
                    if((point-b.Position).sqrMagnitude<2.25f||Mathf.Abs(Vector2.Dot(point-a.Position,side))<(a.Person?2:2.5f)||(point-(walkingConflict?b.Position:b.Raw)).sqrMagnitude>100||!Sweep(b,b.Position,b.Yaw,point,b.Yaw,ContinuousActorReservations||b.CoherentWalk))continue;
                    CommitPassage(a,b,point);return true;
                }
            }
            return false;
        }
        private bool PassageHelperAvailable(Agent a,Agent b,Vector2 target,Vector2 direction,Vector2 side,Vector2 passageEnd,out bool walkingConflict)
        {
            walkingConflict=false;if(b==a||!b.Person)return false;
            walkingConflict=(ContinuousActorReservations||a.CoherentWalk&&b.CoherentWalk)&&a.Person&&!InCompactQueue(a)&&!InCompactQueue(b)&&b.Waiting>.8f||
                ContinuousActorReservations&&(a.PinnedRoute||a.Machine)&&!a.Person&&b.CoherentWalk&&!b.CompactQueue&&((b.TrackWalking&&!b.Standing)||(b.Standing&&(b.Position-b.Goal).sqrMagnitude>.01f))&&b.Waiting>.8f;
            bool snapshotArrival=ContinuousActorReservations&&!b.Standing&&!b.Moving&&b.Search==null&&b.Path.Count==0&&(b.Position-b.Goal).sqrMagnitude<.008f;
            if((!b.Standing&&!walkingConflict&&!snapshotArrival)||b.YieldTime>0||!walkingConflict&&(b.Position-b.Goal).sqrMagnitude>.01f||(b.Position-a.Position).sqrMagnitude>64)return false;
            if(ContinuousActorReservations&&(a.Person?PedestrianLineQuery(a,a.Position,passageEnd,false,b.CollisionBox):!BlocksPinnedIntent(a,b)))return false;
            float along=Vector2.Dot(b.Position-a.Position,direction),across=Mathf.Abs(Vector2.Dot(b.Position-a.Position,side));
            if ((!walkingConflict && (along < -.5f || along > Vector2.Distance(a.Position,target) + 1)) || across > 2.3f)
                return false;
            // A body's corner can obstruct a clear leg while its centre lies
            // behind the adjoining wall. Test the leg the walker will use.
            return (a.Person && a.CoherentWalk && !a.CompactQueue && PedestrianLine(a,a.Position,passageEnd,false)) ||
                Sweep(a,a.Position,a.Yaw,b.Position,a.Yaw,false);
        }
        private bool PassagePointAvailable(Agent a,Agent b,Vector2 p,Vector2 side,bool walkingConflict)
        {
            if((p-b.Position).sqrMagnitude<2.25f||(p-(walkingConflict?b.Position:b.Raw)).sqrMagnitude>100)return false;
            if(Mathf.Abs(Vector2.Dot(p-a.Position,side))>=(a.Person?2:2.5f))return true;
            if(!ContinuousActorReservations||!a.Person||!a.CoherentWalk||a.CompactQueue||b.CompactQueue||
                (a.Path.Count==0&&!a.WalkSearchTarget.HasValue)||!CurrentPassage(a,out _,out _,out _,out var end))return false;
            // A short verified leg may need a neighbour to advance rather than
            // cross the corridor. Its final full body must clear this entire
            // finite passage. The helper's complete live approach is checked
            // independently before committing and on every executed substep.
            return PedestrianLineQuery(a,a.Position,end,false,b.At(p,b.Yaw,Height(p)));
        }
        private bool CurrentPassage(Agent a,out Vector2 target,out Vector2 direction,out Vector2 side,out Vector2 end)
        {
            target=a.Path.Count>0?a.Path[0].Position:ContinuousActorReservations&&a.Person&&a.CoherentWalk&&!a.CompactQueue&&a.Detour&&a.Search!=null&&a.WalkSearchTarget.HasValue?a.WalkSearchTarget.Value:a.Goal;direction=target-a.Position;side=end=default;
            if(direction.sqrMagnitude<.1f)return false;direction.Normalize();side=new Vector2(-direction.y,direction.x);
            end=a.Position+direction*Mathf.Min(8,Vector2.Distance(a.Position,target));return true;
        }
        private void CommitPassage(Agent a,Agent b,Vector2 point)
        {
            if((ContinuousActorReservations||b.CoherentWalk)&&!InCompactQueue(b))
            {b.CourtesyReturnGoal=b.Goal;b.CourtesyReturnRaw=b.Raw;}
            b.Goal=point;goalBinsDirty=true;b.Path.Clear();b.Search=null;b.CourtesySearch=null;b.YieldTime=4;b.Waiting=0;
            a.Waiting=0;a.CourtesySearch=null;
        }
        private IEnumerable<Vector2> CourtesyPoints(long id,Vector2 desired)
        {
            yield return desired;var rings=FreeRingCache.Offsets[(int)(id%7)+6];
            foreach(var points in rings)foreach(var offset in points)yield return desired+offset;
        }
        private void QueuePassage(Agent a)
        {
            if(a.Waiting<.8f||a.CourtesySearch!=null||a.PassageRetry>0||(a.Goal-a.Position).sqrMagnitude<=.01f)return;
            a.PassageRetry=.25f;a.CourtesySearch=SearchCourtesy(a,a.Position);
        }
        private bool CourtesyRequesterActive(Agent a,Vector2 origin)
            =>agents.TryGetValue(a.Id,out var current)&&current==a&&
                (a.Position-origin).sqrMagnitude<=64&&(a.Goal-a.Position).sqrMagnitude>.01f;
        private IEnumerator SearchCourtesy(Agent a,Vector2 origin)
        {
            var helpers=NearbyActors(origin-Vector2.one*8,origin+Vector2.one*8).Where(b=>b.Person&&b!=a).Distinct().OrderBy(b=>b.Id).ToArray();
            var pending=helpers.Select(b=>SearchCourtesyHelper(a,origin,b)).ToList();int cursor=0;
            while(pending.Count>0)
            {
                if(!CourtesyRequesterActive(a,origin))yield break;
                var job=pending[cursor];bool more=job.MoveNext();
                if(a.CourtesySearch==null)yield break;
                if(!more)pending.RemoveAt(cursor);else cursor++;
                if(cursor>=pending.Count)cursor=0;
                // Fairness applies to helpers as well as requesters: a long
                // failed side must not hide another helper's clear first point.
                yield return null;
            }
        }
        private IEnumerator SearchCourtesyHelper(Agent a,Vector2 origin,Agent b)
        {
            if(!CourtesyRequesterActive(a,origin)||!CurrentPassage(a,out var target,out var direction,out var side,out var end))yield break;
            if(!agents.TryGetValue(b.Id,out var current)||current!=b||!PassageHelperAvailable(a,b,target,direction,side,end,out bool walkingConflict))
            {yield break;}
            var helperOrigin=b.Position;bool stopHelper=false;
            foreach(float sign in new[]{1f,-1f})
            {
                var desired=helperOrigin+side*(sign*4);
                if(!GoalSearches.TryGetValue(b.Id,out var stats)){stats=new GoalSearchStats{Id=b.Id};GoalSearches[b.Id]=stats;}stats.Calls++;
                foreach(var point in CourtesyPoints(b.Id,desired))
                {
                    if((point-(walkingConflict?helperOrigin:b.Raw)).sqrMagnitude>100)continue;if(!CourtesyRequesterActive(a,origin))yield break;
                    if(!agents.TryGetValue(b.Id,out current)||current!=b||(b.Position-helperOrigin).sqrMagnitude>.0001f||b.YieldTime>0)
                    {stopHelper=true;break;}
                    long started=NavStamp();stats.Candidates++;bool clear=false;
                    if(!PassagePointAvailable(a,b,point,side,walkingConflict)||!Clear(b,point,b.Yaw,true,b.CompactQueue))stats.ClearRejected++;
                    else if(!PassageReservationFree(b,point,b.Yaw))stats.ReservationRejected++;
                    else if(!Sweep(b,b.Position,b.Yaw,point,b.Yaw,true))stats.ClearRejected++;
                    else clear=true;
                    if(clear)
                    {
                        // Snapshots and other jobs may change intent while this
                        // search yields. Revalidate the current requester/helper
                        // before committing; no cached clearance is executed.
                        if(CurrentPassage(a,out target,out direction,out var currentSide,out end)&&
                            PassageHelperAvailable(a,b,target,direction,currentSide,end,out bool currentConflict)&&
                            PassagePointAvailable(a,b,point,currentSide,currentConflict))
                        {
                            stats.Milliseconds+=(NavStamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                            CommitPassage(a,b,point);yield break;
                        }
                    }
                    stats.Milliseconds+=(NavStamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                    yield return null;
                }
                if(stopHelper)break;
            }
        }
        private void AdvanceCourtesySearches()
        {
            if(!ContinuousActorReservations||ordered.Count==0)return;
            long started=NavStamp();var watch=System.Diagnostics.Stopwatch.StartNew();int idle=0;
            try
            {
                // A separate bounded slice keeps the route planner's existing
                // allowance intact and shares unsuccessful courtesy work fairly.
                while(watch.Elapsed.TotalMilliseconds<4&&CourtesyWorkThisTick<256&&idle<ordered.Count)
                {
                    courtesyCursor=(courtesyCursor+1)%ordered.Count;var a=ordered[courtesyCursor];var job=a.CourtesySearch;
                    if(job==null){idle++;continue;}idle=0;CourtesyWorkThisTick++;
                    if(!job.MoveNext()&&a.CourtesySearch==job){a.CourtesySearch=null;a.PassageRetry=Mathf.Max(a.PassageRetry,.25f);}
                }
            }
            finally{if(ProfileNavigation)NavMeasure("Move.courtesy.work",started);}
        }
        private bool BlocksPinnedIntent(Agent a,Agent b,Vector2? targetOverride=null)
        {
            var target=targetOverride??(a.Path.Count>0?a.Path[0].Position:a.Goal);
            float finalYaw=targetOverride.HasValue?a.Yaw:a.RoadYield?a.YieldReturnYaw:a.Path.Count>0?a.Path[0].Yaw:a.DesiredYaw;
            if(a.At(target,finalYaw,Height(target)).Overlaps(b.CurrentBox,.1f))return true;
            var delta=target-a.Position;var next=a.Position+Vector2.ClampMagnitude(delta,.3f);
            float desired=delta.sqrMagnitude<.0004f?finalYaw:Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
            if(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired+180))<Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired)))desired+=180;
            float yaw=Mathf.MoveTowardsAngle(a.Yaw,desired,3),angle=Mathf.DeltaAngle(a.Yaw,yaw);
            var middle=(a.Position+next)*.5f;var box=a.At(middle,a.Yaw+angle*.5f,Height(middle));
            var translation=(next-a.Position)*.5f;
            float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
            box.Half+=new Vector2(Mathf.Abs(Vector2.Dot(translation,box.Right)),Mathf.Abs(Vector2.Dot(translation,box.Forward)))+Vector2.one*(radius*Mathf.Abs(angle)*Mathf.Deg2Rad*.5f);
            return box.Overlaps(b.CurrentBox,.1f);
        }
        private void RequestRoadYield(Agent a,float radius=8)
        {
            if(!ProfileNavigation){RequestRoadYieldUnprofiled(a,radius);return;}
            long started=NavStamp();try{RequestRoadYieldUnprofiled(a,radius);}finally{NavMeasure("Move.courtesy.road",started);}
        }
        private void RequestRoadYieldUnprofiled(Agent a,float radius=8)
        {
            // A terminal tick may stop a completed truck across another body's
            // unfinished turn. Pull it aside through a clear lane approach,
            // then restore its exact final pose after the other queues pass.
            // A held admission can also make room while Core is running.
            // Returning bodies request that room after backing away first.
            // This is presentation only, never a rail/Core policy.
            if(!a.PinnedRoute||a.Waiting<1||!AllowTerminalRoadYield&&(!ContinuousActorReservations||!ordered.Any(b=>b.AdmissionHold)))return;
            foreach(var b in ordered)
            {
                if(a==terminalApproachRequester&&terminalApproachBlocker!=0&&b.Id!=terminalApproachBlocker)continue;
                bool heldBlocker=ContinuousActorReservations&&b.AdmissionHold&&BlocksPinnedIntent(a,b);
                if(b==a||b.ManualYieldReturn||b.RoadYield&&b.ShortRoadYield||b.DesignatedBay||!(AllowTerminalRoadYield&&b.TerminalStop||ContinuousActorReservations&&b.AdmissionHold)||!(ContinuousActorReservations?PositionedLaneStop(b)||SettledRoadPose(b):SettledRoadPose(b))||(b.Position-a.Position).sqrMagnitude>radius*radius||RoadDistance(b.Position)>1.5f&&!heldBlocker)continue;
                if(ContinuousActorReservations&&b.AdmissionHold&&!heldBlocker)continue;
                // A finished body in a disjoint lane need not leave its goal
                // merely because another queue is waiting nearby. Only the
                // current full endpoint or swept intent can request this room.
                // Keep legacy terminal courtesy and every physical sweep intact.
                if(ContinuousActorReservations&&a!=terminalApproachRequester&&!heldBlocker&&!BlocksPinnedIntent(a,b))continue;
                var direction=b.CurrentBox.Forward;var side=new Vector2(direction.y,-direction.x);
                foreach(float length in ContinuousActorReservations?new[]{0f,2f,4f,6f,8f,12f,-4f,-6f,-8f,-12f}:new[]{0f,2f,4f,6f,8f,12f})
                foreach(float shoulder in new[]{4f,-4f,6f,-6f,0f})
                {
                    var point=b.Position+direction*length+side*shoulder;bool onRoad=true;
                    if((point-b.Position).sqrMagnitude<12.25f)continue;
                    if(!heldBlocker)for(float distance=0;distance<=Mathf.Abs(length);distance+=1)if(RoadDistance(b.Position+direction*(distance*Mathf.Sign(length)))>1.5f){onRoad=false;break;}
                    float heading=Mathf.Atan2((point-b.Position).x,(point-b.Position).y)*Mathf.Rad2Deg;
                    if(ContinuousActorReservations&&Mathf.Abs(Mathf.DeltaAngle(b.Yaw,heading+180))<Mathf.Abs(Mathf.DeltaAngle(b.Yaw,heading)))heading+=180;
                    if(!onRoad||shoulder!=0&&RoadDistance(point)<4||!Sweep(b,b.Position,b.Yaw,point,heading,true)||!Sweep(b,point,heading,point,b.Yaw,true))continue;
                    if(ContinuousActorReservations)
                    {
                        var final=b.At(point,b.Yaw,Height(point));
                        if(ordered.Any(other=>other!=b&&other.PinnedRoute&&!other.Person&&final.Overlaps(other.At(other.Raw,other.RoadYield?other.YieldReturnYaw:other.DesiredYaw,Height(other.Raw)),.14f)))continue;
                    }
                    // A first straight move can create the room for a later
                    // shoulder turn. Keep the original final pose through every
                    // such leg, rather than trapping a follower at the new stop.
                    if(!b.RoadYield){b.YieldOrigin=b.Position;b.YieldReturn=b.Raw;b.YieldReturnYaw=b.DesiredYaw;}
                    b.YieldSpotYaw=b.Yaw;b.YieldSpot=b.Goal=point;b.DesiredYaw=b.YieldSpotYaw;goalBinsDirty=true;b.RoadYield=true;if(ContinuousActorReservations)b.Standing=false;b.Path.Clear();b.Search=null;b.Waiting=0;a.Waiting=0;return;
                }
            }
        }
        // Plan a straight queue's reverse from rear to front. These planned
        // endpoints never replace live boxes; execution retains every sweep.
        // Eight metres bound the total borrowed reverse, including an already
        // settled ordinary retreat. Every actual step retains its full sweep.
        private const float MaximumBorrowedReverse=8f;
        private bool TryQueueRetreat(Agent root,Vector2 target)=>TryQueueRetreatPlan(root,target,null);
        private bool TryQueueRetreatPlan(Agent root,Vector2 target,Agent beneficiary)
        {
            bool starting=beneficiary!=null;
            if(!ContinuousActorReservations||root.ManualYieldReturn||
                (starting?root.RoadYield||!root.PinnedRoute||root.Person||root.Machine||root.DesignatedBay||beneficiary==root||beneficiary.Person||!beneficiary.PinnedRoute:
                    !root.RoadYield||!root.ShortRoadYield||Mathf.Abs(Mathf.DeltaAngle(root.Yaw,root.YieldSpotYaw))>.5f))return false;
            var points=new Dictionary<Agent,Vector2>();var parents=new Dictionary<Agent,Agent>();
            var visiting=new HashSet<Agent>();var plan=new List<Agent>();
            float length=Vector2.Distance(root.Position,target);if(length<=0||length>.501f)return false;
            bool Add(Agent a,Vector2 point,Agent parent)
            {
                if(visiting.Count+plan.Count>=16||!visiting.Add(a)||!Sweep(a,a.Position,a.Yaw,point,a.Yaw,false))return false;
                if(a.RoadYield&&(point-a.YieldOrigin).sqrMagnitude>MaximumBorrowedReverse*MaximumBorrowedReverse+.01f)return false;
                var halfTranslation=(point-a.Position)*.5f;var envelope=a.At((point+a.Position)*.5f,a.Yaw,0);
                envelope.Half+=new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,envelope.Right)),Mathf.Abs(Vector2.Dot(halfTranslation,envelope.Forward)));
                envelope.Bottom=-100;envelope.Top=300;var extent=Extent(envelope)+Vector2.one*.1f;
                foreach(var b in NearbyActors(envelope.Center-extent,envelope.Center+extent).Distinct().ToArray())
                {
                    if(b==a||b.Fresh||!envelope.Overlaps(b.CollisionBox,.08f))continue;
                    if(!points.TryGetValue(b,out var future))
                    {
                        var offset=b.Position-a.Position;
                        if(visiting.Contains(b)||b.Person||b.Machine||!b.PinnedRoute||b.DesignatedBay||b.ManualYieldReturn||b.Moving||
                            !b.Standing&&b.Waiting<2&&!b.RoadYield||b.RoadYield&&((b.Position-b.YieldSpot).sqrMagnitude>.04f||Mathf.Abs(Mathf.DeltaAngle(b.Yaw,b.YieldSpotYaw))>.5f)||
                            Mathf.Abs(Mathf.DeltaAngle(a.Yaw,b.Yaw))>.1f||Vector2.Dot(offset,-a.CurrentBox.Forward)<=0||
                            offset.sqrMagnitude>64||Mathf.Abs(Vector2.Dot(offset,a.CurrentBox.Right))>.1f)return false;
                        future=b.Position-b.CurrentBox.Forward*length;if(!Add(b,future,a))return false;
                    }
                    var final=b.At(future,b.Yaw,Height(future));final.Bottom=-100;final.Top=300;
                    if(envelope.Overlaps(final,.08f))return false;
                }
                points.Add(a,point);parents.Add(a,parent);plan.Add(a);visiting.Remove(a);return true;
            }
            if(!Add(root,target,beneficiary)||plan.Count<2)return false;
            Agent NextBorrower(Agent a)
            {
                if(points.ContainsKey(a)&&(!a.RoadYield||!a.ShortRoadYield))return parents[a];
                return a.RoadYield&&a.ShortRoadYield&&!a.ManualYieldReturn&&agents.TryGetValue(a.YieldBlocker,out var b)?b:null;
            }
            foreach(var a in plan)
            {
                var seen=new HashSet<Agent>();var b=a;
                while(b!=null){if(!seen.Add(b))return false;b=NextBorrower(b);}
            }
            foreach(var a in plan)
            {
                if(!a.RoadYield)
                {
                    a.YieldOrigin=a.Position;a.YieldReturn=a.Raw;a.YieldReturnYaw=a.DesiredYaw;
                }
                // An ordinary stop lending new room acquires this chain's
                // beneficiary; keep its original raw return pose and heading.
                if(!a.RoadYield||!a.ShortRoadYield){a.YieldBlocker=parents[a].Id;a.YieldBlockerOrigin=parents[a].Position;}
                a.RoadYield=a.ShortRoadYield=true;a.YieldSpot=a.Goal=points[a];a.YieldSpotYaw=a.DesiredYaw=a.Yaw;
                a.Standing=false;a.Path.Clear();a.Search=null;a.Detour=false;a.Blocked=a.Waiting=0;a.BackoffPlans++;
            }
            goalBinsDirty=true;return true;
        }
        private bool ShortYieldPromiseActive(Agent a)=>agents.TryGetValue(a.YieldBlocker,out var b)&&
            (ContinuousActorReservations&&b.RoadYield&&b.ShortRoadYield&&!b.ManualYieldReturn||!SettledRoadPose(b))&&(b.Position-a.YieldBlockerOrigin).sqrMagnitude<16&&!CanReleaseShortYieldForGoal(a,b);

        private void BackoffBlockedRoad(float dt)
        {
            if(!ProfileNavigation){BackoffBlockedRoadUnprofiled(dt);return;}
            long started=NavStamp();try{BackoffBlockedRoadUnprofiled(dt);}finally{NavMeasure("Move.backoff",started);}
        }
        private void BackoffBlockedRoadUnprofiled(float dt)
        {
            if(!ContinuousActorReservations)return;roadBackoffDelay-=dt;if(roadBackoffDelay>0)return;roadBackoffDelay=.5f;
            // A short retreat can free the front bumper but leave the lead's
            // rear corner blocked. Extend that same manoeuvre while the lead
            // is still waiting, retaining its original return pose and blocker.
            foreach(var a in ordered.Where(a=>a.RoadYield&&a.ShortRoadYield&&!a.ManualYieldReturn&&(a.Position-a.YieldSpot).sqrMagnitude<.04f))
            {
                if(!agents.TryGetValue(a.YieldBlocker,out var blocker)||blocker.Waiting<2||
                    Mathf.Abs(Mathf.DeltaAngle(blocker.Yaw,blocker.DesiredYaw))<5&&!(blocker.Machine&&!blocker.PinnedRoute&&BlocksPinnedIntent(blocker,a))||
                    (blocker.Position-a.YieldBlockerOrigin).sqrMagnitude>=16)continue;
                var point=a.YieldSpot-a.CurrentBox.Forward*.5f;
                if((point-a.YieldOrigin).sqrMagnitude>MaximumBorrowedReverse*MaximumBorrowedReverse+.01f)continue;
                if(!Sweep(a,a.Position,a.Yaw,point,a.Yaw,true)){if(TryQueueRetreat(a,point))return;continue;}
                a.YieldSpot=a.Goal=point;a.Standing=false;a.Path.Clear();a.Search=null;a.Detour=false;a.Blocked=a.Waiting=0;a.BackoffPlans++;goalBinsDirty=true;return;
            }
            foreach(var a in ordered.Where(a=>a.PinnedRoute&&!a.Person&&!a.Machine&&!a.DesignatedBay&&!a.ManualYieldReturn&&!(a.RoadYield&&a.ShortRoadYield)&&(a.Search==null&&!(a.Detour&&a.Path.Count>0)||a.Waiting>8)&&
                (a.RoadYield?((a.Position-a.YieldSpot).sqrMagnitude<.04f||a.Waiting>2)&&RoadDistance(a.Position)<3.5f:a.Waiting>2)&&(RoadDistance(a.Position)<5||a.BackoffPlans>0))
                .OrderBy(a=>a.BackoffTurn).ThenByDescending(a=>!a.RoadYield&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<5).ThenByDescending(a=>a.RoadYield).ThenByDescending(a=>Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>5).ThenByDescending(a=>a.Waiting).ThenBy(a=>a.Id))
            {
                a.BackoffVisits++;a.BackoffTurn=++backoffTurn;
                var delta=a.Goal-a.Position;bool turning=delta.sqrMagnitude<.04f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>.5f;
                float desired=turning?a.DesiredYaw:Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
                if(!turning&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired+180))<Mathf.Abs(Mathf.DeltaAngle(a.Yaw,desired)))desired+=180;
                float yaw=Mathf.MoveTowardsAngle(a.Yaw,desired,3);
                var local=turning?a.Position:a.Position+delta.normalized*Mathf.Min(.3f,delta.magnitude);
                // An uncommitted pose search may refuse this locally clear
                // fraction until its complete turn is known. Such a fraction
                // cannot justify suppressing the physical fallback as well.
                if(!a.RoadYield&&a.Search==null&&a.Path.Count==0&&Sweep(a,a.Position,a.Yaw,local,yaw,true)&&QueueRoom(a,local,yaw)&&JunctionRoom(a,local,yaw)){a.BackoffLocalSkips++;continue;}
                var forward=a.CurrentBox.Forward;var side=a.CurrentBox.Right;
                if(!a.RoadYield&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<5)
                {
                    // A restored four-metre queue may already occupy the turn's
                    // braking room. A one-metre reverse can free its rear corner
                    // even when a full vehicle-length retreat has no room.
                    var turningLead=ordered.Where(b=>b!=a&&b.PinnedRoute&&!b.Fresh&&Mathf.Abs(Mathf.DeltaAngle(b.Yaw,b.DesiredYaw))>5&&
                        (b.Position-a.Position).sqrMagnitude<64&&Vector2.Dot(b.Position-a.Position,forward)>0).OrderBy(b=>(b.Position-a.Position).sqrMagnitude).ThenBy(b=>b.Id).FirstOrDefault();
                    // A full straight queue cannot open turning room when only
                    // followers within eight metres of the turn may retreat.
                    // The rear can lend one verified gap to its waiting leader;
                    // the same existing short-yield promise propagates forward.
                    if(turningLead==null)
                        turningLead=ordered.Where(b=>b!=a&&b.PinnedRoute&&!b.Person&&!b.Machine&&!b.Fresh&&!b.RoadYield&&!b.AdmissionHold&&!b.Moving&&b.Waiting>8&&
                            Mathf.Abs(Mathf.DeltaAngle(a.Yaw,b.Yaw))<5&&(b.Position-a.Position).sqrMagnitude<64&&Vector2.Dot(b.Position-a.Position,forward)>0&&
                            Mathf.Abs(Vector2.Dot(b.Position-a.Position,side))<1.5f&&Vector2.Dot(b.Goal-b.Position,forward)>0)
                            .OrderBy(b=>(b.Position-a.Position).sqrMagnitude).ThenBy(b=>b.Id).FirstOrDefault();
                    // A stopped free construction machine can physically block
                    // the same straight road queue. Lend the existing verified
                    // reverse before asking that machine to plan around the car.
                    if(turningLead==null)
                        turningLead=ordered.Where(b=>b!=a&&b.Machine&&!b.PinnedRoute&&!b.DesignatedBay&&!b.Fresh&&!b.Moving&&b.Waiting>2&&
                            (b.Position-a.Position).sqrMagnitude<64&&BlocksPinnedIntent(a,b))
                            .OrderBy(b=>(b.Position-a.Position).sqrMagnitude).ThenBy(b=>b.Id).FirstOrDefault();
                    // Establish the first promise even when the packed rear
                    // queue has no initial free reverse. Commit only a complete
                    // rear-to-front plan; physical execution retains every sweep.
                    if(turningLead!=null&&!a.RoadYield)
                    {
                        var first=a.Position-forward*.5f;
                        if(!Sweep(a,a.Position,a.Yaw,first,a.Yaw,true)&&TryQueueRetreatPlan(a,first,turningLead))return;
                    }
                    if(turningLead!=null)foreach(float length in new[]{1f,2f,3f})
                    {
                        var point=a.Position-forward*length;if(!Sweep(a,a.Position,a.Yaw,point,a.Yaw,true))continue;
                        a.YieldOrigin=a.Position;a.YieldReturn=a.Raw;a.YieldReturnYaw=a.DesiredYaw;a.YieldSpot=point;a.YieldSpotYaw=a.Yaw;
                        a.ShortRoadYield=true;a.YieldBlocker=turningLead.Id;a.YieldBlockerOrigin=turningLead.Position;
                        a.RoadYield=true;a.Goal=point;a.DesiredYaw=a.Yaw;a.Standing=false;a.Path.Clear();a.Search=null;a.Blocked=a.Waiting=0;a.BackoffPlans++;goalBinsDirty=true;return;
                    }
                }
                // Retreated opposing noses can still occupy each other's
                // destinations. A clear pose along the desired road direction
                // can free that destination before either body resumes its queue.
                if(!a.RoadYield&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>5)
                {
                    var axis=new Vector2(Mathf.Sin(a.DesiredYaw*Mathf.Deg2Rad),Mathf.Cos(a.DesiredYaw*Mathf.Deg2Rad));
                    foreach(float sign in new[]{1f,-1f})foreach(float length in new[]{4f,3f,2f,1.5f,1f})
                    {
                        var point=a.Position+axis*(sign*length);var final=a.At(point,a.DesiredYaw,Height(point));
                        if(ordered.Any(other=>other!=a&&other.PinnedRoute&&!other.Person&&final.Overlaps(other.At(other.Raw,other.RoadYield?other.YieldReturnYaw:other.DesiredYaw,Height(other.Raw)),.14f)))continue;
                        if(!Sweep(a,a.Position,a.Yaw,point,a.DesiredYaw,true))continue;
                        a.Path.Clear();a.Search=null;a.Path.Add(new Waypoint{Position=point,Yaw=a.DesiredYaw});
                        a.Planned=a.Raw;a.Detour=true;a.Replan=.6f;a.Blocked=a.Waiting=0;a.BackoffPlans++;return;
                    }
                }
                // A restored crossing can leave both turning noses blocked,
                // with less than four metres behind either body. Use a verified
                // reverse waypoint before retrying the same queued destination.
                // It is a path detour, so the destination and its heading remain
                // pending and no mutual wait for a completed manoeuvre is added.
                if(!a.RoadYield&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>5)
                foreach(float length in new[]{2.5f,2f,1.5f,1f,.5f})
                {
                    var point=a.Position-forward*length;
                    if(!Sweep(a,a.Position,a.Yaw,point,a.Yaw,false))continue;
                    // A waiting walker may block this reverse while the forward
                    // target remains occupied. Ask for this exact manoeuvre.
                    // The static path can wait for the committed sidestep;
                    // execution still checks every dynamic body sweep.
                    if(!Sweep(a,a.Position,a.Yaw,point,a.Yaw,true)&&!TryRequestPassage(a,point))continue;
                    a.Path.Clear();a.Search=null;a.Path.Add(new Waypoint{Position=point,Yaw=a.Yaw});
                    a.Planned=a.Raw;a.Detour=true;a.Replan=.6f;a.Blocked=a.Waiting=0;a.BackoffPlans++;return;
                }
                foreach(bool offRoad in new[]{true,false})foreach(float length in new[]{0f,4f,-4f,6f,-6f,8f,-8f})foreach(float shoulder in offRoad?new[]{4f,-4f,6f,-6f}:new[]{0f})
                {
                    var point=a.Position+forward*length+side*shoulder;
                    if((point-a.Position).sqrMagnitude<12.25f||offRoad&&RoadDistance(point)<3.5f)continue;
                    float heading=Mathf.Atan2((point-a.Position).x,(point-a.Position).y)*Mathf.Rad2Deg;
                    if(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,heading+180))<Mathf.Abs(Mathf.DeltaAngle(a.Yaw,heading)))heading+=180;
                    if(!Sweep(a,a.Position,a.Yaw,point,heading,true))continue;
                    var final=a.At(point,heading,Height(point));
                    if(offRoad&&ordered.Any(b=>b!=a&&b.PinnedRoute&&!b.Person&&final.Overlaps(b.At(b.Raw,b.RoadYield?b.YieldReturnYaw:b.DesiredYaw,Height(b.Raw)),.14f)))continue;
                    if(!a.RoadYield){a.YieldOrigin=a.Position;a.YieldReturn=a.Raw;a.YieldReturnYaw=a.DesiredYaw;}a.ShortRoadYield=false;a.YieldSpot=point;a.YieldSpotYaw=heading;
                    a.RoadYield=true;a.Goal=point;a.DesiredYaw=heading;a.Standing=false;a.Path.Clear();a.Search=null;a.Blocked=a.Waiting=0;a.BackoffPlans++;goalBinsDirty=true;return;
                }
            }
        }
        private bool TurnFreight(Agent a,float heading,float step)
        {
            for(int attempt=0;attempt<8;attempt++,step*=.5f)
            {
                float angle=Mathf.MoveTowardsAngle(a.Yaw,heading,step);
                if(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,angle))<.001f)return true;
                if(!Sweep(a,a.Position,a.Yaw,a.Position,angle,true)||!JunctionRoom(a,a.Position,angle))continue;
                a.Yaw=angle;Apply(a);return true;
            }
            return false;
        }
        private void RequestTurnRoom(Agent a,float heading)
        {
            if(a.Waiting<.4f)return;
            float angle=Mathf.MoveTowardsAngle(a.Yaw,heading,3);
            float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
            var turn=a.At(a.Position,Mathf.LerpAngle(a.Yaw,angle,.5f),Height(a.Position));turn.Half+=Vector2.one*(radius*Mathf.Abs(Mathf.DeltaAngle(a.Yaw,angle))*Mathf.Deg2Rad*.5f);
            foreach(var b in ordered.Where(b=>b!=a&&b.Person&&b.Standing&&b.YieldTime<=0&&turn.Overlaps(b.CurrentBox,.08f)))
            {
                var away=b.Position-a.Position;if(away.sqrMagnitude<.01f)away=Vector2.right;away.Normalize();
                var point=Free(b,b.Position+away*3,b.Yaw,true,true);
                if((point-b.Position).sqrMagnitude<2.25f||!Sweep(b,b.Position,b.Yaw,point,b.Yaw,false))continue;
                b.Goal=point;goalBinsDirty=true;b.Path.Clear();b.Search=null;b.YieldTime=4;b.Waiting=0;a.Waiting=0;return;
            }
        }
        private bool CanReleaseShortYieldForGoal(Agent owner,Agent beneficiary)
        {
            if(!ContinuousActorReservations||beneficiary.Person||!beneficiary.PinnedRoute||beneficiary.RoadYield||beneficiary.ManualYieldReturn||beneficiary.Waiting<8)return false;
            var destination=beneficiary.At(beneficiary.Goal,beneficiary.DesiredYaw,Height(beneficiary.Goal));
            if(!owner.CurrentBox.Overlaps(destination,.08f))return false;
            var point=ResolvePinnedPoint(owner,owner.YieldReturn,owner.YieldReturnYaw);
            if(owner.At(point,owner.YieldReturnYaw,Height(point)).Overlaps(destination,.08f))return false;
            // The retreat itself can occupy the waiting beneficiary's target.
            // Restore a disjoint original pose only through the full live sweep.
            return Clear(owner,point,owner.YieldReturnYaw,true)&&Sweep(owner,owner.Position,owner.Yaw,point,owner.YieldReturnYaw,true);
        }
        public void Tick(float dt,bool paused,int speed)
        {
            CourtesyWorkThisTick=0;if(paused)return;phaseHeights.Clear();dt=Mathf.Min(dt,.05f);float clock=Mathf.Max(1,speed);goalBinsDirty=true;
            if(ContinuousActorReservations)foreach(var a in ordered){a.StepOrigin=a.Position;a.StepYaw=a.Yaw;a.StepReserved=false;IndexAgent(a);}reservingMovement=ContinuousActorReservations;
            foreach(var a in ordered.Where(a=>a.RoadYield&&!a.ManualYieldReturn))
            {
                // Reaching the shoulder point does not complete its pose. Let
                // the body finish turning there before releasing the yielding
                // state, so following traffic can use the cleared lane.
                if((a.Position-a.YieldSpot).sqrMagnitude>.04f||ContinuousActorReservations&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.YieldSpotYaw))>.5f)
                {
                    // Another body can occupy a temporary retreat before it is
                    // reached. Once the short promise is fulfilled, do not wait
                    // forever for that obsolete retreat; ordinary recovery keeps
                    // the original return pose and validates every physical move.
                    if(ContinuousActorReservations&&a.ShortRoadYield&&a.Waiting>2&&
                        !ShortYieldPromiseActive(a))a.ShortRoadYield=false;
                    continue;
                }
                if(a.ShortRoadYield)
                {if(ShortYieldPromiseActive(a))continue;}
                // A stopped unfinished queue is not an approaching movement.
                // Holding for its future goal can make every yielded truck
                // wait forever. Moving traffic retains priority; returning
                // bodies still validate their destination and complete sweep.
                else if((!ContinuousActorReservations&&RoadDistance(a.YieldSpot)<3.5f)||ordered.Any(b=>b!=a&&b.PinnedRoute&&!b.RoadYield&&!SettledRoadPose(b)&&
                    (!ContinuousActorReservations||b.Moving)&&((b.Position-a.YieldOrigin).sqrMagnitude<256||(b.Goal-a.YieldOrigin).sqrMagnitude<256)))continue;
                var returnPoint=ResolvePinnedPoint(a,a.YieldReturn,a.YieldReturnYaw);
                if(!Clear(a,returnPoint,a.YieldReturnYaw,true))
                {
                    if(ContinuousActorReservations)
                    {
                        // The short loan has already fulfilled its beneficiary
                        // guard above. If its return pose is occupied, retaining
                        // the short-only state would exclude every recovery move.
                        // Preserve the original return pose and let the existing
                        // ordinary shoulder recovery find a clear physical exit.
                        if(a.ShortRoadYield)a.ShortRoadYield=false;
                        var parkedGoal=a.Goal;a.Goal=a.YieldReturn;a.Waiting=Mathf.Max(a.Waiting,1);
                        RequestPassage(a);RequestRoadYield(a,16);a.Goal=parkedGoal;
                    }
                    continue;
                }
                a.RoadYield=a.ShortRoadYield=false;a.Raw=a.YieldReturn;a.Goal=returnPoint;goalBinsDirty=true;a.DesiredYaw=a.YieldReturnYaw;a.Path.Clear();a.Search=null;
                if(!Sweep(a,a.Position,a.Yaw,a.Goal,a.DesiredYaw,true))Plan(a,true);
            }
            foreach(var position in junctionOwners.Keys.ToArray())
                if(!agents.TryGetValue(junctionOwners[position],out var owner)||SettledRoadPose(owner)||!owner.CurrentBox.Overlaps(Junction(position)))junctionOwners.Remove(position);
            foreach(var a in ordered)
            {
                a.Moving=false;if(a.EnvelopeExit)a.EnvelopeExit=ConstrainedPedestrian(a);a.Replan-=dt;a.PassageRetry=Mathf.Max(0,a.PassageRetry-dt);
                if(a.Person&&a.CoherentWalk)
                {
                    float goalDistance=Vector2.Distance(a.Position,a.Raw);
                    if((a.Raw-a.WalkProgressGoal).sqrMagnitude>1)
                    {a.WalkProgressGoal=a.Raw;a.WalkClosest=goalDistance;a.WalkNoProgress=0;a.FullWalkRoute=false;}
                    else if(goalDistance<a.WalkClosest-.5f){a.WalkClosest=goalDistance;a.WalkNoProgress=0;}
                    else a.WalkNoProgress+=dt;
                    // A coarse guide can repeatedly choose a visible local leg
                    // around the same obstacle. After bounded lack of progress,
                    // retain a complete route to the actual destination instead.
                    if(!a.FullWalkRoute&&a.LocalWalkLeg&&a.WalkNoProgress>8&&a.YieldTime<=0)
                    {a.FullWalkRoute=true;a.Path.Clear();a.Search=null;a.Detour=false;a.Replan=0;}
                }
                float previousYield=a.YieldTime;a.YieldTime=Mathf.Max(0,a.YieldTime-dt);
                if((ContinuousActorReservations||a.CoherentWalk)&&a.Person&&!InCompactQueue(a)&&previousYield>0&&a.YieldTime<=0)
                {
                    // Core may already be frozen at its terminal tick. Return
                    // from the sidestep without requiring another snapshot.
                    bool walking=a.TrackWalking&&!a.Standing;
                    var returnGoal=a.CourtesyReturnGoal;
                    a.CourtesyReturnGoal=null;
                    if(returnGoal.HasValue&&a.CourtesyReturnRaw.Equals(a.Raw)&&!a.GoalUnavailable&&
                        Clear(a,returnGoal.Value,a.DesiredYaw,true)&&ReservationFree(a,returnGoal.Value,a.DesiredYaw))
                        a.Goal=returnGoal.Value;
                    else
                        a.Goal=Free(a,a.Raw,a.DesiredYaw,!walking,!walking,avoidActors:!walking,goalRequest:true);
                    a.Path.Clear();a.Search=null;goalBinsDirty=true;
                }
                RequestPinnedEndpointRoom(a,dt);
                RefreshMachineGoal(a,dt);
                var delta=a.Goal-a.Position;
                if(ContinuousActorReservations&&a.GoalUnavailable&&a.Replan<=0)
                {
                    bool walking=a.Person&&a.TrackWalking&&!a.Standing&&!a.CompactQueue;
                    a.Goal=Free(a,a.Raw,a.DesiredYaw,!walking&&(a.Standing&&!a.DesignatedBay||a.Person),!walking&&(a.Standing||a.Person),avoidActors:!walking,goalRequest:true);
                    goalBinsDirty=true;a.Replan=.5f;delta=a.Goal-a.Position;
                }
                RefreshWalkingSearch(a);
                if(delta.sqrMagnitude<(a.PinnedRoute?.0004f:.008f) && (!a.PinnedRoute||a.Path.Count==0))
                {
                    if(a.PinnedRoute)
                    {
                        float heading=a.DesiredYaw;
                        if(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,heading))>.1f)
                        {
                            a.Waiting+=dt;
                            if(!TurnFreight(a,heading,180*dt*clock))
                            {
                                RequestTurnRoom(a,heading);
                                RequestRoadYield(a);
                                // Position alone is not the destination. If the
                                // remaining turn is obstructed, find a continuous
                                // reversing manoeuvre to the same aligned pose.
                                if(a.Waiting>.4f && a.Replan<=0 && !Sweep(a,a.Position,a.Yaw,a.Position,heading,false))
                                {Plan(a,false);a.Replan=.6f;}
                            }
                        }
                        else a.Waiting=0;
                    }
                    if(ContinuousActorReservations&&(!a.PinnedRoute||Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<=.1f))
                    {a.Search=null;a.Path.Clear();}
                    a.Blocked=0;if(!a.PinnedRoute)a.Waiting=0;continue;
                }
                a.Waiting+=dt;if(ContinuousActorReservations)QueuePassage(a);else RequestPassage(a);RequestRoadYield(a);
                if(a.Search!=null && !a.PinnedRoute && (!a.CoherentWalk||a.Replan>0))
                {
                    // Retry throttling must still account for elapsed waiting.
                    if(ContinuousActorReservations&&a.Person&&a.CoherentWalk&&a.Blocked>0)a.Blocked+=dt;
                    continue;
                }
                float yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
                if(!a.Person&&!a.Machine&&delta.sqrMagnitude<64&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw+180))<Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw)))yaw+=180;
                if(a.PinnedRoute&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw))<.01f)yaw=a.Yaw;
                bool nearTurn=a.PinnedRoute&&delta.sqrMagnitude<.0004f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>2;
                var ahead=a.CoherentWalk?WalkAhead(a.Position,a.Goal):a.Goal;
                bool direct=!nearTurn&&Sweep(a,a.Position,a.Yaw,ahead,yaw,false);
                if(a.CoherentWalk&&a.Search!=null)
                {
                    if(!direct||!Sweep(a,a.Position,a.Yaw,a.Position+delta.normalized*Mathf.Min(.15f,delta.magnitude),yaw,true))
                    {
                        if(ContinuousActorReservations&&direct)
                        {
                            // A pending dynamic search must not suppress the
                            // existing occupied-destination waiting fallback.
                            a.Blocked+=dt;
                            if(a.Blocked>.8f)
                            {
                                // Keep a nearby work pose when only its approach is blocked.
                                if(a.CompactQueue||delta.sqrMagnitude>WalkLookahead*WalkLookahead||!Clear(a,a.Goal,a.DesiredYaw,true))
                                {
                                    bool walkingLane=a.TrackWalking&&!a.Standing;
                                    var point=Free(a,a.CompactQueue||walkingLane?a.Raw:a.Raw+new Vector2((a.Id%2==0?1:-1)*2.4f,-2.8f),a.Yaw,!walkingLane,true,goalRequest:true);
                                    if(!a.GoalUnavailable&&(point-a.Goal).sqrMagnitude>.0001f)
                                    {a.Goal=point;goalBinsDirty=true;a.Path.Clear();a.Search=null;a.Detour=false;}
                                }
                                a.Blocked=0;
                            }
                        }
                        a.Replan=.12f;continue;
                    }
                    a.Search=null;a.Path.Clear();a.Detour=false;
                }
                if(a.PinnedRoute && a.Search!=null)
                {
                    float localTurn=Mathf.MoveTowardsAngle(a.Yaw,yaw,180*dt*clock);
                    float localDistance=Mathf.Min(delta.magnitude,a.Speed*clock*dt*Mathf.Clamp(1+delta.magnitude/6,1,2.2f));
                    var localNext=a.Position+delta.normalized*localDistance;
                    bool progress=Sweep(a,a.Position,a.Yaw,localNext,localTurn,true)&&QueueRoom(a,localNext,localTurn) ||
                        Mathf.Abs(Mathf.DeltaAngle(a.Yaw,localTurn))>.05f && Sweep(a,a.Position,a.Yaw,a.Position,localTurn,true);
                    if(!progress&&direct&&delta.sqrMagnitude<4)
                        for(float fraction=.5f;fraction>=.0078125f&&!progress;fraction*=.5f)
                            progress=Sweep(a,a.Position,a.Yaw,Vector2.Lerp(a.Position,localNext,fraction),Mathf.LerpAngle(a.Yaw,localTurn,fraction),true);
                    // Resume a locally clear queue only along a statically valid
                    // segment. Cancelling an obstacle detour at its first clear
                    // step can steer the body into a concave corner.
                    bool poseDirect=ContinuousActorReservations&&direct&&Sweep(a,a.Position,a.Yaw,a.Goal,a.DesiredYaw,true);
                    // A distant moving body may occupy a merged straight leg.
                    // Keep advancing its verified free prefix rather than
                    // reserving the complete corridor. Static bends and pose
                    // turns retain their complete-path requirement.
                    bool straightPrefix=ContinuousActorReservations&&a.Path.Count==0&&direct&&progress&&
                        Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw))<5&&Mathf.Abs(Mathf.DeltaAngle(yaw,a.DesiredYaw))<.5f;
                    if(Vector2.Distance(a.Planned,a.Raw)>1.5f || (ContinuousActorReservations?poseDirect||straightPrefix:direct && (!a.Detour&&progress || Sweep(a,a.Position,a.Yaw,a.Goal,yaw,true))))
                    {
                        a.Search=null;a.Path.Clear();a.Detour=false;
                        if(poseDirect){a.Path.Add(new Waypoint{Position=a.Goal,Yaw=a.DesiredYaw});a.Detour=true;}
                    }
                    else continue;
                }
                // Logical targets advance while a body yields. Never follow an obsolete
                // detour backwards after the target has left its original segment.
                bool obsolete=Vector2.Distance(a.Planned,a.Raw)>1.5f;
                bool keepLeg=a.CoherentWalk||ContinuousActorReservations&&a.Machine&&!a.PinnedRoute&&!a.DesignatedBay;
                // A pedestrian or free machine can finish its verified corner while the
                // logical target advances. Dropping it on every shift can keep
                // restarting the same search without ever rounding the obstacle.
                if(a.Path.Count>0&&obsolete&&(!keepLeg||direct&&Sweep(a,a.Position,a.Yaw,a.Goal,yaw,true)))
                {a.Path.Clear();a.Detour=false;}
                // Keep the verified pedestrian corner as well as pinned poses.
                // A clear local horizon does not replace a complete detour: it
                // can lead straight back into the same grove or concave wall.
                bool requiredPath=a.Path.Count>0&&(keepLeg||ContinuousActorReservations&&a.PinnedRoute);
                if(direct&&a.Detour&&!requiredPath&&Sweep(a,a.Position,a.Yaw,ahead,yaw,true)){a.Path.Clear();a.Detour=false;}
                if(!direct&&(a.Path.Count==0||obsolete&&!keepLeg)&&a.Replan<=0){Plan(a,false);a.Replan=.3f;}
                if(a.Search!=null)continue;
                if(a.Path.Count==0)a.Detour=false;
                if(direct&&!a.Detour&&!requiredPath)a.Path.Clear();
                Vector2 target=a.Path.Count>0?a.Path[0].Position:direct?a.Goal:a.Position;
                if((target-a.Position).sqrMagnitude<.00000001f&&a.Path.Count>0&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.Path[0].Yaw))>.5f)
                {
                    float rotation=a.EnvelopeExit?a.Yaw:Mathf.MoveTowardsAngle(a.Yaw,a.Path[0].Yaw,(a.Person?540:180)*dt*clock);
                    if(Sweep(a,a.Position,a.Yaw,a.Position,rotation,true)&&JunctionRoom(a,a.Position,rotation)){a.Yaw=rotation;a.Blocked=0;Apply(a);}
                    else{a.Blocked+=dt;if(a.Blocked>.25f&&a.Replan<=0&&CanDetour(a)){Plan(a,true);a.Replan=.6f;}}
                    continue;
                }
                if((target-a.Position).sqrMagnitude<.00000001f&&a.Path.Count>0)
                {
                    a.Path.RemoveAt(0);
                    if(keepLeg&&(a.Path.Count==0||obsolete))
                    {a.Path.Clear();a.Detour=false;continue;}
                    target=a.Path.Count>0?a.Path[0].Position:a.Goal;
                }
                delta=target-a.Position;if(delta.sqrMagnitude<.00000001f){a.Blocked+=dt;continue;}
                if(a.Path.Count>0)yaw=a.Path[0].Yaw;
                float turn=Mathf.MoveTowardsAngle(a.Yaw,yaw,(a.Person?540:180)*dt*clock);
                float catchup=Mathf.Clamp(1+Vector2.Distance(a.Position,a.Raw)/6,1,2.2f);float distance=Mathf.Min(delta.magnitude,a.Speed*clock*dt*catchup);var next=a.Position+delta.normalized*distance;
                // Execute the same pose curve that the path validated. A short
                // translation must slow down when its turn needs more time;
                // arriving at the point first can leave no room for that turn.
                if(ContinuousActorReservations&&a.PinnedRoute&&a.Path.Count>0)
                {
                    float angle=Mathf.Abs(Mathf.DeltaAngle(a.Yaw,yaw));
                    float portion=Mathf.Min(distance/delta.magnitude,180*dt*clock/Mathf.Max(.0001f,angle));
                    distance=delta.magnitude*portion;next=a.Position+delta*portion;turn=Mathf.LerpAngle(a.Yaw,yaw,portion);
                }
                // Corners have 1mm of clearance: reach them to sub-millimetre precision
                // before removing a waypoint. A 1cm early turn can cut its obstacle.
                // Follow the same translation/rotation sweep that A* validated. Turning faster
                // than that curve or dropping a waypoint early can cut into a neighbouring body.
                if(a.Path.Count>0)turn=Mathf.LerpAngle(a.Yaw,yaw,distance/delta.magnitude);
                if(a.EnvelopeExit)turn=a.Yaw;
                bool clear=Sweep(a,a.Position,a.Yaw,next,turn,true)&&QueueRoom(a,next,turn)&&JunctionRoom(a,next,turn);
                if(!clear&&a.PinnedRoute&&(a.Goal-a.Position).sqrMagnitude<4)
                {
                    // A diagonal OBB bound can touch a post even when its shorter
                    // substeps fit. Refine execution, preserving every full sweep.
                    for(float fraction=.5f;fraction>=.0078125f;fraction*=.5f)
                    {
                        var refined=Vector2.Lerp(a.Position,next,fraction);float rotation=Mathf.LerpAngle(a.Yaw,turn,fraction);
                        if(!Sweep(a,a.Position,a.Yaw,refined,rotation,true)||!QueueRoom(a,refined,rotation)||!JunctionRoom(a,refined,rotation))continue;
                        next=refined;turn=rotation;clear=true;break;
                    }
                }
                if(!clear&&ContinuousActorReservations&&!a.Person&&direct)
                {
                    // A clear end-to-end curve can distribute steering over
                    // its translation. Turning at the maximum angular speed
                    // immediately can hit the adjacent body even though that
                    // validated curve has room. Execute its shorter prefix.
                    float gradual=Mathf.LerpAngle(a.Yaw,yaw,distance/delta.magnitude);
                    if(Sweep(a,a.Position,a.Yaw,next,gradual,true)&&QueueRoom(a,next,gradual)&&JunctionRoom(a,next,gradual))
                    {turn=gradual;clear=true;}
                }
                if(clear){a.Moving=(a.Position-next).sqrMagnitude>.00001f;if(a.Moving)a.Waiting=0;a.Position=next;a.Yaw=turn;a.Blocked=0;}
                else
                {
                    DeferredMoves++;a.Blocked+=dt;
                    // A blocked translation must not prevent a clear steering correction.
                    if(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,turn))>.01f&&Sweep(a,a.Position,a.Yaw,a.Position,turn,true)){a.Yaw=turn;if(!a.Person)a.Blocked=0;Apply(a);continue;}
                    // Canonical M1 lane samples already describe the traffic
                    // order. A temporary queue must wait for its leading body;
                    // overtaking it creates conflicting off-road manoeuvres.
                    if(a.Blocked>.25f&&a.Replan<=0&&CanDetour(a)){Plan(a,true);a.Replan=.6f;}
                    if(a.Person&&a.Blocked>.8f){bool walkingLane=ContinuousActorReservations&&a.TrackWalking&&!a.Standing;var point=Free(a,a.CompactQueue||walkingLane?a.Raw:a.Raw+new Vector2((a.Id%2==0?1:-1)*2.4f,-2.8f),a.Yaw,!walkingLane,true,goalRequest:ContinuousActorReservations);if(!ContinuousActorReservations||!a.GoalUnavailable)a.Goal=point;goalBinsDirty=true;a.Path.Clear();a.Blocked=0;}
                }
                Apply(a);
            }
            BackoffBlockedRoad(dt);AdvanceSearches(clock);AdvanceCourtesySearches();
            reservingMovement=false;
        }
    }
}
