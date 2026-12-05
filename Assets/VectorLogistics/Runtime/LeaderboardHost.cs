using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameHost
    {
        private LeaderboardJournal rankedJournal;
        private LeaderboardLocalFile rankedAttempt;
        private byte[] rankedResult;
        private string rankedRoot;
        internal bool HasRankedResult => rankedAttempt != null && rankedResult != null;

        internal void StartRankedContract(LeaderboardAttempt permit, string owner)
        {
            var fixedGame = permit?.Configuration;
            if (fixedGame == null || !Guid.TryParseExact(permit.AttemptId, "D", out _) ||
                permit.State != "issued" || permit.ExpiresAt <= DateTimeOffset.UtcNow ||
                !Enum.TryParse(fixedGame.Difficulty, true, out IndustryDifficulty difficulty) || !Enum.IsDefined(typeof(IndustryDifficulty), difficulty))
                throw new InvalidDataException("Invalid contract permit.");
            var setup = EventRules.NewGame(difficulty, fixedGame.Seed);
            var candidate = RivalReplayStore.Create(setup.Config, fixedGame.Seed, fixedGame.InitialHash);
            if (candidate.ConfigHash != fixedGame.ConfigHash || candidate.PresetId != fixedGame.PresetId ||
                candidate.Contract.RulesVersion != fixedGame.Ruleset || candidate.Contract.GeneratorVersion != fixedGame.Generator ||
                candidate.Strategy != fixedGame.Strategy || candidate.SchemaVersion != fixedGame.JournalVersion ||
                setup.Config.DayTicks != fixedGame.DayTicks || setup.Config.DeadlineTicks != fixedGame.DeadlineTicks ||
                setup.Product.ToString() != fixedGame.Product || setup.Quantity != fixedGame.Quantity)
                throw new InvalidDataException("Incompatible ranked contract.");
            StartNewContractFromUi(fixedGame.Seed, difficulty, () =>
            {
                if (Hex(Simulation.ComputeLogicalHash()) != fixedGame.InitialHash || Rival?.Summary.Failure != RivalFailure.None)
                {
                    Ui.Toast(L.Text("leaderboard.journalLost"));
                    return;
                }
                rankedRoot = RankedPath(owner);
                rankedAttempt = new LeaderboardLocalFile { AttemptId = permit.AttemptId, ExpiresAt = permit.ExpiresAt };
                rankedJournal = new LeaderboardJournal(candidate);
            });
        }

        private string RankedPath(string owner)
        {
            using var sha = SHA256.Create();
            string key = Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(owner)));
            return Path.Combine(dataRoot, "RankedContracts", key.Substring(0, 32));
        }
        private static string Hex(byte[] hash) => CanonicalStateWriter.Hex(hash);

        internal void ClearRankedContract()
        {
            rankedAttempt = null;
            rankedJournal = null;
            rankedResult = null;
            rankedRoot = null;
        }

        internal void RevokeRankedConsent(string owner)
        {
            ClearRankedContract();
            var root = RankedPath(owner);
            if (!Directory.Exists(root)) return;
            foreach (var file in Directory.EnumerateFiles(root, "*.ranked")) TryDelete(file);
        }

        private LeaderboardLocalFile CaptureRankedSlot(string slot, LogicalSnapshot snapshot, RivalSnapshot rival)
        {
            if (rankedJournal == null || rankedAttempt.ExpiresAt <= DateTimeOffset.UtcNow || rival?.World == null) return null;
            var playerHash = Hex(CanonicalStateWriter.Hash(snapshot.State));
            var rivalHash = Hex(CanonicalStateWriter.Hash(rival.World));
            var prefix = rankedJournal.Capture(playerHash, rivalHash);
            return prefix == null ? null : new LeaderboardLocalFile {
                Slot = slot, LogicalHash = playerHash, Replay = prefix,
                AttemptId = rankedAttempt.AttemptId, ExpiresAt = rankedAttempt.ExpiresAt
            };
        }

        private void SaveRankedSlot(LeaderboardLocalFile captured, string root, string logicalHash)
        {
            if (captured == null || captured.LogicalHash != logicalHash || rankedAttempt?.AttemptId != captured.AttemptId || root != rankedRoot) return;
            try { captured.Write(Path.Combine(root, "checkpoint.ranked")); }
            catch (Exception error) when (RankedIo(error)) { Ui.Toast(L.Text("leaderboard.journalLost")); }
        }

        private bool RestoreRankedSlot(string slot, bool backup, string owner)
        {
            if (backup || owner == null || Rival == null) return false;
            var root = RankedPath(owner);
            var path = Path.Combine(root, "checkpoint.ranked");
            try
            {
                var checkpoint = LeaderboardLocalFile.Read(path);
                if (checkpoint == null || checkpoint.Slot != slot || checkpoint.ExpiresAt <= DateTimeOffset.UtcNow ||
                    checkpoint.LogicalHash != savedHash) return false;
                var rival = Rival.Capture();
                var journal = LeaderboardJournal.Resume(checkpoint.Replay, Simulation, rival);
                if (journal == null) return false;
                File.Delete(path);
                rankedRoot = root;
                rankedAttempt = checkpoint;
                rankedJournal = journal;
                if (Simulation.Result != Outcome.Running) FinalizeRankedJournal();
                return true;
            }
            catch (Exception error) when (RankedIo(error)) { return false; }
        }

        private void FinalizeRankedJournal()
        {
            if (rankedJournal == null) return;
            rankedResult = rankedJournal.Finish(Hex(Simulation.ComputeLogicalHash()), Rival?.Capture().WorldHash);
            if (rankedResult == null) Ui.Toast(L.Text("leaderboard.journalLost"));
        }

        internal string[] PendingRankedAttempts(string owner)
        {
            var root = RankedPath(owner);
            if (!Directory.Exists(root)) return Array.Empty<string>();
            var ids = new System.Collections.Generic.List<string>();
            foreach (var path in Directory.EnumerateFiles(root, "*.ranked"))
            {
                try
                {
                    var record = LeaderboardLocalFile.Read(path);
                    if (record?.Key != null) ids.Add(record.AttemptId);
                }
                catch (Exception error) when (RankedIo(error)) { }
            }
            return ids.ToArray();
        }

        internal async Task<LeaderboardAttempt> SendRankedResult(GameAccountClient client, string owner, string attemptId, CancellationToken token)
        {
            var root = RankedPath(owner);
            var id = attemptId ?? rankedAttempt?.AttemptId;
            if (!Guid.TryParseExact(id, "D", out var attempt)) throw new InvalidDataException("Missing ranked result.");
            var path = Path.Combine(root, attempt.ToString("N") + ".ranked");
            var record = LeaderboardLocalFile.Read(path);
            if (record == null && rankedRoot == root && rankedAttempt?.AttemptId == id && rankedResult != null)
            {
                if (rankedAttempt.ExpiresAt <= DateTimeOffset.UtcNow) throw new OnlineApiException(410, "attempt_expired");
                record = new LeaderboardLocalFile { Key = Guid.NewGuid().ToString("D"), AttemptId = id,
                    ExpiresAt = rankedAttempt.ExpiresAt, Replay = rankedResult };
                record.Write(path);
            }
            if (record == null) throw new InvalidDataException("Missing explicit upload.");
            try
            {
                var status = await client.Authenticated<LeaderboardAttempt>("GET", "me/leaderboard/attempts/" + id, null, L.Language, token);
                if (status.State == "issued" || status.State == "retryable")
                    status = await client.SubmitLeaderboard(id, record.Key, record.Replay, L.Language, token);
                if (status.State != "queued" && status.State != "verifying" && status.State != "issued" && status.State != "retryable")
                    TryDelete(path);
                return status;
            }
            catch (OnlineApiException error) when (error.Status == 404 || error.Status == 410 || error.Status == 413 ||
                error.Code == "consent_required" || error.Code == "replay_conflict")
            {
                TryDelete(path);
                throw;
            }
        }

        private static bool RankedIo(Exception error) => error is IOException || error is UnauthorizedAccessException || error is JsonException;
        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (Exception error) when (RankedIo(error)) { }
        }
    }
}
