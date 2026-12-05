using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace VectorLogistics.Infrastructure
{
    public sealed partial class GameAccountClient
    {
        public const int LeaderboardReplayLimit = 4 * 1024 * 1024;
        public Task<LeaderboardAttempt> SubmitLeaderboard(string attemptId, string key, byte[] replay, string locale, CancellationToken token)
        {
            if (!Guid.TryParseExact(attemptId, "D", out _) || !Guid.TryParseExact(key, "D", out _) ||
                replay == null || replay.Length == 0 || replay.Length > LeaderboardReplayLimit)
                throw new InvalidDataException("Invalid replay upload.");
            return Authenticated<LeaderboardAttempt>("PUT", "me/leaderboard/attempts/" + attemptId + "/replay",
                new LeaderboardUpload(key, replay), locale, token);
        }

        private sealed class LeaderboardUpload
        {
            public readonly string Key;
            public readonly byte[] Replay;
            public LeaderboardUpload(string key, byte[] replay) { Key = key; Replay = replay; }
        }

        public Task<byte[]> LeaderboardAvatar(string profile, string key, string locale, CancellationToken token)
        {
            if (!Guid.TryParseExact(profile, "D", out _) || !Guid.TryParseExact(key, "D", out _))
                throw new InvalidDataException("Invalid avatar identity.");
            return WithSession(async (bearer, cancel) =>
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "api/v1/leaderboard/avatars/" + profile + "/" + key));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                request.Headers.AcceptLanguage.ParseAdd(locale);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) throw new OnlineApiException((int)response.StatusCode, "avatar_unavailable");
                const int limit = 128 * 1024;
                if (response.Content.Headers.ContentLength > limit || response.Content.Headers.ContentType?.MediaType != "image/png")
                    throw new InvalidDataException("Invalid avatar format.");
                using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var output = new MemoryStream();
                var buffer = new byte[8192];
                int count;
                while ((count = await source.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
                {
                    if (output.Length + count > limit) throw new InvalidDataException("Avatar size limit.");
                    output.Write(buffer, 0, count);
                }
                var bytes = output.ToArray();
                if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71 ||
                    bytes[4] != 13 || bytes[5] != 10 || bytes[6] != 26 || bytes[7] != 10 ||
                    bytes[12] != 73 || bytes[13] != 72 || bytes[14] != 68 || bytes[15] != 82 ||
                    (bytes[16] | bytes[17] | bytes[18] | bytes[20] | bytes[21] | bytes[22]) != 0 ||
                    bytes[19] == 0 || bytes[19] > 128 || bytes[23] == 0 || bytes[23] > 128)
                    throw new InvalidDataException("Invalid avatar dimensions.");
                return bytes;
            }, token);
        }
    }

    public sealed class LeaderboardPage
    {
        public int SchemaVersion, DayTicks, TotalRanked;
        public string BoardId, View, Difficulty, Revision, NextCursor, PreviousCursor;
        public bool CursorStale;
        public LeaderboardStanding Me;
        public LeaderboardPlayer[] Rows;
    }

    public sealed class LeaderboardStanding
    {
        public string State;
        public int? GlobalRank;
        public LeaderboardMetrics Metrics;
    }

    public sealed class LeaderboardMetrics
    {
        public int Wins;
        public long BestTicks, DeliveredUnits, DeliveryRevenue;
        public Dictionary<string, long> DeliveriesByProduct;
    }

    public sealed class LeaderboardPlayer
    {
        public string ProfileId, Handle, DisplayName, AvatarKey;
        public int Avatar;
        public int? GlobalRank, FriendsRank;
        public bool IsMe;
        public LeaderboardMetrics Metrics;
    }

    public sealed class LeaderboardProfile
    {
        public int DayTicks;
        public LeaderboardPlayer Player;
        public LeaderboardMetrics Metrics;
        public bool CanSeeStatistics;
    }

    public sealed class LeaderboardParticipation
    {
        public bool Enabled;
        public int ConsentVersion;
        public string State;
    }

    public sealed class LeaderboardCatalog
    {
        public int DayTicks;
        public LeaderboardChallenge[] Challenges;
        public LeaderboardParticipation Participation;
        public string IssuedAttemptId;
    }

    public sealed class LeaderboardChallenge
    {
        public string ChallengeId, Product;
        public int Quantity, DeadlineTicks;
        public long? BestTicks;
    }

    public sealed class LeaderboardAttempt
    {
        public string AttemptId, ChallengeId, State, Reason;
        public DateTimeOffset ExpiresAt;
        public LeaderboardConfiguration Configuration;
    }

    public sealed class LeaderboardConfiguration
    {
        public string Difficulty, PresetId, Ruleset, Strategy, ConfigHash, InitialHash, Product;
        public uint Seed;
        public int Generator, JournalVersion, DayTicks, DeadlineTicks, Quantity;
    }
}
