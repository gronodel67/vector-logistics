using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

const string validator = "leaderboard-replay4-v1";
const int maxBytes = 4 * 1024 * 1024;
const int maxCommands = 20_000;

if (args.Length == 2 && args[0] == "catalog")
{
    GenerateCatalog(args[1]);
    return 0;
}
if (args.Length == 1 && args[0] == "version")
{
    Console.WriteLine(validator);
    return 0;
}
if (args.Length != 1 || args[0] != "verify") return 2;
try
{
    using var input = Console.OpenStandardInput();
    using var bytes = new MemoryStream();
    var network = new byte[16384];
    int read;
    while ((read = input.Read(network)) != 0)
    {
        Require(bytes.Length + read <= (maxBytes * 4L / 3) + 4096);
        bytes.Write(network, 0, read);
    }
    var payload = JsonSerializer.Deserialize<Work>(bytes.ToArray());
    Require(payload?.Challenge != null && payload.Replay != null);
    var body = Convert.FromBase64String(payload.Replay);
    Require(body.Length is > 0 and <= maxBytes);
    var c = payload.Challenge;
    Require(Enum.TryParse(c.Difficulty, true, out IndustryDifficulty difficulty) && Enum.IsDefined(difficulty));
    var setup = EventRules.NewGame(difficulty, c.Seed);
    var config = setup.Config;
    var replay = StrictJson.Decode<RivalReplay>(body, SaveValidator.RivalFormatVersion);
    Require(c.JournalVersion == RivalReplay.CurrentSchema && replay.SchemaVersion == c.JournalVersion &&
        replay.SessionSchema == RivalSnapshot.CurrentSchema && replay.Strategy == c.Strategy && c.Strategy == RivalSnapshot.CurrentStrategy &&
        replay.Seed == c.Seed && replay.PresetId == c.PresetId && config.PresetId == c.PresetId &&
        replay.ConfigHash == c.ConfigHash && Hex(CanonicalStateWriter.Hash(config)) == c.ConfigHash &&
        config.GeneratorVersion == c.Generator && replay.Contract.GeneratorVersion == c.Generator &&
        config.RulesVersion == c.Ruleset && replay.Contract.RulesVersion == c.Ruleset && c.Ruleset == "m4.1" &&
        config.DayTicks == c.DayTicks && config.DeadlineTicks == c.DeadlineTicks &&
        replay.Contract.Difficulty == difficulty && replay.Contract.Product == setup.Product &&
        setup.Product.ToString() == c.Product && replay.Contract.Quantity == c.Quantity && setup.Quantity == c.Quantity &&
        replay.Player.InitialHash == c.InitialHash && replay.Rival.InitialHash == c.InitialHash &&
        replay.Player.Decisions.Count + replay.Rival.Decisions.Count <= maxCommands);
    ulong sequence = 0;
    foreach (var decision in replay.Player.Decisions)
    {
        var command = decision.Command;
        Require(decision.Goal == "player" && command.ProtocolVersion == 1 && Enum.IsDefined(command.Kind) &&
            command.TargetTick == decision.ObservationTick + 1 && command.Sequence == ++sequence);
    }
    var player = RivalReplayStore.Play(config, c.Seed, replay.Player);
    Require(player.Outcome != Outcome.Running && player.TerminalTick == replay.Player.FinalTick);

    var rival = RivalSession.Start(config, c.Seed);
    var regenerated = new RivalReplayTrace { InitialHash = c.InitialHash };
    Require(replay.Rival.FinalTick >= 0 && replay.Rival.FinalTick <= config.DeadlineTicks);
    var startingRival = rival.Capture();
    Require(startingRival.WorldHash == c.InitialHash);
    rival.Advance(replay.Rival.FinalTick, checked((int)config.DeadlineTicks), double.PositiveInfinity, regenerated.Observe);
    regenerated.FinalHash = rival.Capture().WorldHash;
    Require(rival.Summary.Failure == RivalFailure.None &&
        StrictJson.Encode(regenerated).SequenceEqual(StrictJson.Encode(replay.Rival)));
    rival.Advance(player.TerminalTick, checked((int)config.DeadlineTicks), double.PositiveInfinity);
    if (rival.Summary.Failure != RivalFailure.None) return 2;

    var sales = player.Industry.Sales.Where(sale => sale.Delivered > 0).ToArray();
    Require(sales.All(sale => sale.Delivered == sale.Quantity && sale.Resource == player.Industry.Product) &&
        sales.Sum(sale => sale.Delivered) == player.Delivered);
    Console.WriteLine(JsonSerializer.Serialize(new {
        validator, won = player.Outcome == Outcome.Won, terminalTick = player.TerminalTick,
        product = player.Industry.Product.ToString(), delivered = player.Delivered,
        revenue = sales.Sum(sale => sale.Amount), finalHash = replay.Player.FinalHash
    }));
    return 0;
}
catch (Exception error) when (error is JsonException or InvalidDataException or FormatException or ArgumentException or OverflowException)
{
    return 3;
}

static void Require(bool condition)
{
    if (!condition) throw new InvalidDataException("Replay mismatch");
}

static string Hex(byte[] hash) => CanonicalStateWriter.Hex(hash);

static void GenerateCatalog(string destination)
{
    Directory.CreateDirectory(destination);
    var boards = new List<object>();
    var challenges = new List<object>();
    foreach (var difficulty in Enum.GetValues<IndustryDifficulty>())
    {
        string name = difficulty.ToString().ToLowerInvariant();
        string board = "m4-rival-" + name + "-v1";
        var config = EventRules.Config(difficulty);
        boards.Add(new { id = board, difficulty = name, formula_version = 1, ruleset = config.RulesVersion,
            day_ticks = config.DayTicks, active = true });
        var counts = new Dictionary<Resource, int>();
        foreach (var seed in RivalSession.NormalSeeds.Concat(IndustryMapQualification.Seeds).Concat(
            Enumerable.Range(6, 250).Select(value => (uint)value)).Distinct())
        {
            var setup = EventRules.NewGame(difficulty, seed);
            int count = counts.GetValueOrDefault(setup.Product);
            if (count == 2 || !IndustryMapQualification.Check(config, seed).Passed) continue;
            var initial = Hex(new Simulation(config, seed).ComputeLogicalHash());
            var replay = RivalReplayStore.Create(config, seed, initial);
            var rival = RivalSession.Start(config, seed);
            rival.Advance(config.DeadlineTicks, checked((int)config.DeadlineTicks), double.PositiveInfinity, replay.Rival.Observe);
            if (rival.Summary.Outcome != Outcome.Won || rival.Summary.Failure != RivalFailure.None) continue;
            replay.Rival.FinalHash = rival.Capture().WorldHash;
            // The strategy supplies a legal sequence of player inputs for the fixture.
            foreach (var record in replay.Rival.Decisions) record.Goal = "player";
            replay.Player = replay.Rival;
            replay.Rival = new RivalReplayTrace { InitialHash = initial, FinalHash = initial };
            Require(RivalReplayStore.Play(config, seed, replay.Player).Outcome == Outcome.Won);
            string id = board + "-" + setup.Product.ToString().ToLowerInvariant() + "-" + (count + 1);
            File.WriteAllBytes(Path.Combine(destination, id + ".json"), StrictJson.Encode(replay));
            counts[setup.Product] = count + 1;
            challenges.Add(new { id, board_id = board, seed, preset_id = config.PresetId,
                generator = config.GeneratorVersion, strategy = RivalSnapshot.CurrentStrategy,
                journal_version = RivalReplay.CurrentSchema, config_hash = replay.ConfigHash, initial_hash = initial,
                product = setup.Product.ToString(), quantity = setup.Quantity, deadline_ticks = config.DeadlineTicks });
            Console.Error.WriteLine(id + " " + seed + " " + replay.Player.FinalTick);
            if (counts.Values.Sum() == 6) break;
        }
        Require(counts.Values.Sum() == 6);
    }
    File.WriteAllText(Path.Combine(destination, "leaderboard-v1.json"),
        JsonSerializer.Serialize(new { boards, challenges }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
}

sealed record Work(Challenge Challenge, string Replay);
sealed record Challenge(string Difficulty, uint Seed, string PresetId, string Ruleset, int Generator, string Strategy,
    int JournalVersion, string ConfigHash, string InitialHash, int DayTicks, int DeadlineTicks, string Product, int Quantity);
