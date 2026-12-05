using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    internal sealed class PathHeap
    {
        internal struct Item { public int Index,Cost,Estimate; }
        private readonly List<Item> items=new List<Item>();
        public int Count { get { return items.Count; } }
        private static bool Less(Item a,Item b) { return a.Estimate!=b.Estimate?a.Estimate<b.Estimate:a.Cost!=b.Cost?a.Cost<b.Cost:a.Index<b.Index; }
        public void Push(Item item) { items.Add(item); int i=items.Count-1; while(i>0) {int p=(i-1)/2; if(!Less(item,items[p])) break; items[i]=items[p]; i=p;} items[i]=item; }
        public Item Pop() { var first=items[0]; var last=items[items.Count-1]; items.RemoveAt(items.Count-1); if(items.Count==0)return first; int i=0; while(i*2+1<items.Count) {int c=i*2+1; if(c+1<items.Count && Less(items[c+1],items[c]))c++; if(!Less(items[c],last))break; items[i]=items[c]; i=c;} items[i]=last; return first; }
    }
    public static partial class WalkerPathfinder
    {
        public static List<CellPos> Find(GameState s,GameConfig config,CellPos start,CellPos goal,bool roadMachine=false)
        {
            if(s.Town==null)return FindUncached(s,config,start,goal,roadMachine);
            var profile=TownCpuProfile.Active;if(profile==null)return FindTown(s,config,start,goal,roadMachine);
            long startTime=TownCpuProfile.Stamp();profile.PathCalls++;
            try{return FindTown(s,config,start,goal,roadMachine);}finally{profile.Paths+=TownCpuProfile.Stamp()-startTime;}
        }
        private static List<CellPos> FindTown(GameState s,GameConfig config,CellPos start,CellPos goal,bool roadMachine)
        {
            if(!s.InBounds(start)||!s.InBounds(goal))return null;
            var cache=TownCache(s,config);long key=((long)s.Index(start)*s.Cells.Length+s.Index(goal))*2+(roadMachine?1:0);
            if(cache.Paths.TryGetValue(key,out var path))return path==null?null:new List<CellPos>(path);
            path=FindUncached(s,config,start,goal,roadMachine,cache);
            if(cache.Paths.Count>=2048)cache.Paths.Clear();cache.Paths[key]=path;
            return path==null?null:new List<CellPos>(path);
        }
        private static List<CellPos> FindUncached(GameState s,GameConfig config,CellPos start,CellPos goal,bool roadMachine=false,TownWalkCache cache=null)
        {
            if(!s.InBounds(start)||!s.InBounds(goal))return null;
            var deck=cache?.Deck??FreightSurface.Deck(s,false);
            var costs=new int[s.Cells.Length]; var previous=new int[s.Cells.Length];var blocked=cache==null?WalkBlocked(s,config,deck,roadMachine):roadMachine?cache.MachineBlocked:cache.Blocked;
            for(int i=0;i<costs.Length;i++){costs[i]=int.MaxValue;previous[i]=-1;}
            int source=s.Index(start),target=s.Index(goal);
            if(blocked[target])return null;
            var heap=new PathHeap();costs[source]=0;heap.Push(new PathHeap.Item{Index=source,Cost=0,Estimate=CellPos.Distance(start,goal)*4000});
            int[] dx={0,-1,1,0},dy={-1,0,0,1};
            while(heap.Count>0)
            {
                var item=heap.Pop();if(item.Cost!=costs[item.Index])continue;
                if(item.Index==target) {var path=new List<CellPos>();int i=target;while(i!=source){path.Add(new CellPos(i%s.WorldSize,i/s.WorldSize));i=previous[i];}path.Reverse();return path;}
                int x=item.Index%s.WorldSize,y=item.Index/s.WorldSize;
                for(int d=0;d<4;d++)
                {
                    var p=new CellPos(x+dx[d],y+dy[d]);if(!s.InBounds(p))continue;int next=s.Index(p);
                    var current=new CellPos(x,y);
                    int fromHeight=deck.TryGetValue(current,out int deckFrom)?deckFrom:s.Cells[item.Index].HeightDm;
                    int toHeight=deck.TryGetValue(p,out int deckTo)?deckTo:s.Cells[next].HeightDm;
                    int height=Math.Abs(fromHeight-toHeight)*100;
                    if(blocked[next]||height>1000)continue;
                    int cost=item.Cost+4000+height;if(cost>=costs[next])continue;
                    costs[next]=cost;previous[next]=item.Index;heap.Push(new PathHeap.Item{Index=next,Cost=cost,Estimate=cost+CellPos.Distance(p,goal)*4000});
                }
            }
            return null;
        }
        private static bool[] WalkBlocked(GameState s,GameConfig config,Dictionary<CellPos,int> deck,bool roadMachine)
        {
            var blocked=new bool[s.Cells.Length];for(int i=0;i<blocked.Length;i++)blocked[i]=s.Cells[i].Surface==Surface.Water;
            foreach(var cell in deck.Keys)blocked[s.Index(cell)]=false;
            if(s.Industry!=null)foreach(var sector in s.Industry.Sectors)foreach(var pad in sector.Pads)
                foreach(var point in IndustryWorld.PadCells(pad))blocked[s.Index(point)]=true;
            if(roadMachine&&s.Freight!=null)foreach(var link in s.Freight.Links.Where(x=>x.Bridge&&x.Mode==TransportMode.Rail))
                for(int n=1;n<CellPos.Distance(link.A,link.B);n++)blocked[s.Index(new CellPos(link.A.X+n*Math.Sign(link.B.X-link.A.X),link.A.Y+n*Math.Sign(link.B.Y-link.A.Y)))]=true;
            foreach(var b in s.Buildings)if(b.Stage!=Stage.Cancelled&&!FreightRules.IsLinear(b.Kind)&&b.Kind!=BuildingKind.RecoveryCache&&b.Kind!=BuildingKind.Gate)
                foreach(var p in PlacementValidator.Footprint(config,b.Kind,b.Origin,b.Rotation))
                    if(b.Kind!=BuildingKind.FreightStation||!FreightStationLayout.Apron(b.Origin,b.Rotation,p))blocked[s.Index(p)]=true;
            var fire=s.Events?.Fire;
            if(EventRules.Active(fire))
                for(int y=fire.Center.Y-EventRules.FireRadius;y<=fire.Center.Y+EventRules.FireRadius;y++)
                for(int x=fire.Center.X-EventRules.FireRadius;x<=fire.Center.X+EventRules.FireRadius;x++)
                    blocked[s.Index(new CellPos(x,y))]=true;
            return blocked;
        }
    }
}
