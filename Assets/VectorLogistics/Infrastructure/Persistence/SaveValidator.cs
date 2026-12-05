using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public static class SaveValidator
    {
        public const int HeaderLength=48;
        public const int FormatVersion=4;
        public const int FreightFormatVersion=5;
        public const int TownFormatVersion=6;
        public const int IndustryFormatVersion=7;
        public const int EventFormatVersion=8;
        public const int RivalFormatVersion=9;
        public static bool IndustrialFormat(int version) => version>=IndustryFormatVersion&&version<=RivalFormatVersion;
        public static int FormatFor(GameState state) => state.Events!=null?EventFormatVersion:state.Industry!=null?IndustryFormatVersion:state.Town!=null?TownFormatVersion:state.Freight==null?FormatVersion:FreightFormatVersion;
        internal static int FormatFor(SnapshotDto dto) => dto.Rival==null?FormatFor(dto.State):RivalFormatVersion;
        public static byte[] Envelope(SnapshotDto dto)
        {
            int format=FormatFor(dto);
            if(dto.SchemaVersion!=FormatVersion && dto.SchemaVersion!=format)throw new InvalidDataException("SaveVersionUnsupported");
            var encoded=new SnapshotDto{SchemaVersion=format,Config=dto.Config,State=dto.State,LogicalHash=dto.LogicalHash,Host=dto.Host,Rival=dto.Rival};
            byte[] payload=StrictJson.Encode(encoded);if(payload.Length>StrictJson.PayloadLimit(format))throw new InvalidDataException("SaveLimitsExceeded");
            var envelope = new byte[HeaderLength + payload.Length];
            using(var stream=new MemoryStream(envelope,true))using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))using(var sha=SHA256.Create())
            {writer.Write(Encoding.ASCII.GetBytes("VLM0SAVE"));writer.Write((uint)format);writer.Write((uint)payload.Length);writer.Write(sha.ComputeHash(payload));writer.Write(payload);return envelope;}
        }
        internal static byte[] WriteRivalEnvelope(Stream stream, SnapshotDto dto)
        {
            stream.Position=HeaderLength;
            StrictJson.Encode(stream,dto);
            long length=stream.Position-HeaderLength;
            if(length>StrictJson.MaximumRivalPayload)throw new InvalidDataException("SaveLimitsExceeded");
            stream.Position=HeaderLength;
            using var sha=SHA256.Create();
            byte[] checksum=sha.ComputeHash(stream);
            stream.Position=0;
            using var writer=new BinaryWriter(stream,Encoding.UTF8,true);
            writer.Write(Encoding.ASCII.GetBytes("VLM0SAVE"));
            writer.Write((uint)RivalFormatVersion);writer.Write((uint)length);writer.Write(checksum);
            return checksum;
        }

        internal static bool MatchesRivalFile(string path,byte[] expectedChecksum,bool validateShape)
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            using var reader=new BinaryReader(stream,Encoding.UTF8,true);
            if(stream.Length<=HeaderLength || stream.Length>StrictJson.MaximumRivalPayload+HeaderLength ||
                Encoding.ASCII.GetString(reader.ReadBytes(8))!="VLM0SAVE" || reader.ReadUInt32()!=RivalFormatVersion ||
                reader.ReadUInt32()!=stream.Length-HeaderLength || !reader.ReadBytes(32).SequenceEqual(expectedChecksum))
                return false;
            using var sha=SHA256.Create();
            if(!sha.ComputeHash(stream).SequenceEqual(expectedChecksum))return false;
            if(validateShape)
            {
                stream.Position=HeaderLength;
                StrictJson.ValidateEncoding<SnapshotDto>(stream,RivalFormatVersion);
            }
            return true;
        }

        public static SnapshotDto Validate(byte[] bytes,GameConfig installed)
        {
            if(bytes==null)throw new InvalidDataException("SaveLimitsExceeded");
            using var stream=new MemoryStream(bytes,false);
            return ValidateStream(stream,installed);
        }
        internal static SnapshotDto ValidateFile(string path,GameConfig installed)
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            return ValidateStream(stream,installed);
        }
        private static SnapshotDto ValidateStream(Stream stream,GameConfig installed)
        {
            if(stream.Length<HeaderLength||stream.Length>StrictJson.MaximumRivalPayload+HeaderLength)throw new InvalidDataException("SaveLimitsExceeded");
            using(var reader=new BinaryReader(stream,Encoding.UTF8,true))using(var sha=SHA256.Create())
            {
                if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="VLM0SAVE")throw new InvalidDataException("SaveInvariantFailed");
                uint version=reader.ReadUInt32();if(version<3||version>RivalFormatVersion)throw new InvalidDataException("SaveVersionUnsupported");
                uint length=reader.ReadUInt32();if(length>StrictJson.PayloadLimit((int)version) || length!=stream.Length-HeaderLength)throw new InvalidDataException("SaveLimitsExceeded");
                byte[] checksum=reader.ReadBytes(32);
                if(!checksum.SequenceEqual(sha.ComputeHash(stream)))throw new InvalidDataException("SaveChecksumMismatch");
                stream.Position=HeaderLength;
                SnapshotDto dto;
                if(version==3){var legacy=StrictJson.Decode<LegacySnapshotDto>(stream,(int)version);if(legacy.SchemaVersion!=3)throw new InvalidDataException("SaveVersionUnsupported");dto=new SnapshotDto{Config=legacy.Config,State=legacy.State,LogicalHash=legacy.LogicalHash,Host=legacy.Host.Upgrade(legacy.State.Tick)};}
                else {dto=StrictJson.Decode<SnapshotDto>(stream,(int)version);if(dto.SchemaVersion!=version)throw new InvalidDataException("SaveVersionUnsupported");}
                if((version==3?FormatVersion:(int)version)!=FormatFor(dto))throw new InvalidDataException("SaveVersionUnsupported");
                if(installed==null)installed=PresetCatalog.Get(dto.Config.PresetId);
                installed.Validate();dto.Config.Validate();
                if(!CanonicalStateWriter.Hash(installed).SequenceEqual(CanonicalStateWriter.Hash(dto.Config)))throw new InvalidDataException("ConfigInvalid");
                if(dto.LogicalHash!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(dto.State)))throw new InvalidDataException("SaveChecksumMismatch");
                InvariantChecker.Validate(installed,dto.State,true);
                ValidateHost(dto.Host, installed, dto.State.Tick);
                if(dto.Rival!=null)ValidateRival(dto);
                return dto;
            }
        }
        internal static void ValidateRival(SnapshotDto dto,bool checkHashes=true)
        {
            var rival=dto.Rival;
            if(rival.SessionSchema!=RivalSnapshot.CurrentSchema || rival.Strategy!=RivalSnapshot.CurrentStrategy)
                throw new InvalidDataException("SaveVersionUnsupported");
            if(dto.Config.Events==null || rival.ConfirmedTick<0 || rival.ConfirmedTick>dto.Config.DeadlineTicks ||
                dto.State.Outcome==Outcome.Running && rival.ConfirmedTick>dto.State.Tick ||
                (rival.World==null)!=(rival.Failure!=RivalFailure.None))
                throw new InvalidDataException("SaveInvariantFailed");

            var plan=rival.Plan;
            if(rival.World!=null)
            {
                if(rival.World.Seed!=dto.State.Seed || rival.World.Tick!=rival.ConfirmedTick ||
                    rival.World.Industry==null || rival.World.Industry.Product!=dto.State.Industry.Product ||
                    rival.World.Industry.DeliveryTarget!=dto.State.Industry.DeliveryTarget ||
                    rival.World.ConfigHash!=dto.State.ConfigHash || rival.World.Pending.Count!=0)
                    throw new InvalidDataException("SaveInvariantFailed");
                InvariantChecker.Validate(dto.Config,rival.World,true);
                if(checkHashes && rival.WorldHash!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(rival.World)))
                    throw new InvalidDataException("SaveChecksumMismatch");
                int interval=RivalStrategy.Interval;
                long lastDecision=rival.ConfirmedTick==0?-1:(rival.ConfirmedTick-1)/interval*interval;
                ulong counters=rival.World.Receipts.Count==0?0:rival.World.Receipts.Max(receipt=>receipt.Sequence);
                if(plan.LastDecisionTick!=lastDecision || plan.Sequence<counters ||
                    plan.Sequence>(ulong)((lastDecision/interval+1)*RivalStrategy.CommandsPerDecision) ||
                    plan.Retries.Count>160 || plan.Retries.Select(retry=>retry.Key).Distinct(StringComparer.Ordinal).Count()!=plan.Retries.Count ||
                    plan.Retries.Any(retry=>string.IsNullOrEmpty(retry.Key) || retry.Key.Length>64 ||
                        retry.Until<rival.ConfirmedTick-interval || retry.Until>rival.ConfirmedTick+599 ||
                        retry.Reason==Reason.None || retry.Reason==Reason.Queued))
                    throw new InvalidDataException("SaveInvariantFailed");
            }
            else if(rival.WorldHash!="" || plan.Sequence!=0 || plan.LastDecisionTick!=-1 || plan.Retries.Count!=0 ||
                rival.Failure==RivalFailure.Initialization && rival.ConfirmedTick!=0)
                throw new InvalidDataException("SaveInvariantFailed");
            if(checkHashes && rival.SessionHash!=RivalSessionHash(dto))throw new InvalidDataException("SaveChecksumMismatch");
        }

        internal static string RivalSessionHash(SnapshotDto dto)
        {
            var rival=dto.Rival;
            return CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(new SessionDigest {
                Schema=rival.SessionSchema, Strategy=rival.Strategy, ConfigHash=dto.State.ConfigHash, PlayerHash=dto.LogicalHash,
                RivalHash=rival.WorldHash, Tick=rival.ConfirmedTick, Failure=rival.Failure, Plan=rival.Plan
            }));
        }
        private sealed class SessionDigest
        {
            public int Schema;
            public string Strategy, ConfigHash, PlayerHash, RivalHash;
            public long Tick;
            public RivalFailure Failure;
            public RivalPlanState Plan;
        }
        internal static void ValidateHost(HostMetadata host, GameConfig config, long tick)
        {
            host.Calendar.Validate(config.DeadlineTicks,tick);
            if(host.Speed!=0 && host.Speed!=1 && host.Speed!=2 && host.Speed!=4)throw new InvalidDataException("SaveInvariantFailed");
            if(host.ActiveMilliseconds<0 || host.PausedMilliseconds<0 || host.ActiveMilliseconds>31536000000L ||
                host.PausedMilliseconds>31536000000L || host.CameraXMillimeters<0 || host.CameraXMillimeters>config.WorldSize*4000 ||
                host.CameraZMillimeters<0 || host.CameraZMillimeters>config.WorldSize*4000 || host.CameraDistanceMillimeters<8000 ||
                host.CameraDistanceMillimeters>240000 || Math.Abs((long)host.CameraYawDegrees)>3600000)
                throw new InvalidDataException("SaveInvariantFailed");
        }
    }
}
