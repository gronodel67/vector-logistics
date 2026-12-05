using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace VectorLogistics.Infrastructure
{
    public sealed class CloudJournal
    {
        private readonly GameAccountClient client;
        private readonly string root;
        private readonly SavePathPolicy slots;
        private readonly SaveStore saves;
        public CancellationToken Session { get; }
        private readonly SemaphoreSlim operation = new SemaphoreSlim(1, 1);

        public CloudJournal(GameAccountClient client, string path, string localSaves, SaveStore saves)
        {
            this.client = client;
            this.saves = saves;
            Session = client.SessionToken;
            root = path;
            slots = new SavePathPolicy(localSaves);
        }

        public CloudLink Link(string slot) => Read<CloudLink>(PathFor(slot, ".binding.json"));

        public void SetAutomatic(string slot, bool enabled)
        {
            var link = Link(slot);
            if (link == null) return;
            link.Automatic = enabled;
            Write(PathFor(slot, ".binding.json"), link);
        }

        public async Task<CloudVersion> Upload(string slot, string build, string runId, string locale, CancellationToken cancellation,
            string expectedEtag = null, bool fork = false)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, Session);
            cancellation = lifetime.Token;
            await operation.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                string journal = PathFor(slot, ".upload.json");
                var existing = Read<CloudRequest>(journal);
                var link = Link(slot);
                var request = existing;
                if (request == null)
                {
                    string pending = PathFor(slot, "." + Guid.NewGuid().ToString("N") + ".snapshot");
                    var known = await Task.Run(() => Capture(slot, pending, build, runId), cancellation).ConfigureAwait(false);
                    request = new CloudRequest {
                        Snapshot = pending, SlotId = link?.CloudSlotId ?? Guid.NewGuid().ToString("D"),
                        Sha256 = known.sha, IdempotencyKey = Guid.NewGuid().ToString("N"),
                        Etag = link?.Etag, Metadata = known.metadata
                    };
                }
                bool changed = request.Resolve(expectedEtag, fork, link?.CloudSlotId);
                if (existing == null || changed)
                    Write(journal, request);
                NeedSnapshot(slot, request.Snapshot);
                CloudVersion published;
                try
                {
                    published = await client.UploadCloud(request, locale, cancellation).ConfigureAwait(false);
                }
                catch (OnlineApiException error) when (error.CloudCurrent != null && error.Status == 412)
                {
                    if (error.CloudCurrent.Sha256 == request.Sha256 && !error.CloudCurrent.Deleted)
                        published = error.CloudCurrent;
                    else
                        throw new CloudConflictException(error.CloudCurrent, request);
                }

                SaveLink(slot, published, link?.Automatic == true);
                ClearPending(slot, journal, request);
                return published;
            }
            finally { operation.Release(); }
        }

        public async Task Take(string local, CloudVersion chosen, string locale, bool bind, bool requireCurrent, CancellationToken cancellation)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, Session);
            cancellation = lifetime.Token;
            await operation.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                Directory.CreateDirectory(root);
                string temp = PathFor(local, "." + Guid.NewGuid().ToString("N") + ".snapshot");
                try
                {
                    await client.DownloadCloud(chosen, temp, locale, cancellation).ConfigureAwait(false);
                    if (requireCurrent)
                    {
                        var latest = await client.Authenticated<OnlinePage<CloudVersion>>("GET", "cloud/slots/" +
                            chosen.CloudSlotId + "/versions", null, locale, cancellation).ConfigureAwait(false);
                        if (latest?.Items?.FirstOrDefault()?.Etag != chosen.Etag)
                            throw new CloudConflictException(latest?.Items?.FirstOrDefault(), null);
                    }
                    await saves.InstallRemote(local, temp, cancellation).ConfigureAwait(false);
                    if (bind)
                    {
                        SaveLink(local, chosen, Link(local)?.Automatic == true);
                        string journal = PathFor(local, ".upload.json");
                        var pending = Read<CloudRequest>(journal);
                        if (pending != null) ClearPending(local, journal, pending);
                    }
                }
                finally { RemoveSnapshot(local, temp); }
            }
            finally { operation.Release(); }
        }

        private (string sha, CloudMetadata metadata) Capture(string slot, string snapshot, string build, string runId)
        {
            Directory.CreateDirectory(root);
            string source = slots.Slot(slot);
            try
            {
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var output = new FileStream(snapshot, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (input.Length > 131L * 1024 * 1024) throw new InvalidDataException("SaveLimitsExceeded");
                    input.CopyTo(output);
                    output.Flush(true);
                }
                var save = SaveValidator.ValidateFile(snapshot, null);
                using var hash = SHA256.Create();
                using var file = File.OpenRead(snapshot);
                return (GameAccountClient.Digest(hash.ComputeHash(file)), new CloudMetadata {
                    DisplayName = slot, Ruleset = save.Config.RulesVersion, LastTick = save.State.Tick,
                    ClientBuild = build, RunId = runId
                });
            }
            catch { RemoveSnapshot(slot, snapshot); throw; }
        }

        private void SaveLink(string slot, CloudVersion version, bool auto)
        {
            Write(PathFor(slot, ".binding.json"), new CloudLink {
                LocalSlot = slot, CloudSlotId = version.CloudSlotId, Etag = version.Etag,
                Hash = version.Sha256, Revision = version.Revision, Automatic = auto
            });
        }

        private void ClearPending(string slot, string journal, CloudRequest pending)
        {
            File.Delete(journal);
            RemoveSnapshot(slot, pending.Snapshot);
        }

        private string PathFor(string slot, string suffix)
        {
            slots.Slot(slot);
            return Path.Combine(root, slot + suffix);
        }

        private void NeedSnapshot(string slot, string snapshot)
        {
            if (snapshot?.StartsWith(PathFor(slot, "."), StringComparison.OrdinalIgnoreCase) != true ||
                Path.GetDirectoryName(snapshot) != root || !snapshot.EndsWith(".snapshot", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid snapshot path.");
        }

        private void RemoveSnapshot(string slot, string snapshot)
        {
            try { NeedSnapshot(slot, snapshot); File.Delete(snapshot); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static T Read<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 16384) throw new InvalidDataException("Cloud journal too large.");
            return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), PublicContentClient.Json);
        }

        private void Write(string path, object value)
        {
            Directory.CreateDirectory(root);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] data = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value));
                    file.Write(data, 0, data.Length);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
