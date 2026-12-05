using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    [Serializable]
    public sealed class UltraVisual
    {
        public string VisualId;
        public GameObject Prefab;
        public bool Humanoid;
    }

    public sealed class UltraCatalog : ScriptableObject
    {
        internal const string HarborCrane="scenery.HarborCrane.Default.Visible";
        internal const string HarborVessel="scenery.HarborVessel.Default.Visible";
        public static readonly string[] RequiredVisualIds=BuildRequiredVisualIds();
        public string Version;
        public bool Pilot;
        public UniversalRenderPipelineAsset Pipeline;
        public VolumeProfile PostProcessing;
        public ShaderVariantCollection ShaderVariants;
        public UltraVisual[] Visuals;
        private Dictionary<string,UltraVisual> index;

        public void Validate(string version,bool allowPilot)
        {
            if(string.IsNullOrWhiteSpace(Version)||Version!=version||(Pilot&&!allowPilot)||
                Pipeline==null||PostProcessing==null||Visuals==null||Visuals.Length==0)
                throw new InvalidOperationException("Invalid Ultra catalog");

            var found=new Dictionary<string,UltraVisual>(StringComparer.Ordinal);
            foreach(var visual in Visuals)
            {
                if(visual==null||string.IsNullOrWhiteSpace(visual.VisualId)||visual.Prefab==null||
                    !found.TryAdd(visual.VisualId,visual))
                    throw new InvalidOperationException("Incomplete or duplicate Ultra visual");
                ValidateVisual(visual);
            }
            index=found;
            if(!HasRequiredVisuals(out string missing))
                throw new InvalidOperationException("Missing required Ultra visual: "+missing);
            if(found.ContainsKey(HarborCrane)!=found.ContainsKey(HarborVessel))
                throw new InvalidOperationException("Incomplete Ultra harbor");
        }

        public bool TryGet(string id,out UltraVisual visual)
        {
            if(index!=null)return index.TryGetValue(id,out visual);
            visual=null;
            return false;
        }

        public bool HasRequiredVisuals(out string missingKey)
        {
            if(index==null)
            {
                missingKey=RequiredVisualIds[0];
                return false;
            }
            foreach(string key in RequiredVisualIds)
            {
                if(!index.ContainsKey(key))
                {
                    missingKey=key;
                    return false;
                }
            }
            missingKey=null;
            return true;
        }

        private static string[] BuildRequiredVisualIds()
        {
            var ids=new List<string>(97)
            {
                WildlifeRig.Crow,
                WildlifeRig.Deer,
                "building.Camp.Default.Ready",
                "building.Warehouse.Default.Ready",
                "building.Bunkhouse.Default.Ready",
                "building.Mine.Default.Ready",
                "building.Steelworks.Default.Ready",
                "building.Gate.Default.Ready",
                "building.RecoveryCache.Default.Ready",
                "building.FreightStation.Default.Ready",
                "building.TrackWorks.Default.Ready",
                "building.Residence.Default.Ready",
                "building.Canteen.Default.Ready",
                "building.Shop.Default.Ready",
                "building.Clinic.Default.Ready",
                "building.CoalMine.Default.Ready",
                "building.LoggingCamp.Default.Ready",
                "building.OilField.Default.Ready",
                "building.Sawmill.Default.Ready",
                "building.Refinery.Default.Ready",
                "building.PartsPlant.Default.Ready",
                "building.FurnitureFactory.Default.Ready",
                "building.ChemicalPlant.Default.Ready",
                "stage.Foundation.Default.Visible",
                "stage.SteelFrame.Default.Visible",
                "vehicle.Truck.Body.Visible",
                "vehicle.Machine.Body.Visible",
                "vehicle.Bus.Body.Visible",
                "deposit.IronOre.Default.Visible",
                "deposit.Coal.Default.Visible",
                "deposit.CrudeOil.Default.Visible",
                "deposit.Timber.Default.Visible",
                "freight.Truck.Cab.Visible",
                "freight.Truck.Bed.Visible",
                "freight.DumpTruck.Bed.Visible",
                "freight.Train.Cab.Visible",
                "freight.Train.Bed.Visible",
                "prefab.Wheel.Road.Visible",
                "prefab.Wheel.Rail.Visible",
                "network.TrackSurface.Default.Visible",
                "network.RoadSurface.Default.Visible",
                "network.RoadJunction.Default.Visible",
                "network.BridgeSide.Default.Visible",
                "network.BridgeAbutment.Default.Visible",
                "network.BridgePier.Default.Visible",
                "network.ClosingLink.Default.Visible",
                "network.SidingMarker.Default.Visible",
                "prefab.Machinery.ExhaustFan.Ready",
                "prefab.Machinery.SheaveWheel.Ready",
                "person.Prop.Hammer.Visible",
                "person.Prop.Wrench.Visible",
                "person.Prop.Satchel.Visible",
                "prefab.Tree.Default.Visible",
                "prefab.TreeBroad.Default.Visible",
                "prefab.TreePine.Default.Visible",
                "prefab.TreeLarch.Default.Visible",
                "prefab.TreeAspen.Default.Visible",
                "prefab.TreeWillow.Default.Visible",
                "prefab.RockA.Default.Visible",
                "prefab.RockB.Default.Visible",
                "prefab.RockC.Default.Visible",
                "prefab.Grass.Default.Visible",
                "prefab.DryGrass.Default.Visible",
                "prefab.Clover.Default.Visible",
                "prefab.Fern.Default.Visible",
                "prefab.Flowers.Default.Visible",
                "prefab.Reeds.Default.Visible",
                "prefab.Shrub.Default.Visible",
                "prefab.Pebbles.Default.Visible"
            };
            foreach(Resource resource in Enum.GetValues(typeof(Resource)))
                ids.Add($"cargo.{resource}.Stored.Visible");
            foreach(string gender in new[]{"Female","Male"})
                foreach(string variant in new[]{"Pilot","V02","V03","V04","V05","V06","V07","V08"})
                    ids.Add($"person.Worker.{gender}.{variant}");
            return ids.OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        }

        private static void ValidateVisual(UltraVisual visual)
        {
            bool wildlife=WildlifeRig.IsWildlife(visual.VisualId);
            if(wildlife&&(visual.Humanoid||!visual.Prefab.TryGetComponent<WildlifeRig>(out var animal)||!animal.IsReady(visual.VisualId)))
                throw new InvalidOperationException("Ultra wildlife rig: "+visual.VisualId);
            var group=visual.Prefab.GetComponent<LODGroup>();
            var envelope=visual.Prefab.GetComponent<UltraEnvelope>();
            if(group==null||group.lodCount<3||envelope==null||!Positive(envelope.Size.x)||!Positive(envelope.Size.y)||
                !Positive(envelope.Size.z)||visual.Prefab.GetComponentInChildren<Collider>(true)!=null)
                throw new InvalidOperationException("Ultra LOD or collider: "+visual.VisualId);
            float previous=1;
            long previousTriangles=visual.VisualId==WildlifeRig.Crow?5001:8001;
            foreach(var lod in group.GetLODs())
            {
                if(lod.screenRelativeTransitionHeight<0||lod.screenRelativeTransitionHeight>=previous||
                    lod.renderers.Length==0)
                    throw new InvalidOperationException("Ultra LOD thresholds: "+visual.VisualId);
                previous=lod.screenRelativeTransitionHeight;
                long triangles=0;
                foreach(var renderer in lod.renderers)
                {
                    if(renderer==null||!renderer.transform.IsChildOf(visual.Prefab.transform))
                        throw new InvalidOperationException("Ultra LOD renderer: "+visual.VisualId);
                    if(renderer is SkinnedMeshRenderer skinned)
                    {
                        if(skinned.sharedMesh==null)
                            throw new InvalidOperationException("Ultra skinned mesh: "+visual.VisualId);
                        if((visual.Humanoid||wildlife)&&(skinned.rootBone==null||skinned.bones==null||skinned.bones.Length==0||
                            skinned.bones.Any(bone=>bone==null)))
                            throw new InvalidOperationException("Ultra skinned bones: "+visual.VisualId);
                        if(wildlife)
                        {
                            var mesh=skinned.sharedMesh;
                            if(skinned.sharedMaterials.Length<1||skinned.sharedMaterials.Length>2||
                                mesh.bindposes.Length!=skinned.bones.Length||skinned.localBounds.size.x<.3f||
                                skinned.localBounds.size.y<.3f||!skinned.rootBone.IsChildOf(visual.Prefab.transform)||
                                skinned.bones.Any(bone=>!bone.IsChildOf(visual.Prefab.transform)))
                                throw new InvalidOperationException("Ultra wildlife skin: "+visual.VisualId);
                            for(int sub=0;sub<mesh.subMeshCount;sub++)triangles+=mesh.GetIndexCount(sub)/3;
                        }
                    }
                    else if(wildlife||!renderer.TryGetComponent<MeshFilter>(out var filter)||filter.sharedMesh==null)
                        throw new InvalidOperationException("Ultra mesh: "+visual.VisualId);
                    foreach(var material in renderer.sharedMaterials)
                        if(material==null||material.shader==null||!material.shader.isSupported)
                            throw new InvalidOperationException("Ultra shader: "+visual.VisualId);
                }
                if(wildlife&&(triangles==0||triangles>=previousTriangles))
                    throw new InvalidOperationException("Ultra wildlife LOD budget: "+visual.VisualId);
                previousTriangles=triangles;
            }
            if(visual.Humanoid)
            {
                var animator=visual.Prefab.GetComponentInChildren<Animator>(true);
                if(animator==null||animator.avatar==null||!animator.avatar.isHuman||!animator.avatar.isValid||animator.applyRootMotion)
                    throw new InvalidOperationException("Ultra Avatar: "+visual.VisualId);
            }
        }

        private static bool Positive(float value)=>value>0&&!float.IsInfinity(value);
    }
}
