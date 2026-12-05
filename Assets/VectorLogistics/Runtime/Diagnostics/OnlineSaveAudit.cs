#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal static class OnlineSaveAudit
    {
        public static bool Run(string output, string fixtures)
        {
            var original = new SavePathPolicy(Path.Combine(fixtures, "before"));
            var downloaded = new SavePathPolicy(Path.Combine(fixtures, "after"));
            var source = new SaveStore(original.Root, PresetCatalog.Get("m0-test-v2"));
            var target = new SaveStore(downloaded.Root, PresetCatalog.Get("m0-test-v2"));
            var results = new List<object>();
            bool passed = true;
            foreach (int format in Enumerable.Range(3, 7))
            {
                string slot = "format-" + format;
                byte[] left = AtomicFileWriter.ReadBounded(original.Slot(slot));
                byte[] right = AtomicFileWriter.ReadBounded(downloaded.Slot(slot));
                var before = source.ValidateLoadAsync(slot, null).GetAwaiter().GetResult();
                var after = target.ValidateLoadAsync(slot, null).GetAwaiter().GetResult();
                string originalHash = before.Success ? CanonicalStateWriter.Hex(before.Candidate.ComputeLogicalHash()) : null;
                string restoredHash = after.Success ? CanonicalStateWriter.Hex(after.Candidate.ComputeLogicalHash()) : null;
                bool binary = BitConverter.ToInt32(right, 8) == format && left.SequenceEqual(right);
                bool logical = before.Success && after.Success && originalHash == restoredHash &&
                    (before.Rival == null) == (after.Rival == null);
                bool continued = false;
                if (logical)
                {
                    if (before.Candidate.Result == Outcome.Running) before.Candidate.Step();
                    if (after.Candidate.Result == Outcome.Running) after.Candidate.Step();
                    continued = before.Candidate.ComputeLogicalHash().SequenceEqual(after.Candidate.ComputeLogicalHash());
                }
                passed &= binary && logical && continued;
                results.Add(new {
                    format, bytes = right.Length, binary, logical, continued, originalHash, restoredHash,
                    before = before.Reason.ToString(), after = after.Reason.ToString()
                });
            }
            File.WriteAllText(Path.Combine(output, "online-save-parity.json"), SystemJson.Write(new { passed, results }));
            return passed;
        }
    }
}
#endif
