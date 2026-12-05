using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class PlayerJournal : IDisposable
    {
        private const int ExportLimit = 32 * 1024;
        private const int MaximumLine = 512;
        private const int RecentLimit = 160;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly HashSet<string> Events = new HashSet<string>(StringComparer.Ordinal)
        {
            "session_start", "session_loaded", "command_queued", "command_rejected",
            "construction_queued", "construction_started", "construction_completed", "construction_blocked",
            "recruitment_ordered", "recruitment_arrived", "worker_left", "route_assigned", "route_blocked",
            "cargo_delivered", "production_started", "production_blocked", "contract_won", "contract_lost",
            "rival_finished", "rival_error", "daily_hash", "performance_sample",
            "save_failed", "load_failed", "result_log_failed", "RegionalWarning", "RegionalStarted",
            "RegionalRecovered", "StrikeRisk", "FireContained", "SurveyComplete", "FreightTransfer",
            "RepairOrdered", "RepairComplete"
        };

        [Serializable]
        public sealed class Entry
        {
            public string Type;
            public long Tick, Entity;
            public Reason Reason;
            public string Hash;
            public long Quantity;
        }

        private readonly string directory;
        private readonly Queue<string> recent = new Queue<string>(RecentLimit);
        private LocalTrace writer;
        private string last;
        private bool readHistory;
        public bool WriteFailed { get; private set; }

        public PlayerJournal(string directory) { this.directory = directory; }

        public void Record(string type, long tick, long entity, Reason reason=Reason.None, string hash=null, long quantity=0)
        {
            if (!Events.Contains(type)) return;
            var line = Encode(new Entry {Type=type, Tick=tick, Entity=entity, Reason=reason, Hash=hash ?? "", Quantity=quantity});
            if (line == null || last == line) return;
            last = line;
            Remember(line);
            if (WriteFailed) return;
            try
            {
                if (writer == null) writer = new LocalTrace(directory);
                writer.EventLine(line);
            }
            catch (IOException) { DisableWriter(); }
            catch (UnauthorizedAccessException) { DisableWriter(); }
        }

        private void DisableWriter()
        {
            WriteFailed = true;
            try { writer?.Dispose(); }
            catch (IOException) { }
            finally { writer = null; }
        }

        private void Remember(string line)
        {
            if (recent.Count == RecentLimit) recent.Dequeue();
            recent.Enqueue(line);
        }

        private static string Encode(Entry entry)
        {
            if (entry == null || !Events.Contains(entry.Type) || entry.Tick < 0 || entry.Entity < 0 ||
                !Enum.IsDefined(typeof(Reason), entry.Reason) || (entry.Hash != "" && !IsHash(entry.Hash)))
                return null;
            return Utf8.GetString(StrictJson.Encode(entry));
        }

        private static bool IsHash(string value) =>
            value?.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        private IEnumerable<string> ReadTail(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long start = Math.Max(0, file.Length-ExportLimit);
                file.Position = start;
                var bytes = new byte[ExportLimit];
                int count = 0, got;
                while (count < bytes.Length && (got=file.Read(bytes,count,bytes.Length-count)) > 0) count+=got;
                int offset = start == 0 ? 0 : Array.IndexOf(bytes,(byte)'\n',0,count)+1;
                if (start != 0 && offset == 0) yield break;
                while (offset < count)
                {
                    int end = Array.IndexOf(bytes,(byte)'\n',offset,count-offset);
                    if (end < 0) yield break;
                    int length = end-offset;
                    if (length > 0 && length <= MaximumLine)
                    {
                        string line = null;
                        try { line=Encode(StrictJson.Decode<Entry>(Utf8.GetBytes(Utf8.GetString(bytes,offset,length).TrimEnd('\r')))); }
                        catch (Exception error) when (error is InvalidDataException || error is ArgumentException) { }
                        if (line != null) yield return line;
                    }
                    offset=end+1;
                }
            }
        }

        private void ReadHistory()
        {
            if (readHistory) return;
            readHistory = true;
            try
            {
                var paths = Enumerable.Range(0,3).Select(i=>new FileInfo(Path.Combine(directory,"events-"+i+".jsonl")))
                    .Where(info=>info.Exists).OrderBy(info=>info.LastWriteTimeUtc);
                // Reuse the disk tail on a fresh run. Recent already holds the live session.
                if (recent.Count == 0)
                    foreach (var file in paths)
                        foreach (var line in ReadTail(file.FullName)) Remember(line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public string Preview(string build, GameState state, GameConfig config, HostSettings settings)
        {
            ReadHistory();
            var header = new StringBuilder();
            void Add(string field, object value) => header.Append(field).Append('=')
                .Append(Convert.ToString(value,CultureInfo.InvariantCulture)).Append('\n');
            Add("build", SafeToken(build));
            Add("platform", Application.platform);
            Add("os_version", Environment.OSVersion.Version);
            Add("cpu_threads", SystemInfo.processorCount);
            Add("ram_mib", SystemInfo.systemMemorySize);
            Add("gpu_vendor_id", SystemInfo.graphicsDeviceVendorID);
            Add("gpu_device_id", SystemInfo.graphicsDeviceID);
            Add("vram_mib", SystemInfo.graphicsMemorySize);
            Add("graphics_api", SystemInfo.graphicsDeviceType);
            Add("graphics_version", GraphicsVersion(SystemInfo.graphicsDeviceVersion));
            Add("quality", settings.Quality.ToString());
            if (state != null)
            {
                Add("seed",state.Seed);
                Add("tick",state.Tick);
                Add("preset",SafeToken(config.PresetId));
                Add("rules",SafeToken(config.RulesVersion));
                if (config.Industry != null) Add("difficulty",config.Industry.Difficulty);
                if (IsHash(state.ConfigHash)) Add("config_sha256",state.ConfigHash);
            }
            Add("journal_write_failed",WriteFailed);
            var lines = new Stack<string>();
            int length = Utf8.GetByteCount(header.ToString());
            foreach (var line in recent.Reverse())
            {
                int size = Utf8.GetByteCount(line)+1;
                if (length+size > ExportLimit) break;
                length+=size;
                lines.Push(line);
            }
            foreach (var line in lines) header.Append(line).Append('\n');
            return header.ToString();
        }

        private static string SafeToken(string value) =>
            !string.IsNullOrEmpty(value) && value.Length <= 64 &&
            value.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' ||
                           c >= '0' && c <= '9' || c == '.' || c == '-' || c == '_') ? value : "unknown";

        private static string GraphicsVersion(string value)
        {
            // Driver descriptions may contain arbitrary vendor text. Keep a version number only.
            var version = System.Text.RegularExpressions.Regex.Match(value ?? "", @"\b\d{1,5}(?:\.\d{1,5}){1,3}\b");
            return version.Success ? version.Value : "unknown";
        }

        public void Dispose() { writer?.Dispose(); }
    }
}
