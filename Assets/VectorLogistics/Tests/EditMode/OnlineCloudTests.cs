using NUnit.Framework;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class OnlineCloudTests
    {
        [Test]
        public void LostForkReplyKeepsRequestIdentityAndChangingChoiceUsesOriginalSlot()
        {
            var request = new CloudRequest { SlotId = "original", Etag = "r1", IdempotencyKey = "before",
                Snapshot = "local.snapshot", Sha256 = "local-hash" };
            Assert.That(request.Resolve("r2", true, "original"), Is.True);
            string fork = request.SlotId, key = request.IdempotencyKey;
            Assert.That(fork, Is.Not.EqualTo("original"));
            Assert.That(request.Etag, Is.Null);

            Assert.That(request.Resolve("r2", true, "original"), Is.False);
            Assert.That(request.SlotId, Is.EqualTo(fork));
            Assert.That(request.IdempotencyKey, Is.EqualTo(key));

            Assert.That(request.Resolve("r3", false, "original"), Is.True);
            Assert.That(request.SlotId, Is.EqualTo("original"));
            Assert.That(request.Etag, Is.EqualTo("r3"));
            Assert.That(request.Sha256, Is.EqualTo("local-hash"));
            Assert.That(request.Snapshot, Is.EqualTo("local.snapshot"));
        }
    }
}
