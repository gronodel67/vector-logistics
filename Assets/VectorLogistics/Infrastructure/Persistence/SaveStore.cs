using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public sealed class SaveStore
    {
        private readonly SavePathPolicy paths;
        private readonly GameConfig config;
        private static readonly ConcurrentDictionary<string,SemaphoreSlim> locks=new ConcurrentDictionary<string,SemaphoreSlim>();
        private sealed class VerifiedWrite
        {
            public readonly string Target;
            public readonly byte[] Fingerprint;
            public VerifiedWrite(string target, byte[] fingerprint) { Target = target; Fingerprint = fingerprint; }
        }
        private volatile VerifiedWrite lastVerifiedWrite;
        private volatile VerifiedWrite lastVerifiedRivalWrite;
        public SaveStore(string root,GameConfig config) {paths=new SavePathPolicy(root);this.config=CanonicalStateWriter.Clone(config);}
        public Task<SaveResult> SaveAsync(string slot,LogicalSnapshot snapshot) {return SaveAsync(slot,snapshot,new HostMetadata(),null);}
        public Task<SaveResult> SaveAsync(string slot,LogicalSnapshot snapshot,HostMetadata host,Action<int> fault=null)
            => SaveSessionAsync(slot,snapshot,host,null,fault);
        public async Task<SaveResult> SaveSessionAsync(string slot,LogicalSnapshot snapshot,HostMetadata host,RivalSnapshot rival,Action<int> fault=null,bool allowOverwrite=true)
        {
            // Capture on caller thread. The immutable copy cannot race the next tick.
            var copy=CanonicalStateWriter.Clone(snapshot.State);var metadata=CanonicalStateWriter.Clone(host);
            var rivalCopy=rival==null?null:CanonicalStateWriter.Clone(rival);
            string target;try{target=paths.Slot(slot);}catch(Exception e){return new SaveResult{Reason=Classify(e)};}
            var gate=locks.GetOrAdd(target,_=>new SemaphoreSlim(1,1));await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(()=>{
                    try
                    {
                        if(!allowOverwrite&&File.Exists(target))return new SaveResult{Reason=Reason.SaveWriteFailed};
                        var dto=new SnapshotDto{Config=config,State=copy,Host=metadata,LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(copy)),Rival=rivalCopy};
                        config.Validate();
                        InvariantChecker.Validate(config,copy,true);
                        SaveValidator.ValidateHost(metadata, config, copy.Tick);
                        if(rivalCopy!=null)
                        {
                            if(copy.ConfigHash!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(PresetCatalog.Get(config.PresetId))))
                                throw new InvalidDataException("ConfigInvalid");
                            dto.SchemaVersion=SaveValidator.RivalFormatVersion;
                            rivalCopy.WorldHash=rivalCopy.World==null?"":CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(rivalCopy.World));
                            rivalCopy.SessionHash=SaveValidator.RivalSessionHash(dto);
                            SaveValidator.ValidateRival(dto,false);
                            var verifiedRival=lastVerifiedRivalWrite;
                            byte[] checksum=null;
                            AtomicFileWriter.WriteStream(target,paths.Slot(slot,true),stream=>checksum=SaveValidator.WriteRivalEnvelope(stream,dto),
                                path=>{
                                    if(!SaveValidator.MatchesRivalFile(path,checksum,true))throw new InvalidDataException("SaveChecksumMismatch");
                                },fault,path=>{
                                    if(verifiedRival==null || verifiedRival.Target!=target ||
                                        !SaveValidator.MatchesRivalFile(path,verifiedRival.Fingerprint,false))
                                        SaveValidator.ValidateFile(path,null);
                                });
                            lastVerifiedRivalWrite=new VerifiedWrite(target,checksum);
                            return new SaveResult { Success=true,LogicalHash=dto.LogicalHash };
                        }
                        byte[] bytes = SaveValidator.Envelope(dto);
                        int format = SaveValidator.FormatFor(copy);
                        var verified = lastVerifiedWrite;
                        using var hash = SHA256.Create();
                        var fingerprint = hash.ComputeHash(bytes);
                        AtomicFileWriter.Write(target, paths.Slot(slot,true), bytes, readback =>
                        {
                            // The DTO has already passed all semantic checks. Validate
                            // the exact bytes read from disk and enforce the read quotas
                            // without allocating and revalidating an identical DTO.
                            if (!SameBytes(readback, bytes))
                                throw new InvalidDataException("SaveChecksumMismatch");
                            StrictJson.ValidateEncoding<SnapshotDto>(readback, SaveValidator.HeaderLength,
                                readback.Length - SaveValidator.HeaderLength, format);
                        }, fault, old =>
                        {
                            // Reuse validation only for the exact bytes already checked
                            // by this store after a successful write to the same slot.
                            if (verified == null || verified.Target != target ||
                                !hash.ComputeHash(old).SequenceEqual(verified.Fingerprint))
                                SaveValidator.Validate(old,null);
                        });
                        lastVerifiedWrite = new VerifiedWrite(target, fingerprint);
                        return new SaveResult { Success = true, LogicalHash = dto.LogicalHash };
                    }
                    catch(Exception e){return new SaveResult{Reason=Classify(e)};}
                }).ConfigureAwait(false);
            }
            finally{gate.Release();}
        }
        private static bool SameBytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
                if (first[index] != second[index]) return false;
            return true;
        }
        public Task<LoadResult> ValidateLoadAsync(string slot,GameConfig installed,bool backup=false)
        {
            return Task.Run(()=>{
                try
                {
                    var dto=SaveValidator.ValidateFile(paths.Slot(slot,backup),installed);
                    var configuration=installed??PresetCatalog.Get(dto.Config.PresetId);
                    return new LoadResult{Success=true,Candidate=Simulation.Restore(configuration,new LogicalSnapshot{State=dto.State}),
                        Host=dto.Host,Rival=dto.Rival==null?null:RivalSession.Restore(configuration,dto.Rival)};
                }
                catch(Exception e){return new LoadResult{Reason=Classify(e)};}
            });
        }
        internal async Task InstallRemote(string slot, string source, CancellationToken cancellation)
        {
            string target = paths.Slot(slot);
            var gate = locks.GetOrAdd(target, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                await Task.Run(() =>
                {
                    SaveValidator.ValidateFile(source, null);
                    cancellation.ThrowIfCancellationRequested();
                    AtomicFileWriter.WriteStream(target, paths.Slot(slot, true), destination =>
                    {
                        using var input = File.OpenRead(source);
                        input.CopyTo(destination);
                        cancellation.ThrowIfCancellationRequested();
                    }, file => SaveValidator.ValidateFile(file, null),
                        checkpoint => { if (checkpoint == 11) cancellation.ThrowIfCancellationRequested(); },
                        file => SaveValidator.ValidateFile(file, null));
                }, cancellation).ConfigureAwait(false);
            }
            finally { gate.Release(); }
        }

        public string[] Slots() {return Directory.GetFiles(paths.Root,"*.vlsave");}
        public static Reason Classify(Exception exception)
        {
            if(exception is UnauthorizedAccessException)return Reason.SavePermissionDenied;
            if(exception is IOException && ((exception.HResult&0xffff)==112 || (exception.HResult&0xffff)==39))return Reason.SaveDiskFull;
            foreach(Reason reason in new[]{Reason.SaveChecksumMismatch,Reason.SaveVersionUnsupported,Reason.SaveLimitsExceeded,Reason.SaveInvariantFailed,Reason.ConfigInvalid})if(exception.Message.StartsWith(reason.ToString(),StringComparison.Ordinal))return reason;
            return exception is IOException?Reason.SaveWriteFailed:Reason.SaveInvariantFailed;
        }
    }
}
