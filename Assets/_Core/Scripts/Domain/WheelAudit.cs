using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AnimeWheel.Domain
{
    internal static class WheelAudit
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);

        public static string ManifestHash(WheelSession session)
        {
            var timings = session.Timings ?? new SpinTimings();
            return Hash("{" +
                "\"candidates\":[" + string.Join(",", session.Candidates.Select(item =>
                    "{\"id\":" + Quote(item.Id) + ",\"name\":" + Quote(item.Name) + ",\"weight\":" + WheelWeight.Format(item.Weight) +
                    (item.Special == SpecialSector.None ? "" : ",\"special\":" + Number((int)item.Special)) + "}")) + "]," +
                "\"elimination\":" + Rules(timings.Elimination) + "," +
                "\"groupSize\":" + Number(session.GroupSize) + "," +
                "\"id\":" + Quote(session.Id) + "," +
                "\"maxSeconds\":" + Number(session.MaximumSeconds) + "," +
                "\"minSeconds\":" + Number(session.MinimumSeconds) + "," +
                "\"mode\":" + Number((int)session.Mode) + "," +
                "\"protocol\":1," +
                "\"rules\":1," +
                "\"tournament\":" + Rules(timings.Tournament) + "}");
        }

        public static string BatchId(WheelSession session, int index) => Hash("[\"wheel/rng/v1\"," +
            Quote(session.ManifestHash) + "," + Quote(session.FriendCode) + "," + Number(index) + "]");

        public static IEnumerable<(int offset, IReadOnlyList<int> words)> ExternalEvents(WheelSession session)
        {
            if (session.DrawExternalOffset >= 0 && session.DrawWords.Count > 0)
                yield return (session.DrawExternalOffset, session.DrawWords);
            foreach (WheelStep step in session.Journal.Concat(session.Prepared))
            {
                if (step.ExternalOffset >= 0 && step.Words.Count > 0)
                    yield return (step.ExternalOffset, step.Words);
            }
        }

        public static bool ManifestMatches(WheelSession session)
        {
            try
            {
                return !string.IsNullOrEmpty(session.ManifestHash) && session.ManifestHash == ManifestHash(session);
            }
            catch (Exception exception) when (exception is ArgumentException or NullReferenceException)
            {
                return false;
            }
        }

        public static bool Replays(WheelSession session) => Replay(session, false, out _);

        public static WheelOption[] LastLandedOptions(WheelSession session) =>
            Replay(session, true, out WheelOption[] options) ? options : null;

        private static bool Replay(WheelSession session, bool captureLast, out WheelOption[] options)
        {
            options = null;
            try
            {
                if (session.Candidates == null || session.Candidates.Any(item => item == null ||
                        string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Name)) ||
                    session.Prepared.Count > 1 || session.DrawWords.Count > 10000)
                    return false;
                var replay = WheelSession.Create(session.Candidates, session.Pack, session.Mode, session.GroupSize,
                    session.MinimumSeconds, session.MaximumSeconds, session.Timings, true);
                var draw = new RecordedWords(session.DrawWords);
                replay.InitializeDraw(draw.Read, session.DrawExternalOffset);
                if (!draw.Consumed)
                    return false;

                int lastSpin = captureLast ? session.Journal.FindLastIndex(step => step.Seconds != 0 && !step.Discarded) : -1;
                for (int i = 0; i < session.Journal.Count; i++)
                {
                    WheelStep recorded = session.Journal[i];
                    if (recorded.Seconds == 0)
                        continue;
                    if (i == lastSpin)
                        options = replay.Options().ToArray();
                    if (!ApplyRecorded(replay, recorded, true))
                        return false;
                }
                if (session.Pending != null && !ApplyRecorded(replay, session.Pending, false))
                    return false;

                if (session.ExternalRequested || !string.IsNullOrEmpty(session.ManifestHash))
                {
                    int cursor = 0;
                    foreach (var item in ExternalEvents(session))
                    {
                        if (!session.ExternalRequested || item.offset != cursor)
                            return false;
                        cursor += item.words.Count;
                    }
                    if (cursor != session.ExternalCursor)
                        return false;
                }
                return replay.Winner == session.Winner && replay.NextMatch == session.NextMatch &&
                    replay.LiveWeights.SequenceEqual(session.LiveWeights) &&
                    replay.Journal.Count == session.Journal.Count &&
                    replay.Journal.Zip(session.Journal, SameStep).All(equal => equal) &&
                    replay.Matches.Count == session.Matches.Count &&
                    replay.Matches.Zip(session.Matches, SameMatch).All(equal => equal);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or
                FormatException or NullReferenceException or IndexOutOfRangeException or OverflowException)
            {
                return false;
            }
        }

        private static bool ApplyRecorded(WheelSession replay, WheelStep recorded, bool commit)
        {
            var words = new RecordedWords(recorded.Words);
            var step = replay.Prepare(words.Read, recorded.ExternalOffset);
            if (!words.Consumed || !commit && recorded.Discarded)
                return false;
            if (commit && !(recorded.Discarded ? replay.Discard(step.Number) : replay.Apply(step.Number)))
                return false;
            return SameStep(step, recorded);
        }

        private static bool SameStep(WheelStep left, WheelStep right) =>
            left.Discarded == right.Discarded && left.Number == right.Number && left.Match == right.Match && left.Choice == right.Choice &&
            left.Seconds == right.Seconds && left.ExternalOffset == right.ExternalOffset && left.Words.SequenceEqual(right.Words);

        private static bool SameMatch(WheelMatch left, WheelMatch right) =>
            left.Stage == right.Stage && left.Round == right.Round && left.Winner == right.Winner &&
            left.Slots.Count == right.Slots.Count &&
            left.Slots.Zip(right.Slots, (a, b) => a.Candidate == b.Candidate && a.Match == b.Match).All(equal => equal);

        private sealed class RecordedWords
        {
            private readonly IReadOnlyList<int> words;
            private int cursor;

            public RecordedWords(IReadOnlyList<int> words)
            {
                this.words = words;
            }

            public bool Consumed => cursor == words.Count;
            public int Read() => cursor < words.Count ? words[cursor++] : throw new FormatException("Журнал закончился.");
        }

        private static string Rules(IEnumerable<TimingRule> rules) => "[" + string.Join(",", rules.Select(rule =>
            "[" + Number(rule.From) + "," + Number(rule.Min) + "," + Number(rule.Max) + "]")) + "]";

        private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

        private static string Hash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }

        private static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            foreach (char character in value ?? "")
            {
                switch (character)
                {
                    case '"': result.Append("\\\""); break;
                    case '\\': result.Append("\\\\"); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (character < ' ')
                            result.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            result.Append(character);
                        break;
                }
            }
            return result.Append('"').ToString();
        }
    }
}
