using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static class IndustryWorld
    {
        public const int SectorSize = 64;
        private const int Attempts = 16;
        private static readonly Resource[] Raw = { Resource.IronOre, Resource.Coal, Resource.Timber, Resource.CrudeOil };
        private static readonly CellPos[] Neighbours = { new CellPos(-1,0), new CellPos(1,0), new CellPos(0,-1), new CellPos(0,1) };
        private static readonly long[] Surveyable = { 1, 2, 5, 6 };

        public static Cell[] Generate(GameConfig config, uint seed, Func<long> nextId, out IndustryState industry, out uint rng)
        {
            var assignment = IndustryRules.Assign(config.Industry, seed);
            var cells = WorldGenerator.Terrain(seed, config.WorldSize);
            rng = new DeterministicRandom(seed ^ 0xA341316Cu).State;
            CellPos[][] pads = null;
            int attempt;
            for (attempt = 0; attempt < Attempts; attempt++)
            {
                pads = Layout(cells, seed, attempt);
                if (pads.All(pair => pair.All(p => Suitable(cells, p))) &&
                    Preparation(pads).All(p => cells[p.Y * IndustryRules.WorldSize + p.X].Surface != Surface.Water))
                    break;
            }
            if (attempt == Attempts)
                pads = new[] { Pair(21, 21), Pair(65, 21), Pair(21, 65), Pair(65, 65) };

            Grade(cells, Preparation(pads));
            if ((config.PresetId == IndustryRules.LoadPreset || config.PresetId == EventRules.LoadPreset)) GradeLoadDistrict(cells);
            var first = IndustryRules.Primary(assignment.Product);
            var types = new[] { first }.Concat(Raw.Where(r => r != first).OrderBy(r => WorldGenerator.Hash(seed, (int)r, 0, 454)).ThenBy(r => r)).ToArray();
            if(first==Resource.IronOre && types[3]==Resource.Coal)
            {
                int nearer=1+(int)(WorldGenerator.Hash(seed,0,attempt,455)%2);
                (types[nearer],types[3])=(types[3],types[nearer]);
            }
            var sectors = Enumerable.Range(1, 16).Select(id => new IndustrySector {
                Id = id, Pads = Array.Empty<CellPos>()
            }).ToList();
            industry = new IndustryState {
                Product = assignment.Product, DeliveryTarget = assignment.Quantity, GenerationAttempt = attempt,
                Sectors = sectors, Pressure = Enumerable.Range(0, IndustryRules.ResourceCount).Select(_ => new MarketPressure()).ToArray()
            };
            for (int i = 0; i < Surveyable.Length; i++)
            {
                long id = Surveyable[i];
                var sector = sectors[(int)id - 1];
                sector.Pads = pads[i];
                int choice = (int)(WorldGenerator.Hash(seed, i, attempt, 453) % 2);
                var origin = sector.Pads[choice];
                long reserve = Reserves(config.Industry, types[i]);
                industry.Deposits.Add(new IndustryDeposit { Id = nextId(), SectorId = id, Resource = types[i],
                    Origin = origin, Access = Access(origin), Initial = reserve, Remaining = reserve, Revealed = i == 0 });
            }
            return cells;
        }

        public static long SectorAt(CellPos point) => 1 + point.X / SectorSize + (point.Y / SectorSize) * 4;
        public static CellPos Center(long id) => new CellPos((int)((id - 1) % 4) * SectorSize + SectorSize / 2,
            (int)((id - 1) / 4) * SectorSize + SectorSize / 2);
        public static CellPos Access(CellPos origin) => new CellPos(origin.X + 1, origin.Y - 1);

        public static IEnumerable<CellPos> PadCells(CellPos origin)
        {
            for (int dy = 0; dy < 3; dy++)
                for (int dx = 0; dx < 3; dx++)
                    yield return new CellPos(origin.X + dx, origin.Y + dy);
        }

        public static bool Reserved(IndustryState industry, CellPos point, bool includeAccess)
        {
            if (industry == null) return false;
            foreach (var sector in industry.Sectors)
                foreach (var pad in sector.Pads)
                    if (point.X >= pad.X && point.X <= pad.X + 2 && point.Y >= pad.Y && point.Y <= pad.Y + 2 ||
                        includeAccess && point.Equals(Access(pad)))
                        return true;
            return false;
        }

        public static IndustryDeposit Deposit(GameState state, GameConfig config, BuildingKind kind, CellPos origin, CellPos access, int rotation)
        {
            var recipe = IndustryRules.Recipe(config, kind);
            if (recipe == null || recipe.Inputs.Length != 0 || rotation != 0) return null;
            return state.Industry.Deposits.FirstOrDefault(d => d.Revealed && d.Resource == recipe.Output &&
                d.Origin.Equals(origin) && d.Access.Equals(access));
        }

        public static long Reserves(IndustryConfig rules, Resource raw)
        {
            foreach (var product in rules.Products)
            {
                var demand = IndustryRules.RawDemand(rules, product, (3L * rules.MaxDelivery + 1) / 2);
                if (demand.TryGetValue(raw, out long amount))
                    return Math.Max(amount, 2048);
            }
            throw new InvalidOperationException("GenerationInvariantFailed");
        }

        private static CellPos[] Pair(int x, int y) => new[] { new CellPos(x, y), new CellPos(x + 6, y) };
        private static CellPos[][] Layout(Cell[] cells, uint seed, int attempt)
        {
            var pads = new CellPos[Surveyable.Length][];
            for (int i = 0; i < pads.Length; i++)
            {
                int x = i % 2 == 0 ? 20 : 65;
                int y = i / 2 == 0 ? 20 : 65;
                int offset = (int)(WorldGenerator.Hash(seed, i, attempt, 452) % 6);
                var alternatives = Enumerable.Range(0, 6)
                    .Select(d => Pair(x + (offset + d) % 6, y + (offset + d) % 3))
                    .OrderBy(p => p.Count(c => !Suitable(cells, c)))
                    .ThenBy(p => p.Sum(c => CellPos.Distance(c, new CellPos(x + offset, y + offset % 3))))
                    .ThenBy(p => p[0]);
                pads[i] = alternatives.First();
            }
            return pads;
        }

        private static bool Suitable(Cell[] cells, CellPos pad)
        {
            var points = PadCells(pad).Append(Access(pad)).Select(p => cells[p.Y * IndustryRules.WorldSize + p.X]).ToArray();
            return points.All(c => c.Surface == Surface.Forest || c.Surface == Surface.Ground) &&
                points.Max(c => c.HeightDm) - points.Min(c => c.HeightDm) <= 10;
        }

        private static HashSet<CellPos> Preparation(CellPos[][] pads)
        {
            var area = new HashSet<CellPos>();
            for (int y = 12; y <= 35; y++)
                for (int x = 0; x <= 43; x++)
                    area.Add(new CellPos(x, y));
            for (int x = 0; x <= 80; x++)
            {
                area.Add(new CellPos(x, 16));
                if (x >= 16) area.Add(new CellPos(x, 63));
            }
            for (int y = 16; y <= 67; y++)
            {
                area.Add(new CellPos(16, y));
                area.Add(new CellPos(79, y));
            }
            foreach (var pad in pads.SelectMany(p => p))
            {
                for (int y = pad.Y < 32 ? 16 : 63; y <= pad.Y + 2; y++)
                    for (int x = pad.X; x <= pad.X + 2; x++)
                        area.Add(new CellPos(x, y));
            }
            return area;
        }

        private static void Grade(Cell[] cells, HashSet<CellPos> area)
        {
            const int size = IndustryRules.WorldSize;
            foreach (var point in area)
                cells[point.Y * size + point.X] = new Cell { HeightDm = 20, Surface = Surface.Ground };
            var graded = new HashSet<CellPos>(area);
            for (int ring = 1; ring <= 3; ring++)
            {
                var edge = new HashSet<CellPos>();
                foreach (var p in area)
                    foreach (var direction in Neighbours)
                    {
                        var candidate = new CellPos(p.X + direction.X, p.Y + direction.Y);
                        if (candidate.X >= 0 && candidate.X < size && candidate.Y >= 0 && candidate.Y < size && graded.Add(candidate))
                            edge.Add(candidate);
                    }
                foreach (var p in edge)
                {
                    int index = p.Y * size + p.X;
                    var cell = cells[index];
                    if (cell.Surface == Surface.Water) continue;
                    cell.HeightDm = 20 + (cell.HeightDm - 20) * ring / 4;
                    if (cell.Surface == Surface.Mountain && cell.HeightDm <= 100) cell.Surface = Surface.Ground;
                    cells[index] = cell;
                }
                area = edge;
            }
        }

        private static void GradeLoadDistrict(Cell[] cells)
        {
            var district = new HashSet<CellPos>();
            foreach (var region in new[] { (x0: 0, y0: 4, x1: 105, y1: 99), (x0: 47, y0: 42, x1: 187, y1: 54) })
                for (int y = region.y0; y <= region.y1; y++)
                    for (int x = region.x0; x <= region.x1; x++)
                        if (cells[y * IndustryRules.WorldSize + x].Surface != Surface.Water)
                            district.Add(new CellPos(x, y));
            Grade(cells, district);
        }
    }
}
