using System;
using System.IO;
using System.Linq;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public static class ReplayStore
    {
        public static ReplayDto Read(byte[] bytes,GameConfig config)
        {
            bool industry=config.Industry!=null;
            var replay=StrictJson.Decode<ReplayDto>(bytes,config.Events!=null?SaveValidator.EventFormatVersion:industry?7:config.Town==null?0:6);
            if(replay.SchemaVersion!=(config.Events!=null?3:industry?2:1) || (replay.Industry!=null)!=industry || replay.PresetId!=config.PresetId || replay.ConfigHash!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)) || replay.FinalTick<1 || replay.FinalTick>(industry?config.DeadlineTicks:36000) || replay.Commands==null || replay.Commands.Count>(industry?IndustryRules.HistoryLimit:65536) || replay.Hashes==null || replay.Hashes.Count>128)throw new InvalidDataException("ConfigInvalid");
            if(replay.Commands.Any(c=>c.ProtocolVersion!=1 || (c.Repair!=null)!=(c.Kind==CommandKind.Repair) || c.Repair!=null && config.Events==null || c.SenderId!=1 || c.Sequence==0 || c.TargetTick<1 || c.TargetTick>replay.FinalTick) || replay.Commands.Select(c=>c.Sequence).Distinct().Count()!=replay.Commands.Count)throw new InvalidDataException("SaveInvariantFailed");
            if(industry)
            {
                var assignment=IndustryRules.Assign(config.Industry,replay.Seed);
                var contract=replay.Industry;
                if(contract.RulesVersion!=config.RulesVersion || contract.GeneratorVersion!=config.GeneratorVersion ||
                    contract.Difficulty!=config.Industry.Difficulty || contract.Product!=assignment.Product || contract.Quantity!=assignment.Quantity)
                    throw new InvalidDataException("ConfigInvalid");
            }
            return replay;
        }
        public static void Write(string path,ReplayDto replay) {File.WriteAllBytes(path,StrictJson.Encode(replay));}
    }
}
