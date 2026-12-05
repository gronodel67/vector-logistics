using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class LeaderboardJournal
    {
        private const int MaxCommands = 20_000;
        private readonly RivalReplay replay;
        private readonly List<RivalDecisionRecord> pending = new List<RivalDecisionRecord>();
        private bool saturated;
        public bool Available => !saturated;

        public LeaderboardJournal(RivalReplay replay) => this.replay = replay;

        public void Submit(long tick, GameCommand command, CommandReceipt admission)
        {
            if (!CanRecord(1)) return;
            pending.Add(new RivalDecisionRecord {
                Goal = "player", ObservationTick = tick, Command = CanonicalStateWriter.Clone(command),
                Admission = CanonicalStateWriter.Clone(admission)
            });
        }

        public void Observe(TickResult tick)
        {
            if (saturated) return;
            foreach (var record in pending)
                record.Result = tick.Commands.FirstOrDefault(receipt => receipt.Sequence == record.Command.Sequence);
            replay.Player.Observe(tick, pending);
            pending.Clear();
        }

        public void ObserveRival(TickResult tick, IReadOnlyList<RivalDecisionRecord> decisions)
        {
            if (CanRecord(decisions.Count)) replay.Rival.Observe(tick, decisions);
        }

        private bool CanRecord(int extra)
        {
            saturated |= replay.Player.Decisions.Count + replay.Rival.Decisions.Count + pending.Count + extra > MaxCommands;
            if (saturated) pending.Clear();
            return !saturated;
        }

        public byte[] Capture(string playerHash, string rivalHash)
        {
            if (!Available || string.IsNullOrEmpty(rivalHash)) return null;
            replay.Player.FinalHash = playerHash;
            replay.Rival.FinalHash = rivalHash;
            var bytes = StrictJson.Encode(new LeaderboardPrefix { Replay = replay, Pending = pending });
            return bytes.Length <= GameAccountClient.LeaderboardReplayLimit ? bytes : null;
        }

        public byte[] Finish(string playerHash, string rivalHash)
        {
            if (!Available || pending.Count != 0 || replay.Player.Outcome == Outcome.Running || string.IsNullOrEmpty(rivalHash)) return null;
            replay.Player.FinalHash = playerHash;
            replay.Rival.FinalHash = rivalHash;
            var bytes = StrictJson.Encode(replay);
            return bytes.Length <= GameAccountClient.LeaderboardReplayLimit ? bytes : null;
        }

        public static LeaderboardJournal Resume(byte[] bytes, Simulation player, RivalSnapshot rival)
        {
            var prefix = StrictJson.Decode<LeaderboardPrefix>(bytes, SaveValidator.RivalFormatVersion);
            var replay = prefix.Replay;
            if (rival?.World == null || replay.Player.FinalHash != CanonicalStateWriter.Hex(player.ComputeLogicalHash()) ||
                replay.Rival.FinalHash != rival.WorldHash || replay.Player.FinalTick != player.CurrentTick ||
                replay.Player.Outcome != player.Result || replay.Rival.FinalTick != rival.ConfirmedTick ||
                replay.Seed != rival.World.Seed || replay.ConfigHash != rival.World.ConfigHash ||
                replay.Player.Decisions.Count + replay.Rival.Decisions.Count + prefix.Pending.Count > MaxCommands)
                return null;
            var journal = new LeaderboardJournal(replay);
            journal.pending.AddRange(prefix.Pending);
            return journal;
        }

        private sealed class LeaderboardPrefix
        {
            public RivalReplay Replay;
            public List<RivalDecisionRecord> Pending;
        }
    }

    public sealed class LeaderboardLocalFile
    {
        public string Slot, LogicalHash, AttemptId, Key;
        public DateTimeOffset ExpiresAt;
        public byte[] Replay;

        public void Write(string path)
        {
            byte[] data = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(this));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var bytes = new byte[data.Length + 48];
            Array.Copy(BitConverter.GetBytes(SaveValidator.RivalFormatVersion), 0, bytes, 8, 4);
            using var sha = SHA256.Create();
            Array.Copy(sha.ComputeHash(data), 0, bytes, 16, 32);
            Array.Copy(data, 0, bytes, 48, data.Length);
            AtomicFileWriter.Write(path, null, bytes, value => Decode(value));
        }

        public static LeaderboardLocalFile Read(string path)
        {
            if (!File.Exists(path)) return null;
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (source.Length < 48 || source.Length > 6 * 1024 * 1024) throw new InvalidDataException("Invalid ranked checkpoint.");
            using var reader = new BinaryReader(source);
            return Decode(reader.ReadBytes((int)source.Length));
        }

        private static LeaderboardLocalFile Decode(byte[] bytes)
        {
            using var sha = SHA256.Create();
            if (bytes.Length < 48 || !bytes.Skip(16).Take(32).SequenceEqual(sha.ComputeHash(bytes, 48, bytes.Length - 48)))
                throw new InvalidDataException("Ranked checkpoint checksum.");
            var record = JsonConvert.DeserializeObject<LeaderboardLocalFile>(Encoding.UTF8.GetString(bytes, 48, bytes.Length - 48));
            if (record?.Replay == null || record.Replay.Length > GameAccountClient.LeaderboardReplayLimit ||
                !Guid.TryParseExact(record.AttemptId, "D", out _))
                throw new InvalidDataException("Invalid ranked checkpoint.");
            return record;
        }
    }
}
