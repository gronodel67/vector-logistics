using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public sealed class HostMetadata
    {
        public CalendarMetadata Calendar=new CalendarMetadata();
        public int Speed=1;
        public long ActiveMilliseconds,PausedMilliseconds;
        public int CameraXMillimeters=48000,CameraZMillimeters=72000,CameraYawDegrees=0,CameraDistanceMillimeters=110000;
        public string Label="", BuildId="m0.20261102.7", SavedAtUtc="";
    }
    public sealed class SnapshotDto
    {
        public int SchemaVersion=4;
        public GameConfig Config=new GameConfig();
        public GameState State=new GameState();
        public string LogicalHash="";
        public HostMetadata Host=new HostMetadata();
        [VersionedExtension] public RivalSnapshot Rival;
    }
    // Exact format-3 shape. Keep independent from the current DTO: StrictJson rejects extra/missing fields.
    public sealed class LegacyHostMetadata
    {
        public int Speed=1;
        public long ActiveMilliseconds,PausedMilliseconds;
        public int CameraXMillimeters=48000,CameraZMillimeters=72000,CameraYawDegrees=0,CameraDistanceMillimeters=110000;
        public string Label="", BuildId="m0.20261102.7", SavedAtUtc="";
        public HostMetadata Upgrade(long tick) => new HostMetadata {
            Speed=Speed,ActiveMilliseconds=ActiveMilliseconds,PausedMilliseconds=PausedMilliseconds,
            CameraXMillimeters=CameraXMillimeters,CameraZMillimeters=CameraZMillimeters,CameraYawDegrees=CameraYawDegrees,
            CameraDistanceMillimeters=CameraDistanceMillimeters,Label=Label,BuildId=BuildId,SavedAtUtc=SavedAtUtc,
            Calendar=CalendarMetadata.FromLegacy(SavedAtUtc,tick)
        };
    }
    public sealed class LegacySnapshotDto
    {
        public int SchemaVersion=3;
        public GameConfig Config=new GameConfig();
        public GameState State=new GameState();
        public string LogicalHash="";
        public LegacyHostMetadata Host=new LegacyHostMetadata();
    }
    public sealed class SaveResult {public bool Success;public Reason Reason;public string LogicalHash="";}
    public sealed class LoadResult
    {
        public bool Success;public Reason Reason;public Simulation Candidate;public HostMetadata Host;
        public RivalSession Rival;
    }
}
