using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public static class RoadPathfinder
    {
        public static List<CellPos> Find(GameState s,CellPos start,CellPos goal,int speed=800)
        {
            if(start.Equals(goal)) return new List<CellPos>();
            var costs=new Dictionary<CellPos,long>{{start,0}};var previous=new Dictionary<CellPos,CellPos>();
            var open=new List<CellPos>{start};
            while(open.Count>0)
            {
                var p=open.OrderBy(x=>costs[x]).ThenBy(x=>x).First();open.Remove(p);
                if(p.Equals(goal)){var path=new List<CellPos>();while(!p.Equals(start)){path.Add(p);p=previous[p];}path.Reverse();return path;}
                foreach(var edge in s.Roads.Where(x=>x.Mode==TransportMode.Road && !x.Closing && (x.A.Equals(p)||x.B.Equals(p))).OrderBy(x=>x.Id))
                {
                    var next=edge.A.Equals(p)?edge.B:edge.A;long c=costs[p]+FixedMath.Ceil(4000,speed);
                    if(costs.ContainsKey(next) && c>=costs[next])continue;
                    costs[next]=c;previous[next]=p;if(!open.Contains(next))open.Add(next);
                }
            }
            return null;
        }
        public static RoadEdge Edge(GameState s,CellPos a,CellPos b) {return s.Roads.FirstOrDefault(x=>(x.A.Equals(a)&&x.B.Equals(b))||(x.A.Equals(b)&&x.B.Equals(a)));}
    }
}
