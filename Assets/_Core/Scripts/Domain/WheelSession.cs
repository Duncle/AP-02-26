using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;

namespace AnimeWheel.Domain
{
    internal static class WheelWeight
    {
        public const string Hint = "Вес от 0,01 до 1000, до двух знаков после запятой.";

        public static bool Valid(double value) =>
            value >= 0.01 && value <= 1000 && Math.Round(value, 2) == value;

        public static bool TryParse(string text, out double value) =>
            double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value) && Valid(value);

        public static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    internal enum SpecialSector { None, Joker, Reroll }

    internal enum WheelMode { Ordinary, Elimination, Tournament }
    internal enum MatchStage { Qualification, Quarterfinal, Semifinal, Final }

    [Serializable]
    internal sealed class WheelCandidate
    {
        public string Id;
        public string Name;
        public string Adviser;
        public bool Reddit;
        public SpecialSector Special;
        public int Design;
        public double Weight = 1;
    }

    [Serializable]
    internal sealed class MatchSlot
    {
        public int Candidate = -1;
        public int Match = -1;
    }

    [Serializable]
    internal sealed class WheelMatch
    {
        public MatchStage Stage;
        public int Round;
        public List<MatchSlot> Slots = new();
        public int Winner = -1;
    }

    [Serializable]
    internal sealed class WheelStep
    {
        public int Number;
        public int Match = -1;
        public int Choice;
        public bool Discarded;
        public int Seconds;
        public int ExternalOffset = -1;
        public List<int> Words = new();
    }

    internal readonly struct WheelOption
    {
        public readonly int Index;
        public readonly int Weight;
        public readonly int Units;
        public readonly double SpinChance;
        public readonly double WinChance;

        public WheelOption(int index, int weight, int units, long spinTotal, int winTotal)
        {
            Index = index;
            Weight = weight;
            Units = units;
            SpinChance = spinTotal == 0 ? 0 : (double)units / spinTotal;
            WinChance = (double)weight / winTotal;
        }
    }

    [Serializable]
    internal sealed class WheelSession
    {
        public string Id;
        public string Created;
        public string WonAt;
        public string Pack;
        public string SourceGroupId;
        public WheelMode Mode;
        public int GroupSize;
        public int MinimumSeconds;
        public int MaximumSeconds;
        public bool AnimeSource;
        public bool Selective;
        public bool IncludeWatched;
        public bool Automatic;
        public SpinTimings Timings;
        public string ManifestHash;
        public string FriendCode;
        public bool ExternalRequested;
        public string RandomFailure;
        public int ExternalCursor;
        public int DrawExternalOffset = -1;
        public List<WheelCandidate> Candidates = new();
        // Keep the original draw ranges for integer-only sessions and legacy replays.
        public int WeightScale => Candidates.Any(item => item.Weight % 1 != 0) ? 100 : 1;
        public int[] LiveWeights;
        public int[] SectorRgb;
        public List<int> DrawWords = new();
        public List<WheelMatch> Matches = new();
        public List<WheelStep> Journal = new();
        public List<WheelStep> Prepared = new();
        public int NextMatch;
        public int Winner = -1;
        public bool Interrupted;

        public bool Active => Winner < 0 && !Interrupted;
        public int Remaining => LiveWeights.Count(weight => weight > 0);
        public WheelStep Pending => Prepared.Count == 0 ? null : Prepared[0];

        public static WheelSession Create(IEnumerable<WheelCandidate> candidates, string pack, WheelMode mode,
            int groupSize, int minimumSeconds, int maximumSeconds, SpinTimings timings = null, bool deferDraw = false)
        {
            var snapshot = candidates.Select(item => new WheelCandidate
            {
                Id = item.Id, Name = item.Name, Adviser = item.Adviser, Reddit = item.Reddit, Special = item.Special, Weight = item.Weight
            }).ToList();
            if (!Enum.IsDefined(typeof(WheelMode), mode) ||
                snapshot.Count < (mode == WheelMode.Ordinary ? 1 : 2) || snapshot.Count > 1000)
                throw new ArgumentException("Для этого режима требуется допустимое число участников, максимум 1000.");
            if (snapshot.Any(item => !WheelWeight.Valid(item.Weight)))
                throw new ArgumentException(WheelWeight.Hint);
            if (groupSize < 2 || groupSize > 16 || minimumSeconds < 0 ||
                maximumSeconds < minimumSeconds || (minimumSeconds == 0 && maximumSeconds != 0) ||
                timings != null && !timings.Valid())
                throw new ArgumentException("Проверьте размер группы и длительность крутки.");

            int scale = snapshot.Any(item => item.Weight % 1 != 0) ? 100 : 1;
            var session = new WheelSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Created = DateTime.UtcNow.ToString("O"),
                Pack = pack, Mode = mode, GroupSize = groupSize,
                MinimumSeconds = minimumSeconds, MaximumSeconds = maximumSeconds,
                Timings = timings?.Copy() ?? new SpinTimings(),
                Candidates = snapshot,
                LiveWeights = snapshot.Select(item => (int)Math.Round(item.Weight * scale)).ToArray()
            };
            // A cosmetic shuffle must not consume any random words from the draw.
            var random = new Random(session.Id.GetHashCode());
            foreach (var group in snapshot.Where(item => item.Special != SpecialSector.None).GroupBy(item => item.Special))
            {
                var designs = Enumerable.Range(0, 6).ToArray();
                int remaining = 0;
                foreach (var item in group)
                {
                    if (remaining == 0) remaining = designs.Length;
                    int pick = random.Next(remaining--);
                    item.Design = designs[pick];
                    (designs[pick], designs[remaining]) = (designs[remaining], designs[pick]);
                }
            }
            if (!deferDraw)
                session.InitializeDraw();
            return session;
        }

        // In elimination the pointer marks the loser. Do not mutate the draw until confirmation.
        public int PendingWinner()
        {
            if (Pending == null) return -1;
            return Mode switch
            {
                WheelMode.Ordinary => Pending.Choice,
                WheelMode.Tournament when NextMatch == Matches.Count - 1 => Pending.Choice,
                WheelMode.Elimination when Remaining == 2 =>
                    Enumerable.Range(0, LiveWeights.Length).First(i => LiveWeights[i] > 0 && i != Pending.Choice),
                _ => -1
            };
        }

        public bool WonByReroll => Winner >= 0 && Candidates[Winner].Special == SpecialSector.Reroll;

        public WheelSession Restart()
        {
            if (!WonByReroll) throw new InvalidOperationException("Сектор перезапуска не победил.");
            var next = Create(Candidates, Pack, Mode, GroupSize, MinimumSeconds, MaximumSeconds, Timings, true);
            next.SourceGroupId = SourceGroupId;
            next.AnimeSource = AnimeSource;
            next.Selective = Selective;
            next.IncludeWatched = IncludeWatched;
            next.Automatic = Automatic;
            next.ExternalRequested = ExternalRequested;
            next.FriendCode = FriendCode;
            next.ManifestHash = WheelAudit.ManifestHash(next);
            return next;
        }

        // A slot carries all original weights in its subtree, even after its winner
        // has played another match. LiveWeights alone cannot reconstruct past odds.
        public WheelOption[] MatchOptions(int index)
        {
            var slots = Matches[index].Slots;
            int scale = WeightScale;
            int[] weights = slots.Select(BranchWeight).ToArray();
            int total = weights.Sum();
            int tournament = Candidates.Sum(item => (int)Math.Round(item.Weight * scale));
            return slots.Select((slot, i) =>
                new WheelOption(Resolve(slot), weights[i], weights[i], total, tournament)).ToArray();

            int BranchWeight(MatchSlot slot) => slot.Match < 0
                ? (int)Math.Round(Candidates[slot.Candidate].Weight * scale)
                : Matches[slot.Match].Slots.Sum(BranchWeight);
        }

        public int Resolve(MatchSlot slot) => slot.Match < 0 ? slot.Candidate : Matches[slot.Match].Winner;

        public IReadOnlyList<WheelOption> Options()
        {
            if (Mode == WheelMode.Tournament)
                return NextMatch >= Matches.Count ? Array.Empty<WheelOption>() : MatchOptions(NextMatch);

            int[] indices = Enumerable.Range(0, Candidates.Count).Where(index => LiveWeights[index] > 0).ToArray();
            int total = indices.Sum(index => LiveWeights[index]);
            bool eliminating = Mode == WheelMode.Elimination && indices.Length > 1;
            long spinTotal = eliminating ? (indices.Length - 1L) * total : total;
            return indices.Select(index =>
            {
                int weight = LiveWeights[index];
                return new WheelOption(index, weight, eliminating ? total - weight : weight, spinTotal, total);
            }).ToArray();
        }

        public (int min, int max) Duration() => Range(Mode, Remaining,
            Mode == WheelMode.Tournament && NextMatch < Matches.Count ? Matches[NextMatch].Stage : MatchStage.Final,
            MinimumSeconds, MaximumSeconds, Timings);

        public static (int steps, long min, long max) Estimate(WheelMode mode, int count, int groupSize, int min, int max,
            SpinTimings timings = null)
        {
            if (count < (mode == WheelMode.Ordinary ? 1 : 2))
                return (0, 0, 0);
            if (mode == WheelMode.Ordinary)
            {
                var duration = Range(mode, count, MatchStage.Final, min, max, timings);
                return (1, duration.min, duration.max);
            }

            int steps = 0;
            long shortest = 0, longest = 0;
            while (count > 1)
            {
                var phase = Stage(count);
                int groups = mode == WheelMode.Tournament ? Groups(count, groupSize, phase) : count - 1;
                int spins = Math.Min(groups, count - groups);
                var duration = Range(mode, count, phase, min, max, timings);
                steps += spins;
                shortest += (long)spins * duration.min;
                longest += (long)spins * duration.max;
                count = groups;
            }
            return (steps, shortest, longest);
        }

        public WheelStep Prepare(Func<int> words = null, int externalOffset = -1)
        {
            if (Pending != null)
                return Pending;
            if (!Active)
                throw new InvalidOperationException("Сессия уже завершена.");

            IReadOnlyList<WheelOption> options = Options();
            var step = new WheelStep
                { Number = Journal.Count + 1, Match = Mode == WheelMode.Tournament ? NextMatch : -1, ExternalOffset = externalOffset };
            using var generator = words == null ? RandomNumberGenerator.Create() : null;
            var buffer = new byte[2];
            int ReadWord() => words == null ? LocalWord(generator, buffer) : words();
            long selected = options.Count == 1 ? 0 : DrawTicket(ReadWord, options.Sum(item => (long)item.Units), step.Words);
            foreach (WheelOption option in options)
            {
                step.Choice = option.Index;
                selected -= option.Units;
                if (selected < 0)
                    break;
            }
            var duration = Duration();
            step.Seconds = duration.min + NextInt(ReadWord, duration.max - duration.min + 1, step.Words);
            if (step.Words.Count == 0)
                step.ExternalOffset = -1;
            Prepared.Add(step);
            return step;
        }

        public bool Discard(int number)
        {
            if (!Active || Pending == null || Pending.Number != number)
                return false;
            Pending.Discarded = true;
            Journal.Add(Pending);
            Prepared.Clear();
            return true;
        }

        public bool Apply(int number)
        {
            if (!Active || Pending == null || Pending.Number != number)
                return false;
            WheelStep step = Pending;
            Journal.Add(step);
            Prepared.Clear();
            switch (Mode)
            {
                case WheelMode.Ordinary:
                    Winner = step.Choice;
                    break;
                case WheelMode.Elimination:
                    LiveWeights[step.Choice] = 0;
                    if (Remaining == 1)
                        Winner = Array.FindIndex(LiveWeights, weight => weight > 0);
                    break;
                case WheelMode.Tournament:
                    WheelMatch match = Matches[NextMatch++];
                    int weight = 0;
                    foreach (MatchSlot slot in match.Slots)
                    {
                        int index = Resolve(slot);
                        weight += LiveWeights[index];
                        LiveWeights[index] = 0;
                    }
                    match.Winner = step.Choice;
                    LiveWeights[step.Choice] = weight;
                    PassSingles();
                    break;
            }
            return true;
        }

        public void InitializeDraw(Func<int> words = null, int externalOffset = -1)
        {
            if (Mode != WheelMode.Tournament || Matches.Count != 0)
                return;
            var slots = Enumerable.Range(0, Candidates.Count).Select(index => new MatchSlot { Candidate = index }).ToList();
            var draw = new List<int>();
            using var generator = words == null ? RandomNumberGenerator.Create() : null;
            var buffer = new byte[2];
            int ReadWord() => words == null ? LocalWord(generator, buffer) : words();
            for (int i = slots.Count - 1; i > 0; i--)
            {
                int j = NextInt(ReadWord, i + 1, draw);
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }
            DrawWords = draw;
            DrawExternalOffset = externalOffset;

            for (int round = 0; slots.Count > 1; round++)
            {
                MatchStage stage = Stage(slots.Count);
                int groups = Groups(slots.Count, GroupSize, stage);
                var winners = new List<MatchSlot>(groups);
                int offset = 0;
                for (int group = 0; group < groups; group++)
                {
                    int size = slots.Count / groups + (group < slots.Count % groups ? 1 : 0);
                    winners.Add(new MatchSlot { Match = Matches.Count });
                    Matches.Add(new WheelMatch { Round = round, Stage = stage, Slots = slots.GetRange(offset, size) });
                    offset += size;
                }
                slots = winners;
            }
            PassSingles();
        }

        private void PassSingles()
        {
            while (NextMatch < Matches.Count && Matches[NextMatch].Slots.Count == 1)
            {
                WheelMatch match = Matches[NextMatch];
                match.Winner = Resolve(match.Slots[0]);
                Journal.Add(new WheelStep { Number = Journal.Count + 1, Match = NextMatch++, Choice = match.Winner });
            }
            if (NextMatch == Matches.Count)
                Winner = Matches[Matches.Count - 1].Winner;
        }

        private static MatchStage Stage(int count) => count > 8 ? MatchStage.Qualification
            : count > 4 ? MatchStage.Quarterfinal : count > 2 ? MatchStage.Semifinal : MatchStage.Final;

        private static int Groups(int count, int size, MatchStage stage) => stage switch
        {
            MatchStage.Qualification => Math.Max(8, (count + size - 1) / size),
            MatchStage.Quarterfinal => 4,
            MatchStage.Semifinal => 2,
            _ => 1
        };

        private static (int min, int max) Range(WheelMode mode, int count, MatchStage stage, int min, int max,
            SpinTimings timings)
        {
            if (min > 0)
                return (min, max);
            if (mode == WheelMode.Ordinary)
                return (8, 8);
            timings ??= new SpinTimings();
            TimingRule rule = mode == WheelMode.Elimination
                ? timings.Elimination.FirstOrDefault(item => count >= item.From) ?? timings.Elimination[^1]
                : timings.Tournament[(int)stage];
            return (rule.Min, rule.Max);
        }

        private static int LocalWord(RandomNumberGenerator generator, byte[] buffer)
        {
            generator.GetBytes(buffer);
            return (buffer[0] << 8) | buffer[1];
        }

        // Elimination sums (n - 1) * total. With hundredths this can exceed 32 bits.
        private static long DrawTicket(Func<int> read, long upper, List<int> words)
        {
            if (upper <= int.MaxValue) return NextInt(read, (int)upper, words);
            const long space = 1L << 48;
            long limit = space - space % upper;
            while (true)
            {
                long value = 0;
                for (int i = 0; i < 3; i++)
                {
                    int word = read();
                    if ((uint)word > ushort.MaxValue) throw new FormatException("Некорректное случайное число.");
                    words.Add(word);
                    value = (value << 16) | (uint)word;
                }
                if (value < limit) return value % upper;
            }
        }

        private static int NextInt(Func<int> read, int upper, List<int> words)
        {
            if (upper == 1)
                return 0;
            const ulong space = 1UL << 32;
            ulong limit = space - space % (uint)upper;
            while (true)
            {
                int hi = read();
                int lo = read();
                if (hi < 0 || hi > ushort.MaxValue || lo < 0 || lo > ushort.MaxValue)
                    throw new FormatException("Случайное число вышло за пределы 0–65535.");
                words.Add(hi);
                words.Add(lo);
                uint value = ((uint)hi << 16) | (uint)lo;
                if (value < limit)
                    return (int)(value % (uint)upper);
            }
        }
    }
}
