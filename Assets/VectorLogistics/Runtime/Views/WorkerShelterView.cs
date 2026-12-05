using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        private sealed class WorkerShelter
        {
            public long IdleSince,BuildingId;
            public bool Inside;
        }
        private const int ShelterDelayTicks=40;
        private const float EntranceRadius=3.5f;
        private readonly Dictionary<long,WorkerShelter> workerShelters=new Dictionary<long,WorkerShelter>();
        private readonly Dictionary<long,Building> shelterBuildings=new Dictionary<long,Building>();
        private readonly HashSet<long> shelterDepartures=new HashSet<long>();
        private readonly HashSet<long> shelterWorkersSeen=new HashSet<long>();
        private Building campShelter;

        private void PrepareWorkerShelters(bool snap)
        {
            if(snap)workerShelters.Clear();
            shelterDepartures.Clear();
            shelterWorkersSeen.Clear();
            shelterBuildings.Clear();
            campShelter=null;
            foreach(var building in state.Buildings)
            {
                if(building.Stage!=Stage.Ready)continue;
                if(building.Kind==BuildingKind.Camp)campShelter=building;
                if(building.Kind==BuildingKind.Bunkhouse||building.Kind==BuildingKind.Residence)
                    shelterBuildings.Add(building.Id,building);
            }
        }

        private bool ApproachingShelter(long workerId)=>
            workerShelters.TryGetValue(workerId,out var visit)&&visit.BuildingId!=0&&!visit.Inside;

        private bool ApplyWorkerShelter(Worker worker,Quaternion heading,ref Vector3 goal)
        {
            shelterWorkersSeen.Add(worker.Id);
            workerShelters.TryGetValue(worker.Id,out var visit);
            bool idle=(worker.Task==WorkerTask.Idle||worker.Task==WorkerTask.ToHousing)&&
                worker.Motion.Path.Count==0&&worker.Motion.Progress==0&&!viewLots.ContainsKey(worker.InventoryId)&&
                !TownPersonSpawning(worker.Id)&&!TownPersonEnding(worker.Id);
            if(!idle)
            {
                if(visit==null)return false;
                if(visit.Inside&&entities.TryGetValue(worker.Id,out var waiting))
                {
                    if(!traffic.CanLeaveShelter(worker.Id,waiting,heading)){seen.Add(worker.Id);return true;}
                    shelterDepartures.Add(worker.Id);
                }
                workerShelters.Remove(worker.Id);
                return false;
            }

            if(visit==null)
            {
                visit=new WorkerShelter{IdleSince=state.Tick};
                workerShelters.Add(worker.Id,visit);
            }
            if(!shelterBuildings.TryGetValue(worker.HousingId,out var shelter))shelter=campShelter;
            if(shelter==null)return false;

            Vector3 entrance=Position(shelter.Access);
            if(visit.Inside)
            {
                if(visit.BuildingId==shelter.Id){seen.Add(worker.Id);return true;}
                // Keep the last actual exit position when the assigned address changes.
                if(entities.TryGetValue(worker.Id,out var waiting)&&!traffic.CanLeaveShelter(worker.Id,waiting,heading))
                {seen.Add(worker.Id);return true;}
                shelterDepartures.Add(worker.Id);
                visit.Inside=false;
                visit.BuildingId=0;
            }
            if(visit.BuildingId!=shelter.Id)
            {
                if(!worker.Motion.Cell.Equals(shelter.Access)&&state.Tick-visit.IdleSince<ShelterDelayTicks)return false;
                visit.BuildingId=shelter.Id;
            }
            goal=entrance;
            if(entities.TryGetValue(worker.Id,out var obj)&&traffic.TryGetAgent(worker.Id,out var actor)&&
                !actor.GoalUnavailable&&(actor.Position-actor.Goal).sqrMagnitude<.12f&&
                (obj.transform.position-entrance).sqrMagnitude<=EntranceRadius*EntranceRadius)
            {
                visit.Inside=true;
                obj.SetActive(false);
                seen.Add(worker.Id);
                return true;
            }
            return false;
        }

        private void PruneWorkerShelters()
        {
            foreach(long id in workerShelters.Keys.Where(id=>!shelterWorkersSeen.Contains(id)).ToArray())
                workerShelters.Remove(id);
        }
    }
}
