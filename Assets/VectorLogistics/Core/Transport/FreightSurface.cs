using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static class FreightSurface
    {
        public static Dictionary<CellPos, int> Deck(GameState state, bool includeClosing = true)
        {
            var heights = new Dictionary<CellPos, int>();
            if (state.Freight == null) return heights;
            var sites = new HashSet<long>(state.Buildings.Where(x => FreightRules.IsLinkSite(x.Kind)).Select(x => x.Id));
            foreach (var link in state.Freight.Links.Where(x => x.Bridge && (includeClosing || !x.Closing) && !sites.Contains(x.Id)).OrderBy(x => x.Id))
            {
                int distance = CellPos.Distance(link.A, link.B);
                int a = state.Cells[state.Index(link.A)].HeightDm;
                int b = state.Cells[state.Index(link.B)].HeightDm;
                for (int i = 0; i <= distance; i++)
                {
                    var cell = new CellPos(link.A.X + i * System.Math.Sign(link.B.X - link.A.X), link.A.Y + i * System.Math.Sign(link.B.Y - link.A.Y));
                    heights[cell] = (a * (distance - i) + b * i) / distance;
                }
            }
            return heights;
        }

        public static bool Interior(FreightLink link, CellPos cell) =>
            !link.A.Equals(cell) && !link.B.Equals(cell) && FreightGraph.OnSegment(link.A, link.B, cell);
    }

    public sealed partial class Simulation
    {
        private long walkDeckVersion = -1;
        private Dictionary<CellPos, int> walkDeck = new Dictionary<CellPos, int>();
        private int WalkHeight(CellPos cell)
        {
            if (s.Freight != null && walkDeckVersion != s.GraphVersion)
            {
                walkDeck = FreightSurface.Deck(s);
                walkDeckVersion = s.GraphVersion;
            }
            return walkDeck.TryGetValue(cell, out int height) ? height : s.Cells[s.Index(cell)].HeightDm;
        }
    }
}
