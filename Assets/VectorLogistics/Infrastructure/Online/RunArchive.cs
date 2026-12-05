using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace VectorLogistics.Infrastructure
{
    public sealed class RunSummary
    {
        public string RunId, Ruleset, PresetId, Mode, Result, ReasonCode, FinishedAt, Difficulty, Scenario, DisplayName;
        public long LastTick;
        public long? DayTicks;
        public uint? Seed;
        public long? Cash, DeliveryRevenue;
        public Dictionary<string, long> Delivery;
        public int SummaryVersion = 1;
    }

    public sealed class RunArchive
    {
        private readonly string root;
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore
        };

        public RunArchive(string directory) { root = directory; }

        public void Record(RunSummary summary)
        {
            if (!Guid.TryParse(summary.RunId, out var run)) throw new InvalidDataException("Invalid contract ID.");
            Directory.CreateDirectory(root);
            string target = Path.Combine(root, run.ToString("D") + ".json");
            if (File.Exists(target)) return;
            SaveFile(target, JsonConvert.SerializeObject(summary, Json), false);
        }

        public List<RunSummary> Read()
        {
            var results = new List<RunSummary>();
            if (!Directory.Exists(root)) return results;
            foreach (string file in Directory.EnumerateFiles(root, "*.json").Take(10000))
            {
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out _) || new FileInfo(file).Length > 16384) continue;
                try
                {
                    var value = JsonConvert.DeserializeObject<RunSummary>(File.ReadAllText(file), PublicContentClient.Json);
                    if (value?.RunId != null && value.LastTick > 0) results.Add(value);
                }
                catch (Exception error) when (error is JsonException || error is IOException || error is UnauthorizedAccessException) { }
            }
            return results.OrderByDescending(row => row.FinishedAt).ToList();
        }

        public string SlotRun(string slot, string hash = null)
        {
            string path = LinkPath(slot);
            if (!File.Exists(path) || new FileInfo(path).Length > 100) return null;
            var parts = File.ReadAllText(path).Split('\n');
            return parts.Length == 2 && Guid.TryParseExact(parts[0], "D", out _) &&
                (hash == null || string.Equals(hash, parts[1], StringComparison.Ordinal)) ? parts[0] : null;
        }

        public void LinkSlot(string slot, string run, string hash)
        {
            if (Guid.TryParseExact(run, "D", out _) && hash?.Length == 64)
                SaveFile(LinkPath(slot), run + "\n" + hash, true);
        }

        public static string HistoricalId(string ruleset, uint seed, string hash)
        {
            using var sha = SHA256.Create();
            byte[] fingerprint = sha.ComputeHash(Encoding.UTF8.GetBytes(ruleset + "/" + seed + "/" + hash));
            var id = new byte[16];
            Array.Copy(fingerprint, id, 16);
            id[7] = (byte)((id[7] & 15) | 80);
            id[8] = (byte)((id[8] & 63) | 128);
            return new Guid(id).ToString("D");
        }

        private string LinkPath(string slot)
        {
            if (string.IsNullOrEmpty(slot) || slot.Length > 32 ||
                !slot.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_'))
                throw new InvalidDataException("Invalid slot name.");
            return Path.Combine(root, "slots", slot + ".link");
        }

        private static void SaveFile(string path, string value, bool replace)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(value);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                if (replace && File.Exists(path)) File.Replace(temp, path, null);
                else if (replace || !File.Exists(path)) File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    public sealed class StatisticsView
    {
        public long Contracts, Won, Lost;
        public double? WinRate, MedianTicks, MedianDays;
        public RunRow[] Items;
        public OutcomePeriod[] Outcomes;
        public DeliveryMetric[] Delivery;
        public FinanceMetric[] Finance;
        public string Timezone, AsOf, NextCursor;
    }

    public sealed class DeliveryMetric { public string Kind, Unit; public long Quantity; }
    public sealed class FinanceMetric { public string Ruleset, Unit; public decimal? AverageCash; public long? DeliveryRevenue; }
    public sealed class RunRow { public RunSummary Summary; public string ReceivedAt, EffectiveAt, EffectiveLocalDate; }
    public sealed class OutcomePeriod { public string Period; public long Won, Lost, Unknown; }
}
