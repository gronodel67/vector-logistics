using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        private GameObject fireOutline;
        private Material fireOutlineMaterial;
        private Mesh fireOutlineMesh;
        private CellPos outlinedFireCenter;
        private RegionalEventPhase outlinedFirePhase;
        private long outlinedGraphVersion;
        private readonly List<Vector3> fireSources = new List<Vector3>(11);
        private ForestFireView fireEffects;
        private long fireEffectsId, fireEffectsGraph;
        private int fireEffectsQuality=-1;
        private bool fireEffectsEmbers,fireEffectsUnavailable;

        private void UpdateForestFire(float motion)
        {
            if(fireEffectsUnavailable)return;
            var fire=state?.Events?.Fire;
            if(!EventRules.Active(fire))
            {
                if(fireEffects!=null&&fireEffects.gameObject.activeSelf)fireEffects.gameObject.SetActive(false);
                return;
            }
            if(fireEffects==null)
            {
                var root=new GameObject("Forest fire effects");
                root.transform.SetParent(transform,false);
                fireEffects=root.AddComponent<ForestFireView>();
                if(!fireEffects.Initialize())
                {
                    Destroy(root);
                    fireEffects=null;
                    fireEffectsUnavailable=true;
                    return;
                }
            }
            if(!fireEffects.gameObject.activeSelf)fireEffects.gameObject.SetActive(true);
            if(fireEffectsId!=fire.Id||fireEffectsGraph!=state.GraphVersion)
            {
                FindFireSources(fire);
                fireEffectsId=fire.Id;
                fireEffectsGraph=state.GraphVersion;
                fireEffectsQuality=-1;
            }
            int quality=ultraCatalog!=null?3:LowProfile?0:highProfile?2:1;
            bool embers=quality>0&&motion>=1;
            if(quality!=fireEffectsQuality||embers!=fireEffectsEmbers)
            {
                fireEffects.SetSources(fireSources,quality,embers,unchecked((int)state.Seed+(int)fire.Id));
                fireEffectsQuality=quality;
                fireEffectsEmbers=embers;
            }
            float progress=fire.Phase==RegionalEventPhase.Containment?Mathf.Clamp01(
                (fire.EndTick-state.Tick)/(float)(presentationConfig.Events.FireDuration-presentationConfig.Events.FireContainment)):1;
            float flame=Mathf.Lerp(.14f,1,Mathf.Pow(progress,1.7f));
            if(quality==3&&fire.Phase==RegionalEventPhase.Containment)
                flame*=Mathf.SmoothStep(0,1,Mathf.Clamp01(progress*2.4f));
            float smoke=Mathf.Lerp(.20f,1,progress);
            fireEffects.Frame(flame,smoke,motion);
        }

        private void FindFireSources(RegionalEvent fire)
        {
            fireSources.Clear();
            int radius=EventRules.FireRadius;
            var deposit=state.Industry.Deposits.Find(item=>item.Id==fire.TargetId);
            var focus=deposit?.Origin??fire.Center;
            var occupied=new HashSet<CellPos>();
            foreach(var building in state.Buildings)
            {
                if(building.Stage==Stage.Cancelled)continue;
                occupied.Add(building.Origin);
                occupied.Add(building.Access);
                if(building.Kind!=BuildingKind.Gate&&building.Kind!=BuildingKind.RecoveryCache)
                    occupied.UnionWith(PlacementValidator.Footprint(presentationConfig,building.Kind,building.Origin,building.Rotation));
            }
            var candidates=new List<(CellPos cell,float rank,uint seed)>(49);
            for(int z=fire.Center.Y-radius;z<=fire.Center.Y+radius;z++)
            for(int x=fire.Center.X-radius;x<=fire.Center.X+radius;x++)
            {
                var cell=new CellPos(x,z);
                if(!state.InBounds(cell)||occupied.Contains(cell))continue;
                var surface=state.Cells[state.Index(cell)].Surface;
                if(surface!=Surface.Forest&&surface!=Surface.Ground)continue;
                if(state.Roads.Any(road=>FreightGraph.OnSegment(road.A,road.B,cell))||
                    state.Freight.Links.Any(link=>FreightGraph.OnSegment(link.A,link.B,cell)))continue;
                uint seed=unchecked((uint)(x*374761393+z*668265263)^state.Seed^(uint)fire.Id);
                float rank=(surface==Surface.Forest?0:1.4f)+
                    .085f*(Mathf.Abs(x-focus.X)+Mathf.Abs(z-focus.Y))+.76f*ForestFireView.Noise(seed);
                candidates.Add((cell,rank,seed));
            }
            candidates.Sort((a,b)=>a.rank==b.rank?a.cell.CompareTo(b.cell):a.rank.CompareTo(b.rank));
            var sites=new List<CellPos>(11);
            foreach(var candidate in candidates)
            {
                var cell=candidate.cell;
                if(sites.Any(site=>Mathf.Abs(site.X-cell.X)+Mathf.Abs(site.Y-cell.Y)<2))continue;
                sites.Add(cell);
                var jitter=new Vector3(ForestFireView.Noise(candidate.seed)-.5f,0,ForestFireView.Noise(candidate.seed+1)-.5f);
                var position=LocalPoint(new Vector3(4*cell.X,0,4*cell.Y)+jitter*1.55f);
                position.y=GroundHeight(position)+.08f;
                fireSources.Add(position);
                if(fireSources.Count==11)break;
            }
        }

        private void UpdateFireOutline()
        {
            var fire = state?.Events?.Fire;
            bool visible = fire != null && (fire.Phase == RegionalEventPhase.Warning || EventRules.Active(fire));
            if (fireOutline != null && (!visible || !fire.Center.Equals(outlinedFireCenter) || fire.Phase != outlinedFirePhase ||
                EventRules.Active(fire) && outlinedGraphVersion != state.GraphVersion))
            {
                fireOutline.SetActive(false);
                Destroy(fireOutline);
                Destroy(fireOutlineMesh);
                fireOutline = null;
                fireOutlineMesh = null;
            }
            if (!visible || fireOutline != null || routeMaterial == null) return;
            outlinedFireCenter = fire.Center;
            outlinedFirePhase = fire.Phase;
            outlinedGraphVersion = state.GraphVersion;
            fireOutline = new GameObject("Forest fire boundary", typeof(MeshFilter), typeof(MeshRenderer));
            fireOutline.transform.SetParent(transform, false);
            if (fireOutlineMaterial == null)
            {
                fireOutlineMaterial = new Material(routeMaterial);
                createdMaterials.Add(fireOutlineMaterial);
            }
            fireOutlineMaterial.color = fire.Phase == RegionalEventPhase.Warning ? UiTheme.Accent : UiTheme.Coral;
            var renderer = fireOutline.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = fireOutlineMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            int radius = EventRules.FireRadius;
            for (int side = 0; side < 4; side++)
            for (int index = -radius; index <= radius; index++)
            {
                var point = new CellPos(fire.Center.X + (side < 2 ? index : side == 2 ? -radius : radius),
                    fire.Center.Y + (side >= 2 ? index : side == 0 ? -radius : radius));
                var across = side < 2 ? Vector3.right : Vector3.forward;
                var edge = side < 2 ? Vector3.forward : Vector3.right;
                edge *= (side % 2 == 0 ? -2 : 2);
                float half = fire.Phase == RegionalEventPhase.Warning ? 1.1f : 2.03f;
                Strip(point, edge, across, half, fire.Phase == RegionalEventPhase.Containment ? .10f : .14f);
            }
            if (EventRules.Active(fire))
            {
                var closed = state.Roads.Select(link => (link.A, link.B))
                    .Concat(state.Freight.Links.Select(link => (link.A, link.B)))
                    .Where(link => EventRules.ClosedLink(state, link.A, link.B))
                    .Select(link => new CellPos(
                        Mathf.Clamp((link.A.X + link.B.X) / 2, fire.Center.X - radius, fire.Center.X + radius),
                        Mathf.Clamp((link.A.Y + link.B.Y) / 2, fire.Center.Y - radius, fire.Center.Y + radius)))
                    .Distinct();
                foreach (var point in closed)
                {
                    Strip(point, Vector3.zero, new Vector3(1, 0, 1).normalized, .68f, .13f);
                    Strip(point, Vector3.zero, new Vector3(1, 0, -1).normalized, .68f, .13f);
                }
            }
            fireOutlineMesh = new Mesh { name = "Fire perimeter and closed links" };
            fireOutlineMesh.SetVertices(vertices);
            fireOutlineMesh.SetTriangles(triangles, 0);
            fireOutline.GetComponent<MeshFilter>().sharedMesh = fireOutlineMesh;

            void Strip(CellPos point, Vector3 offset, Vector3 direction, float halfLength, float halfWidth)
            {
                Vector3 center = fireOutline.transform.InverseTransformPoint(Position(point) + Offset(offset) + Vector3.up * .42f);
                var along = direction * halfLength;
                var across = new Vector3(-direction.z, 0, direction.x) * halfWidth;
                int first = vertices.Count;
                vertices.Add(center - along - across);
                vertices.Add(center - along + across);
                vertices.Add(center + along + across);
                vertices.Add(center + along - across);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
            }
        }
    }
}
