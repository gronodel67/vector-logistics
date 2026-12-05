using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace VectorLogistics.Core
{
    public static partial class WalkerPathfinder
    {
        // No cache enters saves or hashes. Identical presentation snapshots may
        // explicitly reuse paths after comparing the complete walking geometry.
        private sealed class TownWalkCache
        {
            public long Version;
            public GameConfig Config;
            public Building[] Geometry;
            public Cell[] Terrain;
            public Dictionary<CellPos,int> Deck;
            public bool[] Blocked,MachineBlocked;
            public readonly Dictionary<long,List<CellPos>> Paths=new Dictionary<long,List<CellPos>>();
        }
        private static readonly ConditionalWeakTable<GameState,TownWalkCache> townCaches=new ConditionalWeakTable<GameState,TownWalkCache>();
        public static bool ReuseTownSnapshotPaths(GameState previous,GameState next,GameConfig config)
        {
            bool Reject(){if(next!=null)townCaches.Remove(next);return false;}
            if(previous?.Town==null||next?.Town==null||previous.Seed!=next.Seed||previous.GraphVersion!=next.GraphVersion||previous.Cells.Length!=next.Cells.Length||previous.Buildings.Count!=next.Buildings.Count||
                !SameFire(previous,next)||!townCaches.TryGetValue(previous,out var cache)||!ReferenceEquals(cache.Config,config)||cache.Version!=next.GraphVersion||cache.Terrain?.Length!=next.Cells.Length||cache.Geometry?.Length!=next.Buildings.Count)return Reject();
            for(int i=0;i<cache.Terrain.Length;i++)if(cache.Terrain[i].HeightDm!=next.Cells[i].HeightDm||cache.Terrain[i].Surface!=next.Cells[i].Surface)return Reject();
            for(int i=0;i<cache.Geometry.Length;i++)
            {var a=cache.Geometry[i];var b=next.Buildings[i];if(a.Id!=b.Id||a.Kind!=b.Kind||!a.Origin.Equals(b.Origin)||a.Rotation!=b.Rotation||(a.Stage==Stage.Cancelled)!=(b.Stage==Stage.Cancelled))return Reject();}
            townCaches.GetValue(next,_=>cache);return true;
        }
        private static bool SameFire(GameState previous,GameState next)
        {
            var a=previous.Events?.Fire;var b=next.Events?.Fire;
            return EventRules.Active(a)==EventRules.Active(b)&&(!EventRules.Active(a)||a.Center.Equals(b.Center));
        }
        private static TownWalkCache TownCache(GameState state,GameConfig config)
        {
            var cache=townCaches.GetValue(state,_=>new TownWalkCache());
            bool same=ReferenceEquals(cache.Config,config)&&cache.Version==state.GraphVersion&&cache.Geometry?.Length==state.Buildings.Count;
            if(same)for(int i=0;i<state.Buildings.Count;i++)
            {
                var a=state.Buildings[i];var b=cache.Geometry[i];
                if(a.Id!=b.Id||a.Kind!=b.Kind||!a.Origin.Equals(b.Origin)||a.Rotation!=b.Rotation||(a.Stage==Stage.Cancelled)!=(b.Stage==Stage.Cancelled)){same=false;break;}
            }
            if(same)return cache;
            cache.Config=config;cache.Version=state.GraphVersion;
            cache.Terrain=(Cell[])state.Cells.Clone();
            cache.Geometry=state.Buildings.Select(b=>new Building{Id=b.Id,Kind=b.Kind,Origin=b.Origin,Rotation=b.Rotation,Stage=b.Stage}).ToArray();
            cache.Deck=FreightSurface.Deck(state,false);cache.Blocked=WalkBlocked(state,config,cache.Deck,false);cache.MachineBlocked=WalkBlocked(state,config,cache.Deck,true);cache.Paths.Clear();return cache;
        }
    }
}
