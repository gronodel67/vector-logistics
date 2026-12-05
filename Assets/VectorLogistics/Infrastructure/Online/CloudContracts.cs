using System;

namespace VectorLogistics.Infrastructure
{
    public sealed class CloudVersion
    {
        public string CloudSlotId, Etag, Sha256, CreatedAt;
        public long Revision, Bytes;
        public int? Format;
        public bool Deleted;
        public CloudMetadata Metadata;
    }

    public sealed class CloudMetadata
    {
        public string DisplayName, RunId, Ruleset, ClientBuild;
        public long LastTick;
    }

    public sealed class CloudRequest
    {
        public string Snapshot, SlotId, IdempotencyKey, Etag, Sha256;
        public string ForkBaseEtag, ForkSourceSlot;
        public CloudMetadata Metadata;

        internal bool Resolve(string selectedEtag, bool fork, string boundSlot)
        {
            if (selectedEtag == null)
            {
                if (fork) throw new ArgumentException("A fork requires a selected revision.", nameof(selectedEtag));
                return false;
            }
            if (fork)
            {
                if (ForkBaseEtag == selectedEtag) return false;
                ForkSourceSlot ??= boundSlot ?? SlotId;
                ForkBaseEtag = selectedEtag;
                SlotId = Guid.NewGuid().ToString("D");
                Etag = null;
            }
            else
            {
                string original = ForkSourceSlot ?? boundSlot ?? SlotId;
                if (SlotId == original && Etag == selectedEtag) return false;
                SlotId = original;
                Etag = selectedEtag;
                ForkBaseEtag = ForkSourceSlot = null;
            }
            IdempotencyKey = Guid.NewGuid().ToString("N");
            return true;
        }
    }

    public sealed class CloudLink
    {
        public string LocalSlot, CloudSlotId, Etag, Hash;
        public long Revision;
        public bool Automatic;
    }

    public sealed class CloudConflictException : Exception
    {
        public readonly CloudVersion Current;
        public readonly CloudRequest Local;

        public CloudConflictException(CloudVersion current, CloudRequest local)
            : base("Cloud revision changed.") { Current = current; Local = local; }
    }
}
