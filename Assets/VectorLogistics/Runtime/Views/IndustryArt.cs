using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using Finish = VectorLogistics.Runtime.FreightArt.Finish;

namespace VectorLogistics.Runtime
{
    internal static class IndustryArt
    {
        public static bool HasModel(BuildingKind kind) => kind >= BuildingKind.CoalMine && kind <= BuildingKind.ChemicalPlant;

        public static Mesh Build(FreightArt art, BuildingKind kind, Stage stage, bool low, out Bounds[] solids)
        {
            var bounds = new List<Bounds>();
            var mesh = art.Mesh($"Industry {kind} {stage} {low}", f => Draw(f, bounds));
            if (bounds.Count == 0) Draw(null, bounds);
            solids = bounds.ToArray();
            return mesh;

            void Draw(FreightArt.Form f, List<Bounds> boxes)
            {
                void Box(Finish finish, float x, float y, float z, float w, float h, float l)
                {
                    f?.Box(finish,x,y,z,w,h,l);
                    if (h > .24f) boxes.Add(new Bounds(new Vector3(x,y,z),new Vector3(w,h,l)));
                }
                void Pipe(Finish finish, float x, float y, float z, float radius, float span)
                {
                    f?.Axle(finish,x,y,z,radius,span,low?6:10);
                    boxes.Add(new Bounds(new Vector3(x,y,z),new Vector3(span,radius*2,radius*2)));
                }

                Box(Finish.Concrete,4,.02f,4,10.6f,.20f,10.6f);
                if (stage != Stage.Ready)
                {
                    float height=stage==Stage.Site?.42f:3f;
                    foreach (float x in new[] { 0f,8f })
                        foreach (float z in new[] { 0f,8f }) Box(Finish.Zinc,x,height*.5f,z,.28f,height,.28f);
                    if (stage == Stage.Frame)
                    {
                        Box(Finish.Slate,4,height,8,8.3f,.28f,.28f);
                        Box(Finish.Slate,0,height,4,.28f,.28f,8.3f);
                        Box(Finish.Slate,8,height,4,.28f,.28f,8.3f);
                    }
                    Box(Finish.Safety,4,.32f,0,2.1f,.55f,.3f);
                    return;
                }

                switch (kind)
                {
                    case BuildingKind.CoalMine:
                        Box(Finish.Slate,4,2,5,7.1f,3.8f,5.8f);
                        Box(Finish.Zinc,4,4.3f,5,7.5f,.55f,6.2f);
                        Box(Finish.Rust,2,5.2f,6,1.4f,4.2f,1.8f);
                        Box(Finish.Slate,2,7.4f,6,2.4f,.5f,2.4f);
                        Box(Finish.Coal,6,.66f,.6f,3.2f,1.2f,2.1f);
                        break;
                    case BuildingKind.LoggingCamp:
                        Box(Finish.Timber,4,1.54f,6,7.2f,2.8f,4.2f);
                        Box(Finish.Enamel,4,3.1f,6,7.8f,.35f,4.8f);
                        for (int n=0;n<(low?2:4);n++) Pipe(Finish.Timber,5.9f,.46f,n*.73f,.37f,5.1f);
                        break;
                    case BuildingKind.OilField:
                        Box(Finish.Slate,3,3.2f,4,1.5f,6.2f,1.5f);
                        Box(Finish.Safety,4.6f,5.8f,4,5.2f,.52f,1.25f);
                        Box(Finish.Rust,7.1f,4.95f,4,.72f,2.1f,1.35f);
                        Pipe(Finish.Slate,6.6f,1.42f,7,1.3f,4.3f);
                        Box(Finish.Paint,1.2f,1.1f,7,2.3f,2,2.1f);
                        break;
                    case BuildingKind.Sawmill:
                        Box(Finish.Ivory,4,1.9f,4.9f,8.4f,3.65f,6.6f);
                        Box(Finish.Enamel,4,3.75f,4.2f,8.8f,.42f,5.4f);
                        Box(Finish.Enamel,4,4.55f,7,8.8f,.55f,2.9f);
                        Box(Finish.Timber,7.25f,.55f,.2f,2.4f,.9f,2.1f);
                        break;
                    case BuildingKind.Refinery:
                        Pipe(Finish.Steel,4,1.6f,4.7f,1.47f,7.5f);
                        Box(Finish.Zinc,1.7f,4.2f,7.5f,1.7f,8.1f,1.55f);
                        Box(Finish.Paint,6.5f,3.2f,7.55f,1.55f,6.2f,1.55f);
                        Box(Finish.Safety,4.1f,5.55f,7.5f,6.6f,.26f,.65f);
                        break;
                    case BuildingKind.PartsPlant:
                        Box(Finish.Paint,4,2.65f,5,8.2f,5.15f,6.8f);
                        Box(Finish.Slate,4,5.37f,5,8.5f,.36f,7.1f);
                        Box(Finish.Zinc,4,4.05f,1.56f,7.2f,.85f,.14f);
                        Box(Finish.Slate,4,1.32f,1.54f,3.05f,2.55f,.15f);
                        break;
                    case BuildingKind.FurnitureFactory:
                        Box(Finish.Ivory,4,1.96f,5,8.1f,3.78f,6.5f);
                        Box(Finish.Timber,4,3.95f,5,8.45f,.42f,6.8f);
                        Box(Finish.Glass,3,2.7f,1.71f,5.3f,.93f,.16f);
                        Box(Finish.Enamel,7.78f,2.55f,3,1.25f,4.9f,2.3f);
                        break;
                    case BuildingKind.ChemicalPlant:
                        Box(Finish.Enamel,3.4f,2.3f,5.3f,5.9f,4.45f,5.6f);
                        Box(Finish.Ivory,3.4f,4.72f,5.3f,6.3f,.48f,6f);
                        Pipe(Finish.Zinc,7.5f,2.12f,4.3f,1.75f,2.25f);
                        Box(Finish.Steel,7.55f,4.0f,6.7f,1.8f,7.8f,1.8f);
                        break;
                }
                Box(Finish.Safety,4,.20f,0,2.3f,.22f,1f);
                if (!low)
                {
                    Box(Finish.Rubber,3.02f,.62f,.06f,.14f,1.08f,.14f);
                    Box(Finish.Rubber,4.98f,.62f,.06f,.14f,1.08f,.14f);
                    Box(Finish.Lamp,4,1.15f,.55f,.45f,.21f,.27f);
                }
            }
        }
    }

    public sealed partial class WorldView
    {
        private GameObject sectorOverlay;

        private void PresentDeposit(long id, CellPos point, Resource resource, bool snap)
        {
            int model=resource==Resource.Timber?18:resource==Resource.Coal || resource==Resource.CrudeOil?16:15;
            var deposit=View(id,model,Position(point)+Vector3.up*.12f,transform.rotation,"deposit",snap);
            var body=deposit.GetComponent<VisualGeometry>().Body;
            float radius=Mathf.Max(Mathf.Abs(body.center.x)+body.extents.x,Mathf.Abs(body.center.z)+body.extents.z);
            deposit.transform.localScale=Vector3.one*(state.Freight==null?2.8f:Mathf.Min(2.8f,1.8f/Mathf.Max(.01f,radius)));
        }

        public void SetSectorOverlay(bool enabled)
        {
            if (sectorOverlay != null) sectorOverlay.SetActive(enabled);
        }

        private void CreateSectorOverlay()
        {
            sectorOverlay=new GameObject("Survey sector boundaries");
            sectorOverlay.transform.SetParent(transform,false);
            var material=new Material(content.BoundaryMaterial){color=UiTheme.Accent};
            createdMaterials.Add(material);
            foreach (var sector in state.Industry.Sectors)
            {
                if (sector.Pads.Length == 0) continue;
                var center=IndustryWorld.Center(sector.Id);
                int x=center.X-IndustryWorld.SectorSize/2,z=center.Y-IndustryWorld.SectorSize/2;
                var line=new GameObject("Survey sector "+sector.Id,typeof(LineRenderer)).GetComponent<LineRenderer>();
                line.transform.SetParent(sectorOverlay.transform,false);
                line.sharedMaterial=material;line.shadowCastingMode=ShadowCastingMode.Off;line.widthMultiplier=.35f;
                var points=new List<Vector3>();
                void Edge(int startX,int startZ,int dx,int dz)
                {
                    for(int i=0;i<IndustryWorld.SectorSize;i+=2)
                    {
                        var at=LocalPoint(new Vector3((startX+i*dx)*4-2,0,(startZ+i*dz)*4-2));
                        at.y=Mathf.Max(WaterLandscape.Level,GroundHeight(at))+.25f;
                        points.Add(at);
                    }
                }
                Edge(x,z,1,0);Edge(x+64,z,0,1);Edge(x+64,z+64,-1,0);Edge(x,z+64,0,-1);
                line.loop=true;line.positionCount=points.Count;line.SetPositions(points.ToArray());
            }
            SetSectorOverlay(false);
        }
    }
}
