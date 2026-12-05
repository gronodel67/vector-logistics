using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        private sealed class FreightModelView
        {
            public sealed class RailPose
            {
                public long Tick;
                public Vector3 Cab,Wagon;
                public Quaternion CabHeading,WagonHeading;
                public bool End;
            }
            public sealed class RoadPose
            {
                public Vector3 Position;
                public Quaternion Heading;
                public bool Bay;
                public bool Empty;
                public long Epoch;
                public bool Linear;
                public long Facility;
                public bool Arrival;
                public int BaySlot=-1;
            }
            public GameObject Root;
            public string Variant;
            public Transform Bed, Wagon;
            public MeshRenderer Cargo;
            public Resource? CargoResource;
            public MeshRenderer[] LinkRenderers;
            public MeshFilter[] HighFilters;
            public bool LinkHighlighted;
            public Transform[] Wheels;
            public Vector3 Target, WagonTarget, LastPosition;
            public Quaternion Heading, WagonHeading;
            public bool Unloading, Moving, Road;
            public float Roll;
            public readonly Queue<RailPose> RailPath=new Queue<RailPose>();
            public readonly Queue<RoadPose> RoadPath=new Queue<RoadPose>();
            public bool QueuedBay;
            public long RoadEpoch,LastRoadCargo=-1,LastRoadRoute,CoalescedEmptyLoops;
            public int LastRoadRevision;
            public Vector3 QueuedCab,QueuedWagon;
            public Quaternion QueuedHeading;
            public long RailPathKey;
            public RailPose PendingRailEnd;
            public long QueuedFacility,LeavingFacility,PhysicalFacility,ReleasedDeparture,WaitingFacility,WaitOrder;
            public int PhysicalBay=-1;
            public int YieldFromBay=-1,YieldToBay=-1;
            public bool Held;
            public Vector3 HeldAt;public Quaternion HeldHeading;
        }
        private sealed class StationViewLease { public long Carrier;public bool Arrival,Committed;public Vector3 Direction; }
        private readonly Dictionary<long,StationViewLease> stationViewLeases=new Dictionary<long,StationViewLease>();
        private long stationViewSequence;
        private long activeVisualTrain;
        private struct FreightParkingView { public Vector3 Outward,Side;public float Row; }
        private readonly Dictionary<long,FreightParkingView> freightParking=new Dictionary<long,FreightParkingView>();
        private string freightParkingSignature;

        private FreightArt freightArt;
        private MaterialPropertyBlock freightProperties;
        private GameObject freightRoot, freightPreview;
        private LineRenderer freightPreviewLine;
        private readonly List<LineRenderer> freightFootprintLines=new List<LineRenderer>();
        private readonly Dictionary<long, FreightModelView> freightObjects = new Dictionary<long, FreightModelView>();
        private readonly Dictionary<CellPos, GameObject> sidingObjects = new Dictionary<CellPos, GameObject>();
        private readonly HashSet<CellPos> freightOccupied = new HashSet<CellPos>();
        private readonly HashSet<long> trainRouteLinks = new HashSet<long>();
        private FreightGraph renderFreightGraph;
        private long renderGraphVersion = -1;
        private Dictionary<CellPos,int> renderedDeck = new Dictionary<CellPos,int>();
        private FreightLink[] renderedBridges=Array.Empty<FreightLink>();

        private void EnsureFreightArt()
        {
            if (freightArt != null) return;
            freightProperties=new MaterialPropertyBlock();
            freightArt = new FreightArt(content.WorldShader);
            freightRoot = new GameObject("M1 freight network");
            freightRoot.transform.SetParent(transform, false);
        }

        private FreightModelView FreightObject(long id, string variant, Vector3 colliderSize, Vector3 center)
        {
            if (freightObjects.TryGetValue(id, out var view))
            {
                if (view.Variant == variant) return view;
                ForgetDirectMeshes(view.HighFilters);
                view.Root.SetActive(false);
                Destroy(view.Root);
            }
            var root = new GameObject(variant, typeof(EntityIdentity), typeof(BoxCollider));
            root.transform.SetParent(freightRoot.transform, false);
            root.GetComponent<EntityIdentity>().Id = id;
            var collider = root.GetComponent<BoxCollider>();
            collider.size = colliderSize;
            collider.center = center;
            view = new FreightModelView { Root = root, Variant = variant };
            freightObjects[id] = view;
            return view;
        }

        private readonly Dictionary<long,Building> freightBuildings=new Dictionary<long,Building>();
        private readonly Dictionary<long,(CellPos Access,Vector3 Axis)> stationRoadAxes=new Dictionary<long,(CellPos,Vector3)>();

        private Building FreightBuilding(long id) =>
            freightBuildings.TryGetValue(id,out var building) ? building : state.Buildings.FirstOrDefault(site=>site.Id==id);

        private void PresentFreight(bool snap)
        {
            if (state.Freight == null) return;
            EnsureFreightArt();
            freightBuildings.Clear();
            foreach(var building in state.Buildings)freightBuildings.TryAdd(building.Id,building);
            if (renderGraphVersion != state.GraphVersion)
            {
                renderGraphVersion = state.GraphVersion;
                stationRoadAxes.Clear();
                renderFreightGraph = new FreightGraph(state);
                renderedDeck = FreightSurface.Deck(state);
                renderedBridges=state.Freight.Links.Where(x=>x.Bridge &&
                    (!freightBuildings.TryGetValue(x.Id,out var site)||site.Stage==Stage.Ready)).ToArray();
                nextScenery=0;nextSolidTick=0;
            }
            var visible = new HashSet<long>();
            freightOccupied.Clear();
            trainRouteLinks.Clear();
            foreach (var train in state.Freight.Carriers)
                if (train.Class == FreightClass.Train)
                    for (int i = Math.Max(0, train.PathIndex); i < train.Path.Count; i++)
                        trainRouteLinks.Add(train.Path[i]);
            foreach (var link in state.Freight.Links)
            {
                freightBuildings.TryGetValue(link.Id,out var site);
                if (site?.Stage == Stage.Cancelled) continue;
                visible.Add(link.Id);
                int stage = (int)(site?.Stage ?? Stage.Ready);
                bool rail = link.Mode == TransportMode.Rail;
                int metres = link.Length / 1000;
                string variant = $"Link {stage} {link.Closing} {LowProfile}";
                var model = FreightObject(link.Id, variant, new Vector3(rail ? 2.05f : 4.8f, .56f, metres), new Vector3(0, .12f, 0));
                bool newLink = model.LinkRenderers == null;
                if (newLink)
                {
                    freightArt.Attach(model.Root.transform, "Track and deck", freightArt.Link(metres, link.Bridge, rail, stage, link.Closing, LowProfile));
                    model.LinkRenderers = model.Root.GetComponentsInChildren<MeshRenderer>();
                }
                bool occupied = rail && trainRouteLinks.Contains(link.Id);
                if (newLink || model.LinkHighlighted != occupied)
                {
                    freightProperties.SetColor("_BaseColor", occupied ? new Color(.44f,.93f,.86f) : Color.white);
                    foreach (var renderer in model.LinkRenderers) renderer.SetPropertyBlock(freightProperties);
                    model.LinkHighlighted = occupied;
                }
                var from = Position(link.A);
                var to = Position(link.B);
                model.Root.transform.SetPositionAndRotation((from + to) / 2 + Vector3.up * .045f, Quaternion.LookRotation(to - from));
                int span = CellPos.Distance(link.A, link.B);
                for (int i = 0; i <= span; i++) freightOccupied.Add(new CellPos(link.A.X + i * Math.Sign(link.B.X - link.A.X),
                    link.A.Y + i * Math.Sign(link.B.Y - link.A.Y)));
                if(link.Bridge&&rail)
                    foreach(var bank in new[]{link.A,link.B})
                        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
                        {
                            var cell=new CellPos(bank.X+x,bank.Y+y);
                            if(state.InBounds(cell)&&state.Cells[state.Index(cell)].Surface!=Surface.Water)
                                freightOccupied.Add(cell);
                        }
            }

            foreach (var station in state.Buildings.Where(x => x.Kind == BuildingKind.FreightStation && x.Stage != Stage.Cancelled))
            {
                visible.Add(station.Id);
                freightOccupied.UnionWith(FreightStationLayout.Footprint(station.Origin,station.Rotation));
                freightOccupied.Add(station.RoadEnd);
                var model = FreightObject(station.Id, $"Station {station.Stage} {LowProfile}", new Vector3(3.9f, 3, 3.9f), new Vector3(0, 1.5f, 0));
                if (model.Root.transform.childCount == 0)
                    freightArt.Attach(model.Root.transform, "Transfer hall", freightArt.Station((int)station.Stage, LowProfile,station.Rotation>=4));
                var forward = Position(station.Access) - Position(station.Origin);
                forward.y = 0;
                model.Root.transform.SetPositionAndRotation(Position(station.Origin), Quaternion.LookRotation(forward));
            }

            foreach (var siding in state.Freight.Sidings)
            {
                if (sidingObjects.ContainsKey(siding)) continue;
                var renderer = freightArt.Attach(freightRoot.transform, "Siding marker", freightArt.Mesh("Siding marker", f =>
                {
                    f.Box(FreightArt.Finish.Concrete, 0, .05f, 0, .54f, .18f, .54f);
                    f.Box(FreightArt.Finish.Zinc, 0, .65f, 0, .13f, 1.1f, .13f);
                    f.Box(FreightArt.Finish.Safety, 0, 1.15f, 0, .63f, .28f, .22f);
                }));
                renderer.transform.position = Position(siding) + transform.right * 1.2f;
                sidingObjects.Add(siding, renderer.gameObject);
            }

            RefreshFreightParking();
            if(state.Town!=null)
            {
                // The built yard clears all of its parking places. Logical
                // occupancy can advance ahead of presentation; it must not
                // respawn a rock beneath a still-moving physical carrier.
                foreach(var pair in freightParking)
                {
                    var site=state.Buildings.Single(b=>b.Id==pair.Key);var parking=pair.Value;
                    for(int bay=0;bay<FreightRules.RoadBays;bay++)
                    {
                        var point=Position(site.Access)+parking.Side*(5f+bay*2.25f)+parking.Outward*parking.Row;
                        var cell=CellAt(point);
                        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)freightOccupied.Add(new CellPos(cell.X+x,cell.Y+y));
                    }
                }
            }
            foreach (var carrier in state.Freight.Carriers.Where(x => x.Arrived))
            {
                visible.Add(carrier.Id);
                PresentFreightCarrier(carrier, snap);
            }
            foreach (var id in freightObjects.Keys.Where(x => !visible.Contains(x)).ToArray())
            {
                ForgetDirectMeshes(freightObjects[id].HighFilters);
                freightObjects[id].Root.SetActive(false);
                Destroy(freightObjects[id].Root);
                freightObjects.Remove(id);
            }
            railModels.Clear();
            foreach(var pair in freightObjects)
                if(!pair.Value.Road&&pair.Value.Wheels!=null)railModels.Add(pair);
        }

        private Vector3 FreightWorkPosition(Worker worker,Vector3 position)
        {
            if(state.Freight==null||(worker.Task!=WorkerTask.Deliver&&worker.Task!=WorkerTask.Build))return position;
            var link=state.Freight.Links.FirstOrDefault(l=>l.Id==worker.TargetId&&l.Bridge&&l.Mode==TransportMode.Rail);
            if(link==null)return position;
            var path=worker.Motion.Path;
            if(!(path.Count==0&&worker.Motion.Cell.Equals(link.A))&&!(path.Count==1&&path[0].Equals(link.A)))return position;
            // Stop on the dry bank behind the abutment. In the final approach
            // the same offset grows from zero, so completion does not jump the body.
            var bank=Position(link.A);var along=Position(link.B)-bank;along.y=0;along.Normalize();
            var start=Position(worker.Motion.Cell);var edge=bank-start;
            float blend=path.Count==0||edge.sqrMagnitude<.001f?1:Mathf.Clamp01(Vector3.Dot(position-start,edge)/edge.sqrMagnitude);
            return position-along*(1.65f*blend);
        }

        private void PresentFreightCarrier(FreightCarrier carrier, bool snap)
        {
            bool rail = carrier.Class == FreightClass.Train;
            bool dump = carrier.Class == FreightClass.DumpTruck;
            string variant = carrier.Class.ToString();
            var view = FreightObject(carrier.Id, variant, new Vector3(1.9f, 2, 3.1f), new Vector3(0, 1, 0));
            if (view.Bed == null)
            {
                BuildFreightCarrier(view, rail, dump);
                snap = true;
            }

            var link = renderFreightGraph.Link(carrier.TraversedLink);
            Vector3 start = Position(carrier.Cell);
            Vector3 roadJoin=start;
            long departure=carrier.RoadBerth==0?(view.QueuedBay?view.QueuedFacility:view.LeavingFacility):0;
            var departureLink=!rail&&departure!=0&&carrier.PathIndex==0&&carrier.Path.Count>0
                ?renderFreightGraph.Link(carrier.Path[0]):null;
            Vector3 forward = carrier.Facing.Equals(default(CellPos)) ? transform.forward :
                transform.TransformDirection(new Vector3(carrier.Facing.X, 0, carrier.Facing.Y));
            if (link != null) forward = (Position(link.Other(carrier.Cell)) - start).normalized;
            else if(departureLink!=null)forward=(Position(departureLink.Other(carrier.Cell))-start).normalized;
            view.Target = link == null ? start : Vector3.Lerp(start, Position(link.Other(carrier.Cell)), (float)carrier.Progress / link.Length);
            if (rail) view.Target.y += .315f;
            else if (carrier.RoadBerth != 0)
            {
                var facility = state.Buildings.Single(x => x.Id == carrier.RoadBerth);
                var parking=freightParking[facility.Id];
                Vector3 outward=parking.Outward;var side=parking.Side;
                forward=outward;
                view.Target += side*(5f+carrier.RoadBay*2.25f)+outward*parking.Row;
                if(state.Town==null)
                {
                    var parkingCell=CellAt(view.Target);
                    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)freightOccupied.Add(new CellPos(parkingCell.X+x,parkingCell.Y+y));
                }
            }
            else
            {
                var lane=Vector3.Cross(Vector3.up,forward).normalized*1.08f;
                roadJoin=start+lane;
                if(departureLink!=null && freightParking.TryGetValue(departure,out var exitParking))
                {
                    // The gate bays run alongside the first road rather than
                    // behind its end. Join beside the apron without returning
                    // through the gate post to the canonical cell centre.
                    var along=forward;along.y=0;along.Normalize();
                    var exitOffset=exitParking.Side*5+exitParking.Outward*(exitParking.Row-RoadBayApproach(departure));
                    roadJoin+=along*Mathf.Clamp(Vector3.Dot(exitOffset,along),0,departureLink.Length/1000f-.5f);
                }
                if(link!=null)
                {
                    var end=link.Other(carrier.Cell);var roadEnd=Position(end)+lane;
                    if(carrier.PathIndex>0)
                    {
                        var previous=renderFreightGraph.Link(carrier.Path[carrier.PathIndex-1]);
                        var incoming=(start-Position(previous.Other(carrier.Cell))).normalized;
                        if(Mathf.Abs(Vector3.Dot(incoming,forward))<.1f)roadJoin+=Vector3.Cross(Vector3.up,incoming).normalized*1.08f;
                    }
                    if(carrier.PathIndex+1<carrier.Path.Count)
                    {
                        var next=renderFreightGraph.Link(carrier.Path[carrier.PathIndex+1]);
                        var outgoing=(Position(next.Other(end))-Position(end)).normalized;
                        if(Mathf.Abs(Vector3.Dot(outgoing,forward))<.1f)roadEnd+=Vector3.Cross(Vector3.up,outgoing).normalized*1.08f;
                    }
                    if(state.Town!=null&&carrier.PathIndex>0)
                    {
                        var previous=renderFreightGraph.Link(carrier.Path[carrier.PathIndex-1]);
                        var incoming=start-Position(previous.Other(carrier.Cell));incoming.y=0;incoming.Normalize();
                        var outgoing=forward;outgoing.y=0;outgoing.Normalize();
                        if(Mathf.Abs(Vector3.Dot(incoming,outgoing))<.1f)
                        {
                            // The preceding link retains the exact corner with
                            // its incoming heading. Align the new lane after the
                            // turn, rather than requiring an impossible in-place
                            // quarter-turn of the rear body beside a building.
                            float room=Mathf.Max(0,Vector3.Dot(roadEnd-roadJoin,outgoing));
                            roadJoin+=outgoing*Mathf.Min(3,room*.75f);
                        }
                    }
                    view.Target=Vector3.Lerp(roadJoin,roadEnd,(float)carrier.Progress/link.Length);
                }
                else
                {
                    view.Target=roadJoin;
                    if(carrier.PathIndex<carrier.Path.Count)
                    {
                        var next=renderFreightGraph.Link(carrier.Path[carrier.PathIndex]);
                        var outgoing=(Position(next.Other(carrier.Cell))-start).normalized;
                        if(Mathf.Abs(Vector3.Dot(outgoing,forward))<.1f)view.Target+=Vector3.Cross(Vector3.up,outgoing).normalized*1.08f;
                    }
                }
                view.Target.y += link?.Bridge == true ? .13f : .045f;
            }
            // Road bodies track the ground height but steer on its horizontal
            // plane. A grade must not become an unreachable pitch waypoint.
            if(!rail)forward.y=0;
            view.Heading = Quaternion.LookRotation(forward, Vector3.up);

            if (rail)
            {
                if(link!=null)
                {
                    float distance=carrier.Progress/1000f;
                    float inset=FreightRules.TrainBerthInset/1000f;
                    float approachScale=1-inset/(link.Length/1000f);
                    if(carrier.PathIndex==0)distance=inset+distance*approachScale;
                    if(carrier.PathIndex==carrier.Path.Count-1)distance*=approachScale;
                    float sign=carrier.TrainReversed?-1:1;
                    view.Target=SampleTrain(carrier,link,distance+1.15f*sign,out var cabDirection);
                    view.WagonTarget=SampleTrain(carrier,link,distance-1.3f*sign,out var wagonDirection);
                    view.Heading=Quaternion.LookRotation(cabDirection*sign,Vector3.up);
                    view.WagonHeading=Quaternion.LookRotation(wagonDirection*sign,Vector3.up);
                }
                else
                {
                    if(carrier.Facing.Equals(default(CellPos)))
                    {
                        var throat=renderFreightGraph.At(TransportMode.Rail,carrier.Cell)[0].Other(carrier.Cell);
                        forward=(Position(carrier.Cell)-Position(throat)).normalized;
                    }
                    var arrival=forward*(carrier.TrainReversed?-1:1);
                    var center=start-arrival*(FreightRules.TrainBerthInset/1000f)+Vector3.up*.315f;
                    view.Target=center+forward*1.15f;
                    view.WagonTarget=center-forward*1.3f;
                    view.Heading=view.WagonHeading=Quaternion.LookRotation(forward,Vector3.up);
                }
            }

            var lot = state.Lots.FirstOrDefault(x => x.InventoryId == carrier.InventoryId);
            view.CargoResource=lot?.Resource;
            view.Cargo.enabled = lot != null;
            if (lot != null)
            {
                var finish = lot.Resource == Resource.Coal ? FreightArt.Finish.Coal : lot.Resource == Resource.IronOre ? FreightArt.Finish.Ore :
                    lot.Resource == Resource.Steel ? FreightArt.Finish.Steel : FreightArt.Finish.Timber;
                view.Cargo.GetComponent<MeshFilter>().sharedMesh = freightArt.Mesh("Cargo " + finish,
                    f =>
                    {
                        f.Box(finish, 0, .1f, 0, 1.22f, .22f, 1.45f);
                        f.Box(finish, -.23f, .26f, .07f, .58f, .14f, 1.04f);
                        f.Box(finish, .28f, .215f, -.15f, .41f, .1f, .88f);
                    });
                float load = (float)state.Lots.Where(x => x.InventoryId == carrier.InventoryId).Sum(x => x.Quantity) / FreightRules.Capacity(carrier.Class);
                view.Cargo.transform.localScale = new Vector3(1, .38f + load * .62f, 1);
            }
            view.Moving = link != null;
            view.Unloading = dump && carrier.ReservationId != 0 &&
                state.Reservations.Any(x => x.Id == carrier.ReservationId && x.DestinationInventoryId != carrier.InventoryId);
            long pathKey=rail && link!=null?carrier.Path[0]:0;
            long cargoCount=state.Lots.Where(x=>x.InventoryId==carrier.InventoryId).Sum(x=>x.Quantity);
            bool roadEpochChanged=view.LastRoadCargo!=cargoCount || view.LastRoadRoute!=carrier.RouteId || view.LastRoadRevision!=carrier.Revision;
            if(roadEpochChanged)view.RoadEpoch++;
            view.LastRoadCargo=cargoCount;view.LastRoadRoute=carrier.RouteId;view.LastRoadRevision=carrier.Revision;
            bool empty=cargoCount==0 && carrier.ReservationId==0;
            if (!snap)
            {
                if(!rail && ((view.QueuedCab-view.Target).sqrMagnitude>.000004f || Quaternion.Angle(view.QueuedHeading,view.Heading)>.05f || view.QueuedBay!=(carrier.RoadBerth!=0) || roadEpochChanged))
                {
                    bool bay=carrier.RoadBerth!=0;
                    if(view.QueuedBay && !bay)
                    {
                        view.LeavingFacility=view.QueuedFacility;
                        EnqueueRoadPose(view,view.QueuedCab-view.QueuedHeading*Vector3.forward*RoadBayApproach(view.LeavingFacility),view.QueuedHeading,false,empty,false,view.LeavingFacility);
                    }
                    long facility=bay?carrier.RoadBerth:view.LeavingFacility;
                    bool arrival=bay;
                    // The compact M3 lots can sit across an intersection from
                    // one another. Hold a yard only from its last two links;
                    // earlier samples retain the normal road arbitration.
                    int approachLinks=state.Industry!=null?2:5;
                    if(!bay && facility==0 && carrier.Path.Count>0 && carrier.PathIndex>=carrier.Path.Count-approachLinks)
                    {
                        var end=carrier.Cell;
                        foreach(long id in carrier.Path.Skip(carrier.PathIndex))end=renderFreightGraph.Link(id).Other(end);
                        facility=state.Buildings.Where(b=>b.Stage==Stage.Ready&&b.Access.Equals(end)&&!FreightRules.IsLinear(b.Kind)).OrderBy(b=>b.Id).Select(b=>b.Id).FirstOrDefault();
                        arrival=facility!=0;
                    }
                    if(bay && !view.QueuedBay)EnqueueRoadPose(view,view.Target-view.Heading*Vector3.forward*RoadBayApproach(facility),view.Heading,false,empty,false,facility,true,carrier.RoadBay);
                    if(!bay && link!=null && Quaternion.Angle(view.QueuedHeading,view.Heading)>.05f)
                        EnqueueRoadPose(view,roadJoin+
                            Vector3.up*(link.Bridge?.13f:.045f),view.Heading,false,empty,false,facility,arrival);
                    if(bay || link!=null || departure==0 || departureLink!=null)
                        EnqueueRoadPose(view,view.Target,view.Heading,bay,empty,link!=null,facility,arrival,carrier.RoadBay);
                    if(!bay && view.LeavingFacility!=0 && link!=null && Vector3.Distance(view.Target,Position(state.Buildings.Single(b=>b.Id==view.LeavingFacility).Access))>6)view.LeavingFacility=0;
                    view.QueuedCab=view.Target;view.QueuedHeading=view.Heading;view.QueuedBay=bay;view.QueuedFacility=carrier.RoadBerth;
                }
                if(rail && pathKey!=0 && view.RailPathKey!=0 && view.RailPathKey!=pathKey && view.PendingRailEnd!=null)
                    view.RailPath.Enqueue(view.PendingRailEnd);
                if(rail && ((view.QueuedCab-view.Target).sqrMagnitude>.000004f || (view.QueuedWagon-view.WagonTarget).sqrMagnitude>.000004f || Quaternion.Angle(view.QueuedHeading,view.Heading)>.05f || view.RailPathKey!=pathKey))
                {
                    view.RailPath.Enqueue(new FreightModelView.RailPose{Tick=state.Tick,Cab=view.Target,Wagon=view.WagonTarget,CabHeading=view.Heading,WagonHeading=view.WagonHeading,End=pathKey==0});
                    view.QueuedCab=view.Target;view.QueuedWagon=view.WagonTarget;view.QueuedHeading=view.Heading;
                }
                view.RailPathKey=pathKey;view.PendingRailEnd=pathKey==0?null:RailEndPose(carrier);
                return;
            }
            view.RailPath.Clear();view.RoadPath.Clear();view.QueuedCab=view.Target;view.QueuedWagon=view.WagonTarget;view.QueuedHeading=view.Heading;view.QueuedBay=carrier.RoadBerth!=0;
            if(state.Town!=null)view.Held=false;
            view.RailPathKey=pathKey;view.PendingRailEnd=pathKey==0?null:RailEndPose(carrier);
            view.QueuedFacility=view.PhysicalFacility=carrier.RoadBerth;view.PhysicalBay=carrier.RoadBay;
            view.Root.transform.SetPositionAndRotation(view.Target, view.Heading);
            view.LastPosition=view.Target;
            if (view.Wagon != null) view.Wagon.SetPositionAndRotation(view.WagonTarget, view.WagonHeading);
        }

        private float RoadBayApproach(long facility)
        {
            // The M2 station row is inset from its curb. A 3.5m reversing
            // approach retains room for the complete 3.5m body while keeping
            // its rear clear of the neighbouring rail-turn envelope. The
            // shared parking plan still protects the full four-metre strip.
            if(state.Town!=null&&state.Buildings.Any(b=>b.Id==facility&&b.Kind==BuildingKind.FreightStation))return 3.5f;
            // The last straight approach must leave a moving body its lane margin.
            return state.Industry!=null?3.8f:4;
        }
        private static void EnqueueRoadPose(FreightModelView view,Vector3 position,Quaternion heading,bool bay,bool empty,bool linear=false,long facility=0,bool arrival=false,int baySlot=-1)
        {
            if(linear && view.RoadPath.Count>0)
            {
                var tail=view.RoadPath.Last();var delta=position-tail.Position;var forward=heading*Vector3.forward;
                if(Quaternion.Angle(tail.Heading,heading)>.05f || Mathf.Abs(delta.x*forward.z-delta.z*forward.x)>.002f)linear=false;
                if(tail.Linear && tail.Facility==facility && tail.Arrival==arrival && tail.Epoch==view.RoadEpoch && tail.Empty==empty && Quaternion.Angle(tail.Heading,heading)<.05f &&
                    Mathf.Abs(delta.x*forward.z-delta.z*forward.x)<.002f && Vector3.Dot(delta,forward)>0)
                {tail.Position=position;return;}
            }
            if(empty)
            {
                int match=-1,index=0;
                foreach(var pending in view.RoadPath)
                {
                    if(!pending.Empty || pending.Epoch!=view.RoadEpoch)match=-1;
                    else if(match<0 && pending.Facility==facility && pending.Arrival==arrival && pending.BaySlot==baySlot && pending.Bay==bay && (pending.Position-position).sqrMagnitude<.000004f && Quaternion.Angle(pending.Heading,heading)<.05f)match=index;
                    index++;
                }
                if(match>=0 && match<view.RoadPath.Count-1)
                {
                    var pending=view.RoadPath.ToArray();
                    view.RoadPath.Clear();for(int i=0;i<=match;i++)view.RoadPath.Enqueue(pending[i]);
                    view.CoalescedEmptyLoops++;return;
                }
            }
            view.RoadPath.Enqueue(new FreightModelView.RoadPose{Position=position,Heading=heading,Bay=bay,Empty=empty,Epoch=view.RoadEpoch,Linear=linear,Facility=facility,Arrival=arrival,BaySlot=baySlot});
        }

        private void RefreshFreightParking()
        {
            var allSites=state.Buildings.Where(b=>b.Stage!=Stage.Cancelled && !FreightRules.IsLinear(b.Kind) && b.Kind!=BuildingKind.RecoveryCache).OrderBy(b=>b.Id).ToArray();
            var needed=new HashSet<long>();if(state.Town!=null){needed.UnionWith(state.Freight.Routes.SelectMany(r=>r.Stops).Select(stop=>stop.BuildingId));foreach(var c in state.Freight.Carriers){needed.Add(c.RoadBerth);needed.Add(c.HomeStation);}foreach(var v in freightObjects.Values){needed.Add(v.PhysicalFacility);needed.Add(v.QueuedFacility);needed.Add(v.LeavingFacility);needed.UnionWith(v.RoadPath.Select(p=>p.Facility));}}
            var sites=state.Town==null?allSites:allSites.Where(b=>b.Kind==BuildingKind.Gate||b.Kind==BuildingKind.FreightStation||needed.Contains(b.Id)).ToArray();
            var signature=string.Join(";",allSites.Select(b=>b.Id+":"+b.Rotation+":"+b.Access.X+":"+b.Access.Y))+"|"+string.Join(",",sites.Select(b=>b.Id));
            if(state.Town!=null)signature+="|g"+state.GraphVersion;
            if(signature==freightParkingSignature)return;
            freightParkingSignature=signature;freightParking.Clear();
            if(state.Town!=null)
            {
                var plan=VectorLogistics.Infrastructure.TownLoadParking.Create(state,presentationConfig,needed);
                foreach(var entry in plan.Layouts)
                {
                    var layout=entry.Value;freightParking[entry.Key]=new FreightParkingView{Outward=Offset(new Vector3(layout.Outward.X,0,layout.Outward.Y)),Side=Offset(new Vector3(layout.Side.X,0,layout.Side.Y)),Row=layout.RowMillimeters*.001f};
                }
                if(plan.Missing.Count==0)return;
            }
            var occupied=new List<Bounds>();
            var structures=allSites.Where(b=>b.Kind!=BuildingKind.Gate).Select(b=>
            {
                var footprint=b.Kind==BuildingKind.FreightStation?new List<CellPos>{b.Origin}:PlacementValidator.Footprint(presentationConfig,b.Kind,b.Origin,b.Rotation);
                var bounds=new Bounds(Position(footprint[0]),Vector3.zero);foreach(var cell in footprint)bounds.Encapsulate(Position(cell));
                bounds.Expand(new Vector3(3.7f,5,3.7f));bounds.center+=Vector3.up*2.5f;return bounds;
            }).ToArray();
            Bounds Bay(Building site,FreightParkingView layout,int slot)
            {
                var point=Position(site.Access)+layout.Side*(5+slot*2.25f)+layout.Outward*layout.Row;
                point.y=GroundHeight(point);
                var size=Mathf.Abs(layout.Outward.x)>.5f?new Vector3(3.5f,2.3f,1.98f):new Vector3(1.98f,2.3f,3.5f);
                var bounds=new Bounds(point+Vector3.up*1.15f-layout.Outward*.1f,size);bounds.Expand(new Vector3(.2f,0,.2f));return bounds;
            }
            foreach(var station in sites.Where(b=>b.Kind==BuildingKind.FreightStation))
            {
                var outward=(Position(station.Access)-Position(station.Origin)).normalized;outward.y=0;outward.Normalize();
                var layout=new FreightParkingView{Outward=outward,Side=Vector3.Cross(Vector3.up,outward)*(station.Rotation>=4?-1:1),Row=4};
                freightParking[station.Id]=layout;for(int slot=0;slot<FreightRules.RoadBays;slot++)occupied.Add(Bay(station,layout,slot));
            }
            foreach(var site in sites.Where(b=>b.Kind!=BuildingKind.FreightStation))
            {
                Vector3 outward=-transform.forward;
                if(site.Kind!=BuildingKind.Gate)
                {
                    var footprint=PlacementValidator.Footprint(presentationConfig,site.Kind,site.Origin,site.Rotation);
                    var center=footprint.Select(Position).Aggregate(Vector3.zero,(a,b)=>a+b)/footprint.Count;
                    var local=transform.InverseTransformDirection(Position(site.Access)-center);
                    outward=transform.TransformDirection(Mathf.Abs(local.x)>Mathf.Abs(local.z)?Vector3.right*Mathf.Sign(local.x):Vector3.forward*Mathf.Sign(local.z));
                }
                var side=Vector3.Cross(Vector3.up,outward)*(site.Kind==BuildingKind.Gate?-1:1);
                var selected=new FreightParkingView{Outward=outward,Side=side,Row=8};bool found=false;
                foreach(float row in new[]{8f,12,16,20,24,28,32,4})
                {
                    foreach(int sign in new[]{1,-1})
                    {
                        var candidate=new FreightParkingView{Outward=outward,Side=side*sign,Row=row};
                        var bays=Enumerable.Range(0,FreightRules.RoadBays).Select(slot=>Bay(site,candidate,slot)).ToArray();
                        if(bays.Any(b=>!state.InBounds(CellAt(b.center)) || state.Cells[state.Index(CellAt(b.center))].Surface==Surface.Water ||
                            state.Cells[state.Index(CellAt(b.center))].Surface==Surface.Mountain || structures.Any(s=>s.Intersects(b)) || occupied.Any(s=>s.Intersects(b))))continue;
                        selected=candidate;found=true;break;
                    }
                    if(found)break;
                }
                freightParking[site.Id]=selected;for(int slot=0;slot<FreightRules.RoadBays;slot++)occupied.Add(Bay(site,selected,slot));
            }
        }

        private List<Bounds> FreightPropReservations()
        {
            if(state.Freight==null)return null;
            var reserved=new List<Bounds>();
            foreach(var station in state.Buildings.Where(b=>b.Kind==BuildingKind.FreightStation&&b.Stage!=Stage.Cancelled))
                foreach(var cell in FreightStationLayout.Footprint(station.Origin,station.Rotation))
                    reserved.Add(new Bounds(Position(cell)+Vector3.up*5,new Vector3(4.2f,20,4.2f)));
            foreach(var pair in freightParking)
            {
                var site=state.Buildings.Single(b=>b.Id==pair.Key);var layout=pair.Value;
                for(int bay=0;bay<FreightRules.RoadBays;bay++)
                {
                    var point=Position(site.Access)+layout.Side*(5+bay*2.25f)+layout.Outward*(layout.Row-2);
                    var size=Mathf.Abs(layout.Outward.x)>.5f?new Vector3(8.5f,20,2.5f):new Vector3(2.5f,20,8.5f);
                    reserved.Add(new Bounds(point+Vector3.up*5,size));
                }
            }
            return reserved;
        }

        private bool FreightSceneryOverlap(Matrix4x4 matrix,VisualGeometry geometry)
        {
            if(state.Freight==null||geometry==null)return false;
            var center=transform.InverseTransformPoint(matrix.MultiplyPoint3x4(geometry.Body.center));
            var x=transform.InverseTransformVector(matrix.MultiplyVector(Vector3.right*geometry.Body.extents.x));
            var z=transform.InverseTransformVector(matrix.MultiplyVector(Vector3.forward*geometry.Body.extents.z));
            float extentX=Mathf.Abs(x.x)+Mathf.Abs(z.x)+.45f,extentZ=Mathf.Abs(x.z)+Mathf.Abs(z.z)+.45f;
            for(int cy=Mathf.FloorToInt((center.z-extentZ+2)/4);cy<=Mathf.FloorToInt((center.z+extentZ+2)/4);cy++)
            for(int cx=Mathf.FloorToInt((center.x-extentX+2)/4);cx<=Mathf.FloorToInt((center.x+extentX+2)/4);cx++)
                if(occupiedScenery.Contains(new CellPos(cx,cy)))return true;
            return false;
        }

        private FreightModelView.RailPose RailEndPose(FreightCarrier carrier)
        {
            var end=carrier.Cell;var before=end;
            foreach(long id in carrier.Path.Skip(carrier.PathIndex)){before=end;end=renderFreightGraph.Link(id).Other(end);}
            var arrival=(Position(end)-Position(before)).normalized;
            var forward=arrival*(carrier.TrainReversed?-1:1);
            var center=Position(end)-arrival*(FreightRules.TrainBerthInset/1000f)+Vector3.up*.315f;
            return new FreightModelView.RailPose{Tick=state.Tick,Cab=center+forward*1.15f,Wagon=center-forward*1.3f,
                CabHeading=Quaternion.LookRotation(forward,Vector3.up),WagonHeading=Quaternion.LookRotation(forward,Vector3.up),End=true};
        }

        private Vector3 SampleTrain(FreightCarrier carrier,FreightLink link,float distance,out Vector3 direction)
        {
            var from=Position(carrier.Cell);
            var to=Position(link.Other(carrier.Cell));
            float length=link.Length/1000f;
            if(distance<0 && carrier.TailLink!=0)
            {
                var previous=renderFreightGraph.Link(carrier.TailLink);
                var behind=Position(previous.Other(carrier.Cell));
                direction=(from-behind).normalized;
                return from+direction*distance+Vector3.up*.315f;
            }
            if(distance>length && carrier.PathIndex+1<carrier.Path.Count)
            {
                var next=renderFreightGraph.Link(carrier.Path[carrier.PathIndex+1]);
                var ahead=Position(next.Other(link.Other(carrier.Cell)));
                direction=(ahead-to).normalized;
                return to+direction*(distance-length)+Vector3.up*.315f;
            }
            direction=(to-from).normalized;
            return Vector3.LerpUnclamped(from,to,distance/length)+Vector3.up*.315f;
        }

        private void BuildFreightCarrier(FreightModelView view, bool rail, bool dump)
        {
            var root = view.Root.transform;
            var geometry=view.Root.AddComponent<VisualGeometry>();
            geometry.ModelName=rail?"FreightTrain":"Truck";
            geometry.Body=rail?new Bounds(new Vector3(0,1.05f,0),new Vector3(1.7f,2.1f,3.12f)):
                new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var detailedCab=freightArt.Attach(root, "Cab and chassis", freightArt.Carrier(rail, dump, false));
            var wheels = new List<Transform>();
            if (rail)
            {
                var wagon = new GameObject("Ore gondola", typeof(BoxCollider)).transform;
                wagon.SetParent(root, false);
                var collider = wagon.GetComponent<BoxCollider>();
                collider.center = new Vector3(0, .57f, 0);
                collider.size = new Vector3(1.7f, 1.1f, 1.8f);
                view.Wagon = wagon;
                view.Bed = freightArt.Attach(wagon, "Gondola panels", freightArt.Bed(true, false)).transform;
                view.Bed.localPosition = Vector3.up * .34f;
                AddFreightWheels(wagon, wheels, true, .57f);
            }
            else
            {
                view.Road = true;
                view.Bed = new GameObject("Hinged bed").transform;
                view.Bed.SetParent(root, false);
                view.Bed.localPosition = new Vector3(0, .57f, -1.4f);
                var bed = freightArt.Attach(view.Bed, "Cargo body", freightArt.Bed(false, dump));
                bed.transform.localPosition = Vector3.forward * .81f;
            }
            AddFreightWheels(root, wheels, rail, rail ? .91f : .99f);
            view.Wheels = wheels.ToArray();
            view.Cargo = freightArt.Attach(view.Bed, "Physical cargo", freightArt.Bed(rail, dump));
            view.Cargo.transform.localPosition = new Vector3(0, .21f, rail ? 0 : .81f);
            view.Cargo.enabled = false;
            var shared=root.GetComponentsInChildren<MeshRenderer>().Where(x=>x!=detailedCab).Cast<Renderer>().ToArray();
            var lowCab=freightArt.Attach(root,"Distant cab",freightArt.Carrier(rail,dump,true));
            var distant=shared.Where(x=>x.name!="Wheel").Concat(new Renderer[]{lowCab}).ToArray();
            var group=view.Root.AddComponent<LODGroup>();
            group.SetLODs(new[]{new LOD(.25f,new Renderer[]{detailedCab}.Concat(shared).ToArray()),
                new LOD(.06f,new Renderer[]{lowCab}.Concat(shared).ToArray()),new LOD(.012f,distant)});
            group.localReferencePoint=Vector3.zero;group.size=rail?6:3.5f;
            group.ForceLOD(LowProfile?1:-1);
        }

        private void AddFreightWheels(Transform root, List<Transform> wheels, bool rail, float spacing)
        {
            foreach (float x in new[] { rail ? -.62f : -.74f, rail ? .62f : .74f })
            foreach (float z in new[] { -spacing, spacing })
            {
                var wheel = freightArt.Attach(root, "Wheel", freightArt.Wheel(rail, false));
                wheel.transform.localPosition = new Vector3(x, .29f, z);
                wheels.Add(wheel.transform);
            }
        }

        private void AnimateFreight(float dt)
        {
            if (state?.Freight == null || Paused) return;
            float alpha = 1 - Mathf.Exp(-dt * 17 * Mathf.Max(1, SimulationSpeed));
            if(activeVisualTrain!=0 && (!freightObjects.TryGetValue(activeVisualTrain,out var active) ||
                active.RailPath.Count==0 && !state.Freight.Carriers.Any(x=>x.Id==activeVisualTrain && x.TraversedLink!=0)))activeVisualTrain=0;
            if(activeVisualTrain==0)activeVisualTrain=freightObjects.Where(x=>x.Value.RailPath.Count>0).OrderBy(x=>x.Value.RailPath.Peek().Tick).ThenBy(x=>x.Key).Select(x=>x.Key).FirstOrDefault();
            foreach (var pair in freightObjects)
            {
                var model=pair.Value;
                if (model.Wheels == null) continue;
                var root = model.Root.transform;
                if(!model.Road && pair.Key==activeVisualTrain)
                {
                    float budget=FreightRules.Speed(FreightClass.Train)*.01f*Mathf.Max(1,SimulationSpeed)*dt;
                    int points=0;
                    while(model.RailPath.Count>0 && budget>.00001f && points++<16)
                    {
                        var pose=model.RailPath.Peek();
                        float distance=Mathf.Max(Vector3.Distance(root.position,pose.Cab),Vector3.Distance(model.Wagon.position,pose.Wagon));
                        float t=distance<.00001f?1:Mathf.Min(1,budget/distance);
                        var cab=Vector3.Lerp(root.position,pose.Cab,t);var wagon=Vector3.Lerp(model.Wagon.position,pose.Wagon,t);
                        var cabRotation=Quaternion.RotateTowards(root.rotation,pose.CabHeading,540*Mathf.Max(1,SimulationSpeed)*dt);
                        var wagonRotation=Quaternion.RotateTowards(model.Wagon.rotation,pose.WagonHeading,540*Mathf.Max(1,SimulationSpeed)*dt);
                        var cabSweep=RailSweep(root.position,root.rotation,cab,cabRotation,false);
                        var wagonSweep=RailSweep(model.Wagon.position,model.Wagon.rotation,wagon,wagonRotation,true);
                        bool cabRoom=traffic.Vacant(cabSweep),wagonRoom=traffic.Vacant(wagonSweep);
                        if(!cabRoom||!wagonRoom)
                        {
                            if(!cabRoom)traffic.RequestRailRoom(cabSweep,root.right);
                            if(!wagonRoom)traffic.RequestRailRoom(wagonSweep,model.Wagon.right);
                            break;
                        }
                        if(!RailVisualVacant(pair.Key,cabSweep) || !RailVisualVacant(pair.Key,wagonSweep))break;
                        root.SetPositionAndRotation(cab,cabRotation);
                        model.Wagon.SetPositionAndRotation(wagon,wagonRotation);
                        budget-=distance*t;
                        if(t>=1 && Quaternion.Angle(cabRotation,pose.CabHeading)<.1f && Quaternion.Angle(wagonRotation,pose.WagonHeading)<.1f)
                        {
                            model.RailPath.Dequeue();
                            if(pose.End){activeVisualTrain=0;break;}
                        }
                        else break;
                    }
                }
                var next=root.position;
                var displacement=next-model.LastPosition;
                model.Roll += displacement.magnitude * 197.6f * (Vector3.Dot(displacement,root.forward)<0?-1:1);
                model.LastPosition=next;
                foreach (var wheel in model.Wheels) wheel.localRotation = Quaternion.Euler(model.Roll % 360, 0, 0);
                if (model.Road)
                    model.Bed.localRotation = Quaternion.Slerp(model.Bed.localRotation,
                        Quaternion.Euler(model.Unloading && model.RoadPath.Count==0 && !ReducedMotion ? -29 : 0, 0, 0), alpha);
            }
        }

        private bool RailVisualVacant(long self,Bounds proposed)
        {
            foreach(var pair in freightObjects)
            {
                var other=pair.Value;
                if(pair.Key==self || other.Road || other.Wheels==null)continue;
                var root=other.Root.transform;
                if(proposed.Intersects(RailSweep(root.position,root.rotation,root.position,root.rotation,false)))return false;
                if(other.Wagon!=null && proposed.Intersects(RailSweep(other.Wagon.position,other.Wagon.rotation,other.Wagon.position,other.Wagon.rotation,true)))return false;
            }
            return true;
        }

        private static Bounds RailSweep(Vector3 from,Quaternion fromRotation,Vector3 to,Quaternion toRotation,bool wagon)
        {
            var half=wagon?new Vector3(.88f,.65f,1):new Vector3(.85f,1.05f,1.56f);
            var center=Vector3.up*(wagon?.6f:1.05f);
            Bounds At(Vector3 position,Quaternion rotation)
            {
                var right=rotation*Vector3.right*half.x;var up=rotation*Vector3.up*half.y;var forward=rotation*Vector3.forward*half.z;
                return new Bounds(position+rotation*center,new Vector3(Mathf.Abs(right.x)+Mathf.Abs(up.x)+Mathf.Abs(forward.x),
                    Mathf.Abs(right.y)+Mathf.Abs(up.y)+Mathf.Abs(forward.y),Mathf.Abs(right.z)+Mathf.Abs(up.z)+Mathf.Abs(forward.z))*2);
            }
            var bounds=At(from,fromRotation);bounds.Encapsulate(At(to,toRotation));
            bounds.Expand(.03f+half.magnitude*Quaternion.Angle(fromRotation,toRotation)*Mathf.Deg2Rad);
            return bounds;
        }

        private void FreightSolids(bool keepTrackGeometry)
        {
            if(state.Freight==null)return;
            RefreshFreightMovingSolids();
            occupiedScenery.UnionWith(freightOccupied);
            if (!keepTrackGeometry)
            {
                foreach(var link in state.Freight.Links.Where(x=>x.Mode==TransportMode.Rail && !state.Buildings.Any(b=>b.Id==x.Id && b.Stage!=Stage.Ready)))
                {
                    traffic.RailCorridor(Position(link.A),Position(link.B),false);
                    foreach(var node in new[]{link.A,link.B})
                    {
                        var neighbors=renderFreightGraph.At(TransportMode.Rail,node);
                        if(neighbors.Count>1 && neighbors.Any(x=>x.A.X!=x.B.X)!=neighbors.All(x=>x.A.X!=x.B.X))
                            traffic.RailCorridor(Position(node),Position(node),true);
                    }
                }
            }
            foreach(var pair in freightObjects)
            {
                var model=pair.Value;
                if(model.Road)continue;
                if(model.Wheels==null)
                {
                    var box=model.Root.GetComponent<BoxCollider>();
                    var geometry=model.Root.GetComponent<VisualGeometry>();
                    if(geometry==null)geometry=model.Root.AddComponent<VisualGeometry>();
                    if(model.Variant.StartsWith("Station",StringComparison.Ordinal))
                    {
                        var station=state.Buildings.Single(x=>x.Id==pair.Key);
                        int side=station.Rotation>=4?-1:1;
                        geometry.ModelName="FreightStation";
                        var solids=new List<Bounds>{
                            new Bounds(new Vector3(-.85f,.99f,-.175f),new Vector3(1.25f,1.6f,1.9f)),
                            new Bounds(new Vector3(0,1.27f,-1.3f),new Vector3(3.25f,2.05f,.17f)),
                            new Bounds(new Vector3(.75f,.61f,.23f),new Vector3(1.5f,.71f,1.5f)),
                            new Bounds(new Vector3(0,2.63f,-.17f),new Vector3(3.85f,.23f,3.25f)),
                            new Bounds(new Vector3(0,2.82f,-.35f),new Vector3(4.03f,.16f,3.5f)),
                            new Bounds(new Vector3(side*10,.09f,9.8f),new Vector3(16,.18f,.24f)),
                            new Bounds(new Vector3(side*17.4f,.13f,8),new Vector3(.2f,.26f,3.6f))};
                        foreach(float x in new[]{-1.6f,1.6f})foreach(float z in new[]{-1.4f,1.2f})
                            solids.Add(new Bounds(new Vector3(x,1.52f,z),new Vector3(.18f,2.7f,.18f)));
                        if(station.Stage==Stage.Site)
                        {
                            solids.Add(new Bounds(new Vector3(-.9f,.34f,.5f),new Vector3(1.35f,.25f,1)));
                            solids.Add(new Bounds(new Vector3(.9f,.34f,.4f),new Vector3(1.15f,.22f,1.3f)));
                        }
                        geometry.Solids=solids.ToArray();
                    }
                    else
                    {
                        var bridge=state.Freight.Links.FirstOrDefault(x=>x.Id==pair.Key && x.Bridge);
                        if(bridge==null)continue;
                        float width=bridge.Mode==TransportMode.Rail?2.1f:4.8f;
                        float metres=bridge.Length/1000f;
                        var stage=state.Buildings.FirstOrDefault(b=>b.Id==pair.Key)?.Stage??Stage.Ready;
                        geometry.ModelName="FreightBridge";
                        if(stage==Stage.Site)
                            geometry.Solids=new[]{new Bounds(new Vector3(-width/2+.16f,.26f,-metres/2+.4f),new Vector3(.15f,.6f,.15f)),
                                new Bounds(new Vector3(width/2-.16f,.26f,metres/2-.4f),new Vector3(.15f,.6f,.15f))};
                        else
                        {
                            var rails=new List<Bounds>{new Bounds(new Vector3(-width*.47f,.1f,0),new Vector3(.18f,.73f,metres+.13f)),
                                new Bounds(new Vector3(width*.47f,.1f,0),new Vector3(.18f,.73f,metres+.13f))};
                            if(stage==Stage.Frame)rails.Add(new Bounds(new Vector3(0,.34f,0),new Vector3(width,.3f,.35f)));
                            geometry.Solids=rails.ToArray();
                        }
                    }
                    foreach(var solid in geometry.Solids)traffic.Solid(geometry.WorldBox(solid),pair.Key);
                    continue;
                }
                // Physical train bodies are refreshed independently of Core
                // snapshots, before and after each presentation substep.
            }
        }

        private readonly List<KeyValuePair<long,FreightModelView>> railModels=new List<KeyValuePair<long,FreightModelView>>();
        private List<RailSolidPose> railSolids=new List<RailSolidPose>(),nextRailSolids=new List<RailSolidPose>();
        private PresentationTraffic builtMovingSolidsTraffic;
        private long builtMovingSolidsVersion=-1;
        private struct RailSolidPose : IEquatable<RailSolidPose>
        {
            public long Id;
            public bool Wagon;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool Equals(RailSolidPose other)=>Id==other.Id&&Wagon==other.Wagon&&
                Position.Equals(other.Position)&&Rotation.Equals(other.Rotation);
        }

        private void RefreshFreightMovingSolids()
        {
            nextRailSolids.Clear();
            foreach(var pair in railModels)
            {
                var cab=pair.Value.Root.transform;
                nextRailSolids.Add(new RailSolidPose{Id=pair.Key,Position=cab.position,Rotation=cab.rotation});
                var wagon=pair.Value.Wagon;
                if(wagon!=null)nextRailSolids.Add(new RailSolidPose{Id=pair.Key,Wagon=true,Position=wagon.position,Rotation=wagon.rotation});
            }
            bool unchanged=ReferenceEquals(builtMovingSolidsTraffic,traffic)&&
                builtMovingSolidsVersion==traffic.MovingSolidsVersion&&nextRailSolids.Count==railSolids.Count;
            for(int i=0;unchanged&&i<railSolids.Count;i++)unchanged=nextRailSolids[i].Equals(railSolids[i]);
            if(unchanged)return;

            traffic.ClearMovingSolids();
            foreach(var solid in nextRailSolids)
                traffic.MovingSolid(RailSweep(solid.Position,solid.Rotation,solid.Position,solid.Rotation,solid.Wagon),solid.Id);
            var previous=railSolids;
            railSolids=nextRailSolids;
            nextRailSolids=previous;
            builtMovingSolidsTraffic=traffic;
            builtMovingSolidsVersion=traffic.MovingSolidsVersion;
        }

        private void BindFreightTraffic()
        {
            if(state.Freight==null)return;
            foreach(var carrier in state.Freight.Carriers.Where(x=>x.Arrived && x.Class!=FreightClass.Train))
            {
                if(!freightObjects.TryGetValue(carrier.Id,out var view))continue;
                var pose=view.RoadPath.Count==0?new FreightModelView.RoadPose{Position=view.Target,Heading=view.Heading,Bay=carrier.RoadBerth!=0}:view.RoadPath.Peek();
                bool stableHold=state.Town!=null&&view.Held;
                traffic.Bind(carrier.Id,view.Root,stableHold?view.HeldAt:pose.Position,stableHold?view.HeldHeading:pose.Heading,false,false,
                    stableHold||view.RoadPath.Count==0 && Vector3.Distance(view.Root.transform.position,pose.Position)<.3f,RoadVisualSpeed(carrier,view),pose.Bay,true);
            }
        }

        private static float RoadVisualSpeed(FreightCarrier carrier,FreightModelView view)=>FreightRules.Speed(carrier.Class)*.01f*Mathf.Min(1.6f,1+Mathf.Max(0,view.RoadPath.Count-2)*.015f);

        private bool FreightTurnSoon(FreightCarrier carrier,FreightModelView view)
        {
            if(state.Town==null||view.RoadPath.Count==0)return false;
            var origin=view.Root.transform.position;var heading=view.RoadPath.Peek().Heading;
            foreach(var pose in view.RoadPath)
            {
                if(Quaternion.Angle(heading,pose.Heading)>5)return (pose.Position-origin).sqrMagnitude<225;
                if((pose.Position-origin).sqrMagnitude>=225)return false;
            }
            // A short stream may not yet contain the corner. Consult the
            // already known logical route only when it still meets this body;
            // otherwise reserve the junction until its visual intent is known.
            if((Position(carrier.Cell)-origin).sqrMagnitude>225)return true;
            var cell=carrier.Cell;
            for(int i=carrier.PathIndex;i<carrier.Path.Count&&i<carrier.PathIndex+8;i++)
            {
                var link=renderFreightGraph.Link(carrier.Path[i]);if(link==null)return true;
                var next=link.Other(cell);var direction=Position(next)-Position(cell);direction.y=0;
                if(direction.sqrMagnitude>.001f&&Quaternion.Angle(heading,Quaternion.LookRotation(direction))>5)return (Position(cell)-origin).sqrMagnitude<225;
                if((Position(next)-origin).sqrMagnitude>=225)return false;cell=next;
            }
            return true;
        }

        private Vector3 StationRoadAxis(long facility)
        {
            CellPos access=FreightBuilding(facility).Access;
            bool current=renderGraphVersion==state.GraphVersion;
            if(current&&stationRoadAxes.TryGetValue(facility,out var cached)&&cached.Access.Equals(access))return cached.Axis;
            var link=state.Freight.Links.FirstOrDefault(l=>l.Mode==TransportMode.Road&&(l.A.Equals(access)||l.B.Equals(access)));
            Vector3 axis;
            if(link!=null)axis=Position(link.Other(access))-Position(access);
            else
            {
                var road=state.Roads.FirstOrDefault(r=>r.A.Equals(access)||r.B.Equals(access));
                axis=road==null?transform.right:Position(road.A)-Position(road.B);
            }
            if(current)stationRoadAxes[facility]=(access,axis);
            return axis;
        }

        private void AdvanceFreightRoadGoals()
        {
            if(state?.Freight==null || Paused)return;
            bool refresh=false;
            foreach(var carrier in state.Freight.Carriers.Where(x=>x.Arrived && x.Class!=FreightClass.Train))
            {
                if(!freightObjects.TryGetValue(carrier.Id,out var view))continue;
                bool changed=false;
                while(view.RoadPath.Count>0 && RoadPoseReached(view.Root.transform,view.RoadPath.Peek()))
                {
                    var reached=view.RoadPath.Dequeue();refresh|=reached.Bay;changed=true;
                    if(reached.Bay&&reached.Facility!=0)
                    {
                        view.PhysicalFacility=reached.Facility;view.PhysicalBay=reached.BaySlot;view.ReleasedDeparture=0;
                        if(stationViewLeases.TryGetValue(reached.Facility,out var lease)&&lease.Carrier==carrier.Id&&lease.Arrival)stationViewLeases.Remove(reached.Facility);
                    }
                    else if(reached.Facility!=0&&!reached.Arrival&&view.PhysicalFacility==reached.Facility)
                    {view.PhysicalFacility=0;view.PhysicalBay=-1;}
                }
                if(changed&&view.RoadPath.Count>0)refresh|=view.RoadPath.Peek().Bay;
            }
            if(refresh)SyncTraffic(false);
            ScheduleStationManoeuvres();
            foreach(var carrier in state.Freight.Carriers.Where(c=>c.Arrived&&c.Class!=FreightClass.Train))
            {
                var view=freightObjects[carrier.Id];var pose=view.RoadPath.Count==0?null:view.RoadPath.Peek();
                bool needs=NeedsManoeuvre(view,pose);
                bool wasHeld=view.Held;view.Held=needs&&(!stationViewLeases.TryGetValue(pose.Facility,out var lease)||lease.Carrier!=carrier.Id);
                if(state.Town!=null&&view.Held&&!wasHeld){view.HeldAt=view.Root.transform.position;view.HeldHeading=view.Root.transform.rotation;}
                bool stableHold=state.Town!=null&&view.Held;
                traffic.UpdatePinnedGoal(carrier.Id,stableHold?view.HeldAt:view.Held?view.Root.transform.position:pose?.Position??view.Target,
                    stableHold?view.HeldHeading:view.Held?view.Root.transform.rotation:pose?.Heading??view.Heading,RoadVisualSpeed(carrier,view),state.Town==null?(bool?)null:view.Held||view.RoadPath.Count==0&&Vector3.Distance(view.Root.transform.position,view.Target)<.3f,
                    finalRoadStop:state.Town!=null&&!view.Held&&view.RoadPath.Count==0,turnSoon:FreightTurnSoon(carrier,view),admissionHold:stableHold);
            }
        }

        private static bool NeedsManoeuvre(FreightModelView view,FreightModelView.RoadPose pose)
        {
            if(pose==null||pose.Facility==0)return false;
            if(!pose.Arrival)return view.ReleasedDeparture!=pose.Facility;
            // Core can wait on the road for stock or a bay. A road sample
            // alone is neither a parking request nor a reason to freeze it.
            return view.RoadPath.Any(p=>p.Bay&&p.Arrival&&p.Facility==pose.Facility);
        }

        private bool TownGateLeader(FreightModelView view,FreightModelView.RoadPose pose)
        {
            if(state.Town==null||pose==null||!pose.Arrival||view.PhysicalFacility!=0)return false;
            if(!traffic.AllowTerminalRoadYield&&!state.Vehicles.Any(v=>v.Kind==VehicleKind.Bus))return false;
            var gate=FreightBuilding(pose.Facility);if(gate?.Kind!=BuildingKind.Gate)return false;
            long requester=view.Root.GetComponent<EntityIdentity>().Id,stopLeader=0;float nearestStop=float.MaxValue;bool busAhead=false,stopAhead=false;
            var local=transform.InverseTransformPoint(view.Root.transform.position);var at=new Vector2(local.x,local.z);var toward=new Vector2(gate.Access.X*4,gate.Access.Y*4)-at;
            var direction=Mathf.Abs(toward.x)>=Mathf.Abs(toward.y)?new Vector2(Mathf.Sign(toward.x),0):new Vector2(0,Mathf.Sign(toward.y));
            foreach(var actor in traffic.Agents)
            {
                if(actor.Id==requester||actor.Person)continue;
                bool bus=state.Vehicles.Any(v=>v.Id==actor.Id&&v.Kind==VehicleKind.Bus);
                if(!bus&&!(traffic.AllowTerminalRoadYield&&actor.TerminalStop))continue;
                float yaw=actor.RoadYield?actor.YieldReturnYaw:actor.Yaw;var forward=new Vector2(Mathf.Sin(yaw*Mathf.Deg2Rad),Mathf.Cos(yaw*Mathf.Deg2Rad));var delta=actor.Position-at;
                float distance=Vector2.Dot(delta,direction);
                if(state.Industry!=null&&distance>Vector2.Dot(toward,direction)+2.2f)continue;
                if(Vector2.Dot(forward,direction)>.95f&&distance>.5f&&Mathf.Abs(delta.x*direction.y-delta.y*direction.x)<2.2f&&delta.sqrMagnitude<2304){if(bus)busAhead=true;else{stopAhead=true;if(distance<nearestStop||distance==nearestStop&&(stopLeader==0||actor.Id<stopLeader)){nearestStop=distance;stopLeader=actor.Id;}}}
            }
            if(stopAhead&&!busAhead)
            {
                // Keep the future entry clear while the completed leading body
                // finds a shoulder. A held follower has a temporary zero-distance
                // goal, so it requests this room through the yard scheduler.
                traffic.ReserveRoadEntry(requester,Position(gate.Access),true,includeYard:true);traffic.RequestTerminalRoadRoom(requester,stopLeader);
            }
            return busAhead||stopAhead;
        }

        private bool EnteredStationArrival(FreightModelView view,long facility)
        {
            if(state.Town==null||view.PhysicalFacility!=0||view.RoadPath.Count==0||!freightParking.TryGetValue(facility,out var parking))return false;
            var head=view.RoadPath.Peek();if(!head.Arrival||head.Facility!=facility||!NeedsManoeuvre(view,head))return false;
            // Generic road samples can already refer to a future arrival.
            // A parking approach carries its bay slot; a through road does not.
            if(!head.Bay&&(head.Linear||head.BaySlot<0))return false;
            var offset=view.Root.transform.position-Position(FreightBuilding(facility).Access);offset.y=0;
            float depth=Vector3.Dot(offset,parking.Outward),side=Vector3.Dot(offset,parking.Side);
            return depth>2.5f&&depth<parking.Row+3.5f&&side>-3.5f&&side<5+(FreightRules.RoadBays-1)*2.25f+3.5f;
        }

        private void ScheduleStationManoeuvres()
        {
            traffic.ClearRoadEntries();
            foreach(var pair in freightObjects.Where(p=>p.Value.YieldFromBay>=0))
            {
                var view=pair.Value;long facility=view.PhysicalFacility;var actor=traffic.Agents.FirstOrDefault(a=>a.Id==pair.Key);if(actor==null)continue;
                if(actor.RoadYield)
                {
                    if((actor.Position-actor.YieldSpot).sqrMagnitude>.04f||Mathf.Abs(Mathf.DeltaAngle(actor.Yaw,actor.YieldReturnYaw))>2)continue;
                    view.PhysicalBay=view.YieldToBay;
                    if(stationViewLeases.TryGetValue(facility,out var own)&&own.Carrier==pair.Key)stationViewLeases.Remove(facility);
                    bool pending=freightObjects.Any(p=>p.Key!=pair.Key&&p.Value.RoadPath.Any(pose=>pose.Bay&&pose.Arrival&&pose.Facility==facility&&pose.BaySlot==view.YieldFromBay));
                    bool occupied=freightObjects.Any(p=>p.Key!=pair.Key&&p.Value.Road&&p.Value.PhysicalFacility==facility&&p.Value.PhysicalBay==view.YieldFromBay);
                    if(!pending&&!occupied&&!stationViewLeases.ContainsKey(facility))
                    {stationViewLeases[facility]=new StationViewLease{Carrier=pair.Key,Arrival=true};traffic.ReturnTerminalParkingYield(pair.Key);}
                }
                else if(Vector3.Distance(view.Root.transform.position,view.Target)<.2f&&Quaternion.Angle(view.Root.transform.rotation,view.Heading)<2)
                {
                    view.PhysicalBay=view.YieldFromBay;view.YieldFromBay=view.YieldToBay=-1;
                    if(stationViewLeases.TryGetValue(facility,out var own)&&own.Carrier==pair.Key)stationViewLeases.Remove(facility);
                }
            }
            foreach(long facility in stationViewLeases.Keys.ToArray())
            {
                var lease=stationViewLeases[facility];
                if(!freightObjects.TryGetValue(lease.Carrier,out var view)){stationViewLeases.Remove(facility);continue;}
                if(lease.Arrival)
                {
                    var head=view.RoadPath.Count==0?null:view.RoadPath.Peek();
                    if(state.Town!=null)
                    {
                        lease.Committed|=EnteredStationArrival(view,facility);
                        // Once a body has left the road, finish its admitted
                        // arrival before a later road queue can take the yard.
                        if(lease.Committed)continue;
                        if(freightObjects.Any(p=>p.Key!=lease.Carrier&&p.Value.Road&&EnteredStationArrival(p.Value,facility)))
                        {stationViewLeases.Remove(facility);continue;}
                        // A future arrival can own the yard while backing towards
                        // a pose already occupied by another held arrival. Hand
                        // its unused admission to that actual blocker, preserving
                        // all queued operations and real collision protection.
                        var blocking=freightObjects.Where(p=>p.Key!=lease.Carrier&&view.PhysicalFacility==0&&head!=null&&head.Arrival&&head.Facility==facility&&NeedsManoeuvre(view,head)&&
                            p.Value.Road&&p.Value.Held&&p.Value.PhysicalFacility==0&&p.Value.RoadPath.Count>0&&
                            p.Value.RoadPath.Peek().Arrival&&p.Value.RoadPath.Peek().Facility==facility&&NeedsManoeuvre(p.Value,p.Value.RoadPath.Peek())&&
                            traffic.StoppedArrivalBlockedBy(lease.Carrier,p.Key)&&
                            !freightObjects.Any(o=>o.Key!=p.Key&&o.Value.Road&&o.Value.PhysicalFacility==facility&&o.Value.PhysicalBay==p.Value.RoadPath.First(q=>q.Bay&&q.Arrival&&q.Facility==facility).BaySlot)).OrderBy(p=>p.Value.WaitOrder).ThenBy(p=>p.Key).FirstOrDefault();
                        if(blocking.Value!=null)
                        {stationViewLeases[facility]=new StationViewLease{Carrier=blocking.Key,Arrival=true};continue;}
                    }
                    // The bus shares the gate approach but has no freight yard
                    // lease of its own. A future truck must not trap the actual
                    // leading bus (or a terminal stop making room for it).
                    if(TownGateLeader(view,head)){stationViewLeases.Remove(facility);continue;}
                    // A future Core parking event can arrive before the visual queue.
                    // Before leaving the approach, give the actual leading body its turn.
                    if(state.Town!=null&&view.PhysicalFacility==0&&head!=null&&head.Arrival&&head.Linear)
                    {
                        var direction=head.Heading*Vector3.forward;direction.y=0;direction.Normalize();
                        bool leader=freightObjects.Any(p=>p.Key!=lease.Carrier&&p.Value.Road&&p.Value.PhysicalFacility==0&&p.Value.RoadPath.Count>0&&
                            p.Value.RoadPath.Peek().Arrival&&p.Value.RoadPath.Peek().Facility==facility&&NeedsManoeuvre(p.Value,p.Value.RoadPath.Peek())&&
                            Vector3.Dot(p.Value.Root.transform.forward,direction)>.95f&&Vector3.Dot(p.Value.Root.transform.position-view.Root.transform.position,direction)>.5f&&
                            Vector3.Cross(p.Value.Root.transform.position-view.Root.transform.position,direction).magnitude<2.2f);
                        if(leader)stationViewLeases.Remove(facility);
                    }
                    continue;
                }
                var site=FreightBuilding(facility);var offset=view.Root.transform.position-Position(site.Access);offset.y=0;
                if(state.Industry!=null&&traffic.AllowTerminalRoadYield)
                {
                    // A parked cab can straddle another bay's reversing leg.
                    // The departing cab keeps the lease while that obstacle uses a free bay.
                    var blocker=freightObjects.FirstOrDefault(p=>p.Key!=lease.Carrier&&p.Value.PhysicalFacility==facility&&
                        p.Value.PhysicalBay>=0&&p.Value.RoadPath.Count==0&&p.Value.YieldFromBay<0&&traffic.DepartureBlockedByParkedTruck(lease.Carrier,p.Key));
                    if(blocker.Value!=null)TryClearParkedBay(facility,blocker.Key,blocker.Value,allowApron:true);
                }
                // The aligned road body keeps its junction/body protection. Release
                // the yard before downstream queuing can form a circular wait.
                if(Vector3.Dot(offset,lease.Direction)>2.5f && Vector3.Cross(offset,lease.Direction).magnitude<2.2f &&
                    Quaternion.Angle(view.Root.transform.rotation,Quaternion.LookRotation(lease.Direction))<3)
                {view.ReleasedDeparture=facility;stationViewLeases.Remove(facility);}
            }
            if(state.Town!=null)foreach(var entry in stationViewLeases)
                traffic.ReserveRoadEntry(entry.Value.Carrier,Position(FreightBuilding(entry.Key).Access),true,roadAxis:StationRoadAxis(entry.Key));
            foreach(var pair in freightObjects.Where(p=>p.Value.Road))
            {
                var view=pair.Value;var pose=view.RoadPath.Count==0?null:view.RoadPath.Peek();
                if(!NeedsManoeuvre(view,pose))
                {view.WaitingFacility=0;continue;}
                if(stationViewLeases.TryGetValue(pose.Facility,out var owner)&&owner.Carrier==pair.Key){view.WaitingFacility=0;continue;}
                if(view.WaitingFacility!=pose.Facility){view.WaitingFacility=pose.Facility;view.WaitOrder=++stationViewSequence;}
            }
            foreach(var pair in freightObjects.Where(p=>p.Value.Road&&p.Value.WaitingFacility!=0)
                .OrderByDescending(p=>EnteredStationArrival(p.Value,p.Value.WaitingFacility)).ThenBy(p=>p.Value.WaitOrder).ThenBy(p=>p.Key))
            {
                var view=pair.Value;var pose=view.RoadPath.Peek();long facility=pose.Facility;
                if(stationViewLeases.ContainsKey(facility))continue;
                if(!EnteredStationArrival(view,facility)&&TownGateLeader(view,pose))continue;
                Vector3 direction=Vector3.zero;
                if(pose.Arrival)
                {
                    var bay=view.RoadPath.FirstOrDefault(p=>p.Bay&&p.Facility==facility);
                    if(bay==null||bay.BaySlot<0)continue;
                    var occupied=freightObjects.FirstOrDefault(p=>p.Key!=pair.Key&&p.Value.Road&&p.Value.PhysicalFacility==facility&&p.Value.PhysicalBay==bay.BaySlot);
                    if(occupied.Value!=null)
                    {
                        var stopped=occupied.Value;
                        if(traffic.AllowTerminalRoadYield&&stopped.RoadPath.Count==0&&stopped.YieldFromBay<0&&TryClearParkedBay(facility,occupied.Key,stopped))
                            stationViewLeases[facility]=new StationViewLease{Carrier=occupied.Key,Arrival=true};
                        continue;
                    }
                }
                else
                {
                    var road=view.RoadPath.FirstOrDefault(p=>p.Facility==facility&&!p.Arrival&&p.Linear);
                    if(road==null)continue;
                    direction=road.Heading*Vector3.forward;direction.y=0;direction.Normalize();
                }
                if(state.Town!=null&&!traffic.ReserveRoadEntry(pair.Key,Position(FreightBuilding(facility).Access),
                    existing:!pose.Arrival||EnteredStationArrival(view,facility),roadAxis:StationRoadAxis(facility),acceptOccupant:state.Industry!=null))continue;
                stationViewLeases[facility]=new StationViewLease{Carrier=pair.Key,Arrival=pose.Arrival,Committed=EnteredStationArrival(view,facility),Direction=direction};view.WaitingFacility=0;
            }
        }
        private bool TryClearParkedBay(long facility,long carrier,FreightModelView view,bool allowApron=false)
        {
            if(!freightParking.TryGetValue(facility,out var parking))return false;
            var site=state.Buildings.Single(b=>b.Id==facility);
            foreach(int slot in Enumerable.Range(0,FreightRules.RoadBays).Where(slot=>slot!=view.PhysicalBay&&
                !freightObjects.Any(p=>p.Value.Road&&p.Value.PhysicalFacility==facility&&(p.Value.PhysicalBay==slot||p.Value.YieldToBay==slot)))
                .OrderBy(slot=>freightObjects.Sum(p=>p.Value.RoadPath.Count(pose=>pose.Bay&&pose.Arrival&&pose.Facility==facility&&pose.BaySlot==slot)))
                .ThenBy(slot=>Math.Abs(slot-view.PhysicalBay)))
            {
                var position=Position(site.Access)+parking.Side*(5+slot*2.25f)+parking.Outward*parking.Row;
                if(!traffic.TryTerminalParkingYield(carrier,position))continue;
                view.YieldFromBay=view.PhysicalBay;view.YieldToBay=slot;return true;
            }
            if(!allowApron||freightObjects.Any(p=>p.Value.PhysicalFacility==facility&&p.Value.YieldToBay==FreightRules.RoadBays))return false;
            // A full yard can still clear the reversing corridor using an
            // unoccupied pose past the outer bay. It must pass the same
            // endpoint and full manoeuvre checks as a regular parking yield.
            var apron=Position(site.Access)+parking.Side*(5+FreightRules.RoadBays*2.25f)+parking.Outward*parking.Row;
            if(!traffic.TryTerminalParkingYield(carrier,apron))return false;
            view.YieldFromBay=view.PhysicalBay;view.YieldToBay=FreightRules.RoadBays;return true;
        }
        private static bool RoadPoseReached(Transform actor,FreightModelView.RoadPose pose)
        {
            var a=actor.position;var b=pose.Position;
            float angle=Quaternion.Angle(actor.rotation,pose.Heading);
            return new Vector2(a.x-b.x,a.z-b.z).sqrMagnitude<.0016f && angle<2;
        }

#if UNITY_EDITOR || VL_INTERNAL_BUILD
        public sealed class FreightPoseGap
        {
            public long Id;
            public float Root, Wagon;
            public int RoadPoints,RailPoints;
            public long CoalescedEmptyLoops;
            public bool Held;
            public long PhysicalFacility,HeadFacility,ManoeuvreOwner;
            public int PhysicalBay;
            public bool Arrival;
            public bool EnteredYard,CommittedLease;
            public int YieldFromBay,YieldToBay;
        }
        public FreightPoseGap[] FreightPoseGaps()=>freightObjects.Where(x=>x.Value.Wheels!=null).Select(x=>new FreightPoseGap{
            Id=x.Key,Root=Vector3.Distance(x.Value.Root.transform.position,x.Value.Target),
            Wagon=x.Value.Wagon==null?0:Vector3.Distance(x.Value.Wagon.position,x.Value.WagonTarget),RoadPoints=x.Value.RoadPath.Count,
            RailPoints=x.Value.RailPath.Count,CoalescedEmptyLoops=x.Value.CoalescedEmptyLoops,Held=x.Value.Held,PhysicalFacility=x.Value.PhysicalFacility,
            PhysicalBay=x.Value.PhysicalBay,HeadFacility=x.Value.RoadPath.Count==0?0:x.Value.RoadPath.Peek().Facility,
            Arrival=x.Value.RoadPath.Count>0&&x.Value.RoadPath.Peek().Arrival,
            EnteredYard=x.Value.RoadPath.Count>0&&EnteredStationArrival(x.Value,x.Value.RoadPath.Peek().Facility),
            CommittedLease=x.Value.RoadPath.Count>0&&stationViewLeases.TryGetValue(x.Value.RoadPath.Peek().Facility,out var committed)&&committed.Carrier==x.Key&&committed.Committed,
            YieldFromBay=x.Value.YieldFromBay,YieldToBay=x.Value.YieldToBay,
            ManoeuvreOwner=x.Value.RoadPath.Count>0&&stationViewLeases.TryGetValue(x.Value.RoadPath.Peek().Facility,out var lease)?lease.Carrier:0}).ToArray();
        public object[] FreightParkingDiagnostics()=>freightParking.OrderBy(p=>p.Key).Select(p=>(object)new{facility=p.Key,row=p.Value.Row,outward=transform.InverseTransformDirection(p.Value.Outward).ToString("F4"),side=transform.InverseTransformDirection(p.Value.Side).ToString("F4")}).ToArray();
#endif

        private void SetFreightQuality(bool low)
        {
            if(state?.Freight==null)return;
            PresentFreight(false);
            foreach(var model in freightObjects.Values)
            {
                var group=model.Root.GetComponent<LODGroup>();
                if(group!=null)group.ForceLOD(low?1:-1);
            }
        }

        private readonly Dictionary<MeshFilter,Mesh> directOriginalMeshes=new Dictionary<MeshFilter,Mesh>();
        private float nextDirectHighUpdate;

        private void RestoreDirectMeshes()
        {
            foreach(var record in directOriginalMeshes)
                if(record.Key!=null)record.Key.sharedMesh=record.Value;
            directOriginalMeshes.Clear();
        }

        private void ForgetDirectMeshes(MeshFilter[] filters)
        {
            if(filters==null)return;
            foreach(var filter in filters)directOriginalMeshes.Remove(filter);
        }

        private void UpdateDirectHighMeshes()
        {
            if(!highProfile||viewCamera==null||Time.unscaledTime<nextDirectHighUpdate)return;
            nextDirectHighUpdate=Time.unscaledTime+.25f;
            Vector3 eye=viewCamera.transform.position;
            foreach(var view in freightObjects.Values)
            {
                bool close=(view.Root.transform.position-eye).sqrMagnitude<HighDistanceSquared;
                if(close&&view.HighFilters==null)view.HighFilters=DirectHighFilters(view.Root);
                SetDirectMeshes(view.HighFilters,close);
            }

            foreach(var obj in entities.Values)
            {
                var geometry=obj.GetComponent<VisualGeometry>();
                if(geometry.ModelName=="Road"||geometry.ModelName.StartsWith("Worker",StringComparison.Ordinal)||
                    state.Town!=null&&!Actor(geometry))continue;
                UpdateDirectEntity(obj,eye);
            }
            foreach(var obj in menuScenery)UpdateDirectEntity(obj,eye);
        }

        private void UpdateDirectEntity(GameObject obj,Vector3 eye)
        {
            bool close=(obj.transform.position-eye).sqrMagnitude<HighDistanceSquared;
            if(!directHighFilters.TryGetValue(obj,out var filters))
            {
                if(!close)return;
                filters=DirectHighFilters(obj);
                directHighFilters.Add(obj,filters);
            }
            SetDirectMeshes(filters,close);
        }

        private static MeshFilter[] DirectHighFilters(GameObject root)=>root.GetComponentsInChildren<MeshFilter>(true)
            .Where(filter=>filter.name!="Cargo"&&filter.name!="Physical cargo"&&filter.name!="Unloading boards").ToArray();

        private void SetDirectMeshes(MeshFilter[] filters,bool close)
        {
            if(filters==null)return;
            foreach(var filter in filters)
            {
                if(filter==null)continue;
                if(!close)
                {
                    if(!directOriginalMeshes.TryGetValue(filter,out Mesh baseline))continue;
                    filter.sharedMesh=baseline;
                    directOriginalMeshes.Remove(filter);
                    continue;
                }
                if(directOriginalMeshes.ContainsKey(filter))continue;
                Mesh original=filter.sharedMesh,detailed=highDetail.Select(original);
                if(detailed==original)continue;
                directOriginalMeshes.Add(filter,original);
                filter.sharedMesh=detailed;
            }
        }

        private void IncludeFreightScenery()
        {
            occupiedScenery.UnionWith(freightOccupied);
        }

        public void PreviewFreight(IReadOnlyList<CellPos> points, bool valid, IReadOnlyList<CellPos> footprint=null)
        {
            if (points == null)
            {
                if (freightPreview != null) freightPreview.SetActive(false);
                return;
            }
            if (freightPreview == null)
            {
                freightPreview = new GameObject("Freight placement", typeof(LineRenderer));
                freightPreview.transform.SetParent(transform, false);
                freightPreviewLine = freightPreview.GetComponent<LineRenderer>();
                var material = new Material(routeMaterial);
                createdMaterials.Add(material);
                freightPreviewLine.sharedMaterial = material;
                freightPreviewLine.widthMultiplier = .19f;
                freightPreviewLine.numCapVertices = 3;
                freightPreviewLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            freightPreview.SetActive(true);
            Color colour = valid ? new Color(.3f, .86f, .78f) : new Color(.96f, .36f, .29f);
            freightPreviewLine.sharedMaterial.color = colour;
            int cells=footprint?.Count??0;
            while(freightFootprintLines.Count<cells)
            {
                var cellLine=new GameObject("Station reserved cell",typeof(LineRenderer)).GetComponent<LineRenderer>();
                cellLine.transform.SetParent(freightPreview.transform,false);
                cellLine.sharedMaterial=freightPreviewLine.sharedMaterial;
                cellLine.widthMultiplier=.11f;cellLine.loop=true;cellLine.positionCount=4;
                cellLine.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                freightFootprintLines.Add(cellLine);
            }
            for(int i=0;i<freightFootprintLines.Count;i++)
            {
                var line=freightFootprintLines[i];line.gameObject.SetActive(i<cells);
                if(i>=cells)continue;
                var center=Position(footprint[i])+Vector3.up*.35f;
                line.SetPositions(new[]{center+Offset(new Vector3(-1.95f,0,-1.95f)),center+Offset(new Vector3(-1.95f,0,1.95f)),
                    center+Offset(new Vector3(1.95f,0,1.95f)),center+Offset(new Vector3(1.95f,0,-1.95f))});
            }
            var path = points.Select(x => Position(x) + Vector3.up * .35f).ToList();
            if (path.Count == 1)
            {
                var p = path[0];
                path.Clear();
                foreach (var x in new[] { new Vector3(-1.8f, 0, -1.8f), new Vector3(-1.8f, 0, 1.8f),
                    new Vector3(1.8f, 0, 1.8f), new Vector3(1.8f, 0, -1.8f), new Vector3(-1.8f, 0, -1.8f) })
                    path.Add(p + Offset(x));
            }
            freightPreviewLine.positionCount = path.Count;
            freightPreviewLine.SetPositions(path.ToArray());
        }
    }
}
