using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    // Isolated forecast workload. It cannot be restored as a playable M0 save.
    public sealed class SyntheticWorkload
    {
        public const int TerrainSize=256,Workers=300,AggregateResidents=700,RoadAgents=60,RailProxies=10,Facilities=30;
        private readonly int[] workerX=new int[Workers],workerY=new int[Workers],moods=new int[AggregateResidents];
        private readonly int[] agentNode=new int[RoadAgents+RailProxies],destinations=new int[RoadAgents+RailProxies];
        public readonly Cell[] Terrain=new Cell[TerrainSize*TerrainSize];
        private readonly GameState industry=new GameState();
        private readonly Building[] facilities=new Building[Facilities];
        private readonly int[] workerProgress=new int[Workers],agentProgress=new int[RoadAgents+RailProxies];
        private long Id()=>industry.NextId++;
        public int JobsCompleted=>industry.Production.Count(x=>x.Completed);
        public int LotCount=>industry.Lots.Count;
        private readonly List<int>[] paths=new List<int>[RoadAgents+RailProxies];
        private DeterministicRandom random;
        public long Tick,PathSearches,Transactions;
        public double WorkerCpuMilliseconds,RoadCpuMilliseconds,IndustryCpuMilliseconds;
        public SyntheticWorkload(uint seed)
        {
            random=new DeterministicRandom(seed);for(int i=0;i<Workers;i++){workerX[i]=(int)(random.Next()%256);workerY[i]=(int)(random.Next()%256);}
            for(int i=0;i<agentNode.Length;i++){agentNode[i]=(int)(random.Next()%1024);destinations[i]=(int)(random.Next()%1024);paths[i]=Search(agentNode[i],destinations[i]);}
            for(int y=0;y<256;y++)for(int x=0;x<256;x++)Terrain[y*256+x]=new Cell{HeightDm=(x/32+y/32)*2,Surface=(x*17+y*31)%11==0?Surface.Forest:Surface.Ground};
            for(int i=0;i<Facilities;i++)
            {
                var b=new Building{Id=Id(),Kind=BuildingKind.Steelworks,Stage=Stage.Ready,Access=new CellPos((i%6)*40+8,(i/6)*48+8)};b.InventoryId=Id();facilities[i]=b;industry.Buildings.Add(b);
                industry.Inventories.Add(new Inventory{Id=b.InventoryId,OwnerId=b.Id,Capacity=4000000,Location=b.Access,ResourceCaps=new long[]{4000000,4000000,4000000,4000000}});
                industry.Lots.Add(new Lot{Id=Id(),InventoryId=b.InventoryId,Resource=Resource.IronOre,Origin=Origin.OwnExtracted,Quantity=2000000,SourceEventId=b.Id});
                industry.Lots.Add(new Lot{Id=Id(),InventoryId=b.InventoryId,Resource=Resource.Coal,Origin=Origin.MarketImported,Quantity=1000000,SourceEventId=b.Id});
            }
        }
        public void Step()
        {
            Tick++;var cpu=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<Workers;i++){workerProgress[i]+=400;if(workerProgress[i]<4000)continue;workerProgress[i]-=4000;int direction=(int)((Tick+i)%4);if(direction==0)workerX[i]=(workerX[i]+1)%256;else if(direction==1)workerY[i]=(workerY[i]+1)%256;else if(direction==2)workerX[i]=(workerX[i]+255)%256;else workerY[i]=(workerY[i]+255)%256;}
            cpu.Stop();WorkerCpuMilliseconds+=cpu.Elapsed.TotalMilliseconds;cpu.Restart();var occupied=new HashSet<int>();
            for(int i=0;i<agentNode.Length;i++)
            {
                if(Tick%100==i%100){destinations[i]=(int)(random.Next()%1024);int start=agentProgress[i]>0 && paths[i].Count>0?paths[i][0]:agentNode[i];var next=Search(start,destinations[i]);if(start!=agentNode[i])next.Insert(0,start);paths[i]=next;PathSearches++;}
                if(paths[i].Count>0 && occupied.Add(agentNode[i]*1024+paths[i][0])){agentProgress[i]+=i<RoadAgents?800:1200;if(agentProgress[i]>=32000){agentProgress[i]-=32000;agentNode[i]=paths[i][0];paths[i].RemoveAt(0);}}
            }
            cpu.Stop();RoadCpuMilliseconds+=cpu.Elapsed.TotalMilliseconds;cpu.Restart();
            if(Tick%10==0)foreach(var b in facilities)
            {
                if(b.JobId==0)SteelTransactions.Begin(industry,b,Id);
                if(b.JobId==0)continue;b.JobWork=80;
                if(b.JobWork>=80){var receipt=industry.Production.Single(x=>x.Id==b.JobId);if(SteelTransactions.Complete(industry,b,receipt,Id))Transactions++;}
            }
            cpu.Stop();IndustryCpuMilliseconds+=cpu.Elapsed.TotalMilliseconds;
            if(Tick%600==0)for(int i=0;i<AggregateResidents;i++)moods[i]=(moods[i]+1)%76;
        }
        private static List<int> Search(int start,int goal)
        {
            // Explicit Dijkstra over the 32x32 cardinal lattice at 8-cell spacing.
            var previous=new int[1024];var distance=new int[1024];var open=new PathHeap();for(int i=0;i<1024;i++){distance[i]=int.MaxValue;previous[i]=-1;}
            distance[start]=0;open.Push(new PathHeap.Item{Index=start});
            while(open.Count>0)
            {
                var item=open.Pop();if(item.Cost!=distance[item.Index])continue;if(item.Index==goal)break;
                int x=item.Index%32,y=item.Index/32;foreach(int next in new[]{x>0?item.Index-1:-1,x<31?item.Index+1:-1,y>0?item.Index-32:-1,y<31?item.Index+32:-1})
                {if(next<0||distance[next]<=item.Cost+8)continue;distance[next]=item.Cost+8;previous[next]=item.Index;open.Push(new PathHeap.Item{Index=next,Cost=distance[next],Estimate=distance[next]});}
            }
            var path=new List<int>();for(int i=goal;i!=start;i=previous[i]){if(i<0)throw new InvalidOperationException();path.Add(i);}path.Reverse();return path;
        }
        public CellPos WorkerPosition(int index)=>new CellPos(workerX[index],workerY[index]);
        public CellPos FacilityPosition(int index)=>facilities[index].Access;
        public CellPos AgentPosition(int index){return new CellPos((agentNode[index]%32)*8,(agentNode[index]/32)*8);}
    }
}
