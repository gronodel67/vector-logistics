using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace VectorLogistics.Infrastructure
{
    public enum CalendarOrigin { SystemClock, LegacyTimestamp, LegacyFallback, TestClock }

    public sealed class CalendarMetadata
    {
        public const int LegacyVersion = 1, CurrentVersion = 2;
        public const int LegacySecondsPerTick = 144, SecondsPerTick = 36;
        public int CalendarVersion = LegacyVersion;
        public long StartUtcUnixSeconds = 1793692800; // 03.11.2026 08:00 UTC; deterministic legacy fallback.
        public int StartOffsetMinutes;
        public CalendarOrigin OriginKind = CalendarOrigin.LegacyFallback;
        public int RenderLagMicros;

        public static CalendarMetadata FromStart(DateTimeOffset start, CalendarOrigin origin = CalendarOrigin.SystemClock,
            int version = CurrentVersion)
        {
            return new CalendarMetadata { CalendarVersion = version, StartUtcUnixSeconds = start.ToUnixTimeSeconds(),
                StartOffsetMinutes = (int)start.Offset.TotalMinutes, OriginKind = origin };
        }

        internal int TickSeconds => CalendarVersion == LegacyVersion ? LegacySecondsPerTick : SecondsPerTick;

        // Keep the visible date at the save tick. The epoch of an upgraded
        // calendar is an arithmetic anchor for its new pace.
        public CalendarMetadata WithCurrentPace(long tick)
        {
            if (CalendarVersion != LegacyVersion) return this;
            return new CalendarMetadata { CalendarVersion = CurrentVersion, StartOffsetMinutes = StartOffsetMinutes,
                OriginKind = OriginKind, RenderLagMicros = RenderLagMicros,
                StartUtcUnixSeconds = checked(StartUtcUnixSeconds + tick * (LegacySecondsPerTick - SecondsPerTick)) };
        }

        public static CalendarMetadata FromLegacy(string savedAtUtc, long tick)
        {
            if (!string.IsNullOrEmpty(savedAtUtc) && Regex.IsMatch(savedAtUtc, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$") &&
                DateTimeOffset.TryParse(savedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.None, out var saved))
            {
                try { return FromStart(saved.ToUniversalTime().AddSeconds(-checked(tick * LegacySecondsPerTick)), CalendarOrigin.LegacyTimestamp, LegacyVersion); }
                catch (ArgumentOutOfRangeException) { }
                catch (OverflowException) { }
            }
            return new CalendarMetadata();
        }

        public void Validate(long deadlineTicks, long currentTick)
        {
            if ((CalendarVersion != LegacyVersion && CalendarVersion != CurrentVersion) || !Enum.IsDefined(typeof(CalendarOrigin), OriginKind) || StartOffsetMinutes < -840 || StartOffsetMinutes > 840 ||
                RenderLagMicros < 0 || RenderLagMicros > 100000 || currentTick == 0 && RenderLagMicros != 0)
                throw new InvalidDataException("SaveInvariantFailed: calendar metadata");
            try
            {
                var start = DateTimeOffset.FromUnixTimeSeconds(StartUtcUnixSeconds).ToOffset(TimeSpan.FromMinutes(StartOffsetMinutes));
                start.AddSeconds(checked(Math.Max(deadlineTicks,currentTick) * TickSeconds));
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            { throw new InvalidDataException("SaveInvariantFailed: calendar range", e); }
        }
    }

    // Pure host time: never included in GameState, configuration or the logical hash.
    public sealed class SessionCalendar
    {
        public CalendarMetadata Metadata { get; }
        public double RenderTick { get; private set; }
        public SessionCalendar(CalendarMetadata metadata, long tick = 0)
        {
            Metadata = VectorLogistics.Core.CanonicalStateWriter.Clone(metadata);
            RenderTick = Math.Max(0, tick - Metadata.RenderLagMicros / 100000.0);
        }
        public DateTimeOffset At(long tick)
        {
            return DateTimeOffset.FromUnixTimeSeconds(checked(Metadata.StartUtcUnixSeconds + checked(tick * Metadata.TickSeconds)))
                .ToOffset(TimeSpan.FromMinutes(Metadata.StartOffsetMinutes));
        }
        public double PhaseAt(double tick)
        {
            double seconds = (Metadata.StartUtcUnixSeconds + Metadata.StartOffsetMinutes * 60L) % 86400 + tick * Metadata.TickSeconds;
            return ((seconds % 86400 + 86400) % 86400) / 86400;
        }
        public void Advance(long tick, double backlog, bool advancing)
        {
            if (!advancing) return;
            double alpha = Math.Max(0, Math.Min(1, backlog / .1));
            double target = Math.Max(0, tick - 1 + alpha);
            RenderTick = Math.Min(tick, Math.Max(RenderTick, target));
        }
        public CalendarMetadata Capture(long tick)
        {
            var copy = VectorLogistics.Core.CanonicalStateWriter.Clone(Metadata);
            copy.RenderLagMicros = tick == 0 ? 0 : (int)Math.Round(Math.Max(0, Math.Min(1, tick - RenderTick)) * 100000);
            return copy;
        }
    }
}
