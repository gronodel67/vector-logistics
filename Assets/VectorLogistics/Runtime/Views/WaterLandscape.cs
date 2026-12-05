using System;
using System.Collections.Generic;
using UnityEngine;

namespace VectorLogistics.Runtime
{
    public sealed class WaterLandscape
    {
        public const float Level=.85f;
        private readonly int Edge,Side;
        private static readonly float[] Apron={0,8,20,38,62,94,136,190,260,350,470,620,760,940};
        private static readonly Vector2Int[] Neighbours={
            Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down,new Vector2Int(-1,-1),new Vector2Int(1,1)
        };
        private readonly float[,] heights;
        private readonly Flow[,] channels;
        private readonly uint seed;
        private readonly List<(Vector3 position,float slope,uint hash)> scenery=new List<(Vector3,float,uint)>();
        internal IEnumerable<(Vector3 position,float slope,uint hash)> ExteriorScenery=>scenery;

        private sealed class Flow
        {
            public readonly bool AlongX;
            public readonly float[] Center;
            public Flow(bool alongX,List<Vector2Int> region,int side)
            {
                AlongX=alongX;
                Center=new float[side];
                var counts=new int[side];
                var totals=new float[side];
                foreach(var p in region)
                {
                    int axis=alongX?p.x:p.y;
                    counts[axis]++;
                    totals[axis]+=alongX?p.y:p.x;
                }
                for(int i=0;i<side;i++)
                {
                    float sum=0,weight=0;
                    for(int j=Mathf.Max(0,i-2);j<=Mathf.Min(side-1,i+2);j++)
                    {
                        if(counts[j]==0)continue;
                        float w=3-Mathf.Abs(j-i);
                        sum+=w*totals[j]/counts[j];
                        weight+=w;
                    }
                    Center[i]=weight>0?sum/weight:0;
                }
            }
        }

        public WaterLandscape(uint seed,Func<int,int,float> cornerHeight,int size=128)
        {
            this.seed=seed;Edge=size;Side=size+1;heights=new float[Side,Side];channels=new Flow[Side,Side];
            for(int z=0;z<Side;z++)for(int x=0;x<Side;x++)heights[x,z]=cornerHeight(x,z);
            FindChannels();
        }

        private void FindChannels()
        {
            var visited=new bool[Side,Side];
            var region=new List<Vector2Int>();
            for(int z=0;z<Side;z++)for(int x=0;x<Side;x++)
            {
                if(visited[x,z]||heights[x,z]>=Level)continue;
                region.Clear();
                region.Add(new Vector2Int(x,z));
                visited[x,z]=true;
                int sides=0;
                int minX=x,maxX=x,minZ=z,maxZ=z;
                for(int i=0;i<region.Count;i++)
                {
                    var p=region[i];
                    if(p.x==0)sides|=1;
                    if(p.x==Edge)sides|=2;
                    if(p.y==0)sides|=4;
                    if(p.y==Edge)sides|=8;
                    minX=Mathf.Min(minX,p.x);maxX=Mathf.Max(maxX,p.x);
                    minZ=Mathf.Min(minZ,p.y);maxZ=Mathf.Max(maxZ,p.y);
                    foreach(var step in Neighbours)
                    {
                        var next=p+step;
                        if(next.x<0||next.x>Edge||next.y<0||next.y>Edge||visited[next.x,next.y]||heights[next.x,next.y]>=Level)continue;
                        visited[next.x,next.y]=true;
                        region.Add(next);
                    }
                }
                if(sides==0)continue;
                bool spansX=(sides&3)==3,spansZ=(sides&12)==12;
                // Short closed basins can touch an edge, but still use lake waves.
                if(!spansX&&!spansZ&&Mathf.Max(maxX-minX,maxZ-minZ)<20)continue;
                bool alongX=spansX!=spansZ?spansX:
                    (sides&12)==0||((sides&3)!=0&&maxX-minX>maxZ-minZ);
                var flow=new Flow(alongX,region,Side);
                foreach(var p in region)channels[p.x,p.y]=flow;
            }
        }

        private float Axis(int index)
        {
            if(index<0)return -2-Apron[-index];
            return index>Edge?(Edge*4-2)+Apron[index-Edge]:index*4-2;
        }
        private float EdgeTaper(int index)=>Mathf.Sin(Mathf.PI*index/Edge);
        private uint Hash(int x,int z,uint salt)
        {
            unchecked
            {
                uint h=(uint)(x*374761393+z*668265263)^seed^salt;
                h=(h^(h>>13))*1274126177u;
                return h^(h>>16);
            }
        }
        private static float Fraction(uint h)=>(h&65535u)/65535f;
        private float Noise(float x,float z,uint salt)
        {
            int i=Mathf.FloorToInt(x),j=Mathf.FloorToInt(z);
            float u=Mathf.SmoothStep(0,1,x-i),v=Mathf.SmoothStep(0,1,z-j);
            return Mathf.Lerp(Mathf.Lerp(Fraction(Hash(i,j,salt)),Fraction(Hash(i+1,j,salt)),u),
                Mathf.Lerp(Fraction(Hash(i,j+1,salt)),Fraction(Hash(i+1,j+1,salt)),u),v);
        }
        private float Bend(float outward,int along,int side)
        {
            float phase=((seed>>(side*8))&255u)*(Mathf.PI*2/256);
            float near=(Mathf.Sin(outward*.025f+phase)-Mathf.Sin(phase))*11*Mathf.SmoothStep(0,1,outward/54);
            float far=(Mathf.Sin(outward*.010f+phase*.64f)-Mathf.Sin(phase*.64f))*15*Mathf.SmoothStep(0,1,outward/115);
            return (near+far)*EdgeTaper(along);
        }

        private Vector3 LandscapeVertex(int x,int z)
        {
            int edgeX=Mathf.Clamp(x,0,Edge),edgeZ=Mathf.Clamp(z,0,Edge);
            float height=heights[edgeX,edgeZ];
            float px=Axis(x),pz=Axis(z);
            if(x==edgeX&&z==edgeZ)return new Vector3(px,height,pz);
            float outX=Mathf.Abs(px-Axis(edgeX)),outZ=Mathf.Abs(pz-Axis(edgeZ));
            if(z==edgeZ)pz+=Bend(outX,z,x<0?0:1);
            if(x==edgeX)px+=Bend(outZ,x,z<0?2:3);
            float distance=Mathf.Max(outX,outZ);
            float blend=Mathf.SmoothStep(0,1,distance/94);
            // The first apron joins the authored mesh. Preserve every wet edge
            // corner, while giving the dry apron its own hills and watersheds.
            if(height<Level)height-=blend*.23f;
            else
            {
                float bank=Mathf.SmoothStep(0,1,(height-Level)/1.65f);
                float broad=Noise(px/158,pz/158,713u);
                float ridges=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.42f,.84f,broad));
                float upland=2.2f+Noise(px/49,pz/49,1417u)*3.1f+ridges*(29+12*Noise(px/87,pz/87,8159u));
                float continuation=Mathf.Max(0,height-6)*Mathf.Exp(-distance/178);
                height=Mathf.Lerp(height,upland+continuation,blend*bank);

                // Closed basins live beyond the bank, independent of river flow.
                float along=outX>outZ?Axis(edgeZ):Axis(edgeX);
                int side=outX>outZ?(x<0?0:1):(z<0?2:3);
                float center=(Edge*4-4)*Mathf.Lerp(.24f,.76f,Fraction(Hash(side,0,2309u)));
                float basin=((along-center)/57)*((along-center)/57)+((distance-151)/53)*((distance-151)/53);
                if(basin<1)height=Mathf.Lerp(.10f,height,Mathf.SmoothStep(.0f,1,basin));
            }
            return new Vector3(px,height,pz);
        }

        private Flow Channel(int x,int z)
        {
            var flow=channels[x,z];
            if(flow!=null||heights[x,z]<Level)return flow;
            // Assign the adjoining dry corner too, so flow coordinates stay coherent
            // across the clipped part of a shoreline triangle.
            foreach(var step in Neighbours)
            {
                int i=x+step.x,j=z+step.y;
                if(i>=0&&i<=Edge&&j>=0&&j<=Edge&&channels[i,j]!=null)return channels[i,j];
            }
            return null;
        }

        private Vector4 WaterField(int x,int z,Vector3 terrain,out Vector2 tangent)
        {
            int ex=Mathf.Clamp(x,0,Edge),ez=Mathf.Clamp(z,0,Edge);
            var flow=Channel(ex,ez);
            if((x!=ex||z!=ez)&&heights[ex,ez]>=Level&&terrain.y<Level)flow=null;
            float depth=Level-terrain.y;
            if(flow==null){tangent=Vector2.up;return new Vector4(terrain.x,terrain.z,depth,0);}
            int progress=flow.AlongX?ex:ez;
            float center=flow.Center[progress]*4-2;
            int p0=Mathf.Max(0,progress-1),p1=Mathf.Min(Edge,progress+1);
            float slope=(flow.Center[p1]-flow.Center[p0])/(p1-p0);
            float along=flow.AlongX?terrain.x:terrain.z;
            float cross=flow.AlongX?Axis(z):Axis(x);
            bool outside=flow.AlongX?x!=ex:z!=ez;
            if(outside)
            {
                int edge=flow.AlongX?ex:ez;
                float delta=along-Axis(edge),outward=Mathf.Abs(delta);
                int side=flow.AlongX?(edge==0?0:1):(edge==0?2:3);
                int at=Mathf.Clamp(Mathf.RoundToInt(flow.Center[edge]),0,Edge);
                float outwardSign=delta<0?-1:1;
                float outsideSlope=(Bend(outward+1,at,side)-Bend(Mathf.Max(0,outward-1),at,side))*.5f*outwardSign;
                slope=Mathf.Lerp(slope,outsideSlope,Mathf.SmoothStep(0,1,outward/20));
            }
            tangent=(flow.AlongX?new Vector2(1,slope):new Vector2(slope,1)).normalized;
            return new Vector4((cross-center)*(flow.AlongX?-1:1),along,depth,1);
        }

        public void Build(Func<int,int,Color> tint,Func<int,int,Vector3> edgeNormal,out Mesh backdrop,out Mesh water)
        {
            scenery.Clear();
            int margin=Apron.Length-1,length=Side+margin*2;
            var land=new List<Vector3>();
            var landColors=new List<Color>();
            var landIndices=new List<int>();
            var sharedNormals=new List<(int index,Vector3 normal)>();
            var surface=new List<Vector3>();
            var field=new List<Vector4>();
            var tangents=new List<Vector2>();
            var waterIndices=new List<int>();
            var landIds=new int[length,length];
            var waterIds=new int[length,length];
            var terrain=new Vector3[length,length];
            for(int z=0;z<length;z++)for(int x=0;x<length;x++)
            {
                int ix=x-margin,iz=z-margin;
                Vector3 point=LandscapeVertex(ix,iz);
                terrain[x,z]=point;
                if(ix>0&&ix<Edge&&iz>0&&iz<Edge)continue;
                int id=land.Count;
                landIds[x,z]=id;
                land.Add(point);
                landColors.Add(tint(Mathf.RoundToInt((point.x+2)/4),Mathf.RoundToInt((point.z+2)/4)));
                if(ix>=0&&ix<=Edge&&iz>=0&&iz<=Edge)sharedNormals.Add((id,edgeNormal(ix,iz)));
            }
            for(int z=0;z<length-1;z++)for(int x=0;x<length-1;x++)
            {
                if(x<margin||z<margin||x>=margin+Edge||z>=margin+Edge)
                {
                    int a=landIds[x,z],b=landIds[x+1,z],c=landIds[x,z+1],d=landIds[x+1,z+1];
                    landIndices.Add(a);landIndices.Add(c);landIndices.Add(d);
                    landIndices.Add(a);landIndices.Add(d);landIndices.Add(b);
                    Scatter(land[a],land[c],land[d],x-margin,z-margin,1u);
                    Scatter(land[a],land[d],land[b],x-margin,z-margin,2u);
                }
                Vector3 p=terrain[x,z],q=terrain[x+1,z+1];
                if(p.y<Level||q.y<Level||terrain[x,z+1].y<Level)
                {
                    waterIndices.Add(SurfaceId(x,z));
                    waterIndices.Add(SurfaceId(x,z+1));
                    waterIndices.Add(SurfaceId(x+1,z+1));
                }
                if(p.y<Level||q.y<Level||terrain[x+1,z].y<Level)
                {
                    waterIndices.Add(SurfaceId(x,z));
                    waterIndices.Add(SurfaceId(x+1,z+1));
                    waterIndices.Add(SurfaceId(x+1,z));
                }
            }

            int SurfaceId(int x,int z)
            {
                int id=waterIds[x,z]-1;
                if(id>=0)return id;
                id=surface.Count;
                waterIds[x,z]=id+1;
                Vector3 point=terrain[x,z];
                surface.Add(new Vector3(point.x,Level,point.z));
                field.Add(WaterField(x-margin,z-margin,point,out var tangent));
                tangents.Add(tangent);
                return id;
            }

            backdrop=new Mesh{name="Unplayable landscape backdrop"};
            if(land.Count>65535)backdrop.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            backdrop.SetVertices(land);backdrop.SetColors(landColors);backdrop.SetTriangles(landIndices,0);
            backdrop.RecalculateNormals();
            var normals=backdrop.normals;
            foreach(var shared in sharedNormals)normals[shared.index]=shared.normal;
            backdrop.normals=normals;
            water=new Mesh{name="River and lake surface"};
            if(surface.Count>65535)water.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            water.SetVertices(surface);water.SetUVs(0,field);water.SetUVs(1,tangents);
            water.SetTriangles(waterIndices,0);
        }

        private void Scatter(Vector3 a,Vector3 b,Vector3 c,int x,int z,uint salt)
        {
            Vector3 normal=Vector3.Cross(b-a,c-a);
            float area=normal.y*.5f;
            if(area<=0)return;
            float expected=area/60;
            int count=Mathf.Min(16,Mathf.FloorToInt(expected+Fraction(Hash(x,z,salt*2369))));
            for(int i=0;i<count;i++)
            {
                uint key=salt*7691u+(uint)i*9781u;
                uint u=Hash(x,z,key),v=Hash(x,z,key+7919u);
                float p=Fraction(u),q=Fraction(v);
                if(p+q>1){p=1-p;q=1-q;}
                Vector3 position=a+(b-a)*p+(c-a)*q;
                float edge=Edge*4-2;
                float distance=Mathf.Max(Mathf.Max(-2-position.x,position.x-edge),Mathf.Max(-2-position.z,position.z-edge));
                if(distance<1.8f||distance>340||position.y<Level+.14f)continue;
                scenery.Add((position,normal.normalized.y,Hash(x,z,key+81013u)));
            }
        }
    }
}
