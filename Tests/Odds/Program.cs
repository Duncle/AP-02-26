using AnimeWheel.Domain;

static void Check(bool ok, string detail)
{
    if (!ok)
        throw new Exception(detail);
}

foreach (var mode in Enum.GetValues<WheelMode>())
{
    var pool = Enumerable.Range(0, 12).Select(i => new WheelCandidate
    {
        Id = i.ToString(), Name = i < 6 ? "Джокер" : "Реролл", Adviser = "Владелец " + i,
        Special = i < 6 ? SpecialSector.Joker : SpecialSector.Reroll, Weight = .25 + i
    }).ToArray();
    // Replay the same draw with the two roles swapped. Neither role affects the odds.
    int firstWinner = -1;
    bool restarted = false;
    for (int pass = 0; pass < 2; pass++)
    {
        var draw = WheelSession.Create(pool, "special", mode, 3, 1, 2, null, true);
        draw.Automatic = draw.Selective = draw.AnimeSource = true;
        draw.SourceGroupId = "group";
        draw.ManifestHash = WheelAudit.ManifestHash(draw);
        draw.InitializeDraw(() => 4);
        var original = draw.LiveWeights.ToArray();
        var skins = draw.Candidates.Select(c => c.Design).ToArray();
        foreach (var group in draw.Candidates.GroupBy(c => c.Special))
            Check(group.Select(c => c.Design).OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 6)), "Repeated design");
        while (draw.Active)
        {
            var step = draw.Prepare(() => 4);
            int preview = draw.PendingWinner();
            if (preview >= 0)
            {
                Check(draw.Discard(step.Number) && draw.Active && draw.PendingWinner() < 0, "Manual reroll ended a session");
                step = draw.Prepare(() => 4);
            }
            Check(draw.Apply(step.Number) && draw.Winner == preview, "Early winner differs from the accepted result");
            Check(skins.SequenceEqual(draw.Candidates.Select(c => c.Design)), "Artwork changed during the draw");
        }
        Check(WheelAudit.Replays(draw) && WheelAudit.ManifestMatches(draw), "Special draw could not be verified");
        if (pass == 0) firstWinner = draw.Winner;
        Check(draw.Winner == firstWinner, "Role affected odds");
        if (draw.WonByReroll)
        {
            var next = draw.Restart();
            Check(next.Active && next.Id != draw.Id && next.ManifestHash != draw.ManifestHash &&
                next.Journal.Count == 0 && next.Pending == null && next.NextMatch == 0 &&
                next.LiveWeights.SequenceEqual(original) && next.Automatic && next.Selective && next.AnimeSource &&
                next.SourceGroupId == "group" && next.Mode == mode && next.GroupSize == 3 &&
                next.MinimumSeconds == 1 && next.MaximumSeconds == 2 &&
                next.Candidates.Select(c => (c.Id, c.Adviser, c.Special)).SequenceEqual(pool.Select(c => (c.Id, c.Adviser, c.Special))),
                "Special restart lost the starting lineup or reused the result");
            restarted = true;
        }
        foreach (var entry in pool)
            entry.Special = entry.Special == SpecialSector.Joker ? SpecialSector.Reroll : SpecialSector.Joker;
    }
    Check(restarted, "Reroll sector did not trigger a restart");
}
Console.WriteLine("Special sectors, final preview and full session restart OK");

foreach (string raw in new[] { "0.01", "0,01", "1000", "7,25", "0.8" })
    Check(WheelWeight.TryParse(raw, out double parsed) && WheelWeight.Valid(parsed), "Invalid weight parser");
foreach (string raw in new[] { "0", "1.001", "-1", "1000.01", "1,23.4", "NaN" })
    Check(!WheelWeight.TryParse(raw, out _), "Invalid input accepted");

foreach (var mode in Enum.GetValues<WheelMode>())
{
    var entries = new[] { .01, 1.25, 2.74, 1.0 }.Select((weight, i) =>
        new WheelCandidate { Id = i.ToString(), Name = i.ToString(), Weight = weight });
    var session = WheelSession.Create(entries, "fractional", mode, 2, 1, 1);
    session.ManifestHash = WheelAudit.ManifestHash(session);
    Check(session.LiveWeights.Sum() == 500, "Incorrect hundredths");
    int match = session.NextMatch;
    int[] initial = session.LiveWeights.ToArray();
    var first = session.Prepare(() => 0);
    Check(session.Discard(first.Number) && !session.Discard(first.Number), "Discard must be idempotent");
    var second = session.Prepare(() => 1);
    Check(session.NextMatch == match && initial.SequenceEqual(session.LiveWeights) &&
        second.Match == first.Match && second.Number > first.Number && !session.Apply(first.Number),
        "Reroll changed the match or accepted an obsolete step");
    Check(WheelAudit.Replays(session) && session.Apply(second.Number), "Pending reroll replay failed");
    while (session.Active) session.Apply(session.Prepare(() => 1).Number);
    Check(WheelAudit.Replays(session) && WheelAudit.ManifestMatches(session), "Reroll replay failed");
    first.Discarded = false;
    Check(!WheelAudit.Replays(session), "Lost reroll was accepted");
}

var external = WheelSession.Create(new[]
{
    new WheelCandidate { Id = "a", Name = "A", Weight = .55 },
    new WheelCandidate { Id = "b", Name = "B", Weight = .45 }
}, "external", WheelMode.Ordinary, 2, 1, 1);
external.ExternalRequested = true;
external.ManifestHash = WheelAudit.ManifestHash(external);
var skipped = external.Prepare(() => 0, 0);
external.ExternalCursor += skipped.Words.Count;
external.Discard(skipped.Number);
var accepted = external.Prepare(() => 1, external.ExternalCursor);
external.ExternalCursor += accepted.Words.Count;
external.Apply(accepted.Number);
Check(WheelAudit.Replays(external) && WheelAudit.ExternalEvents(external).Count() == 2, "Lost external attempt");
accepted.ExternalOffset = 0;
Check(!WheelAudit.Replays(external), "Reused random words after reroll");

var many = Enumerable.Range(0, 1000).Select(i =>
    new WheelCandidate { Id = i.ToString(), Name = i.ToString(), Weight = 999.99 });
var large = WheelSession.Create(many, "large", WheelMode.Elimination, 2, 1, 1);
Check(Math.Abs(large.Options().Sum(option => option.SpinChance) - 1) < 1e-10, "Elimination overflow");
Check(large.Prepare(() => 1).Words.Count == 3 && WheelAudit.Replays(large), "Large draw replay failed");
foreach (int duration in new[] { 1, 8, 60, 420 })
{
    var motion = new AnimeWheel.Presentation.SpinMotion(duration, new Random(42));
    Check(motion.Distance(0) == 0 && motion.Distance(1) == 1, "Incorrect endpoints");
    Check(motion.Distance(.05) < .5 * (motion.Distance(.15) - motion.Distance(.10)), "Missing acceleration");
    Check(Enumerable.Range(1, 1000).All(i => motion.Distance(i / 1000d) > motion.Distance((i - 1) / 1000d)), "Reversed motion");
}
Console.WriteLine("Fractional odds, rerolls and acceleration OK");

// Enumerate distinct outcomes, weighting each path by its conditional probabilities.
// Recreate the same draw before replaying each path, including any byes.
foreach (var mode in Enum.GetValues<WheelMode>())
foreach (var weights in new[] { new[] { 4, 1, 1 }, new[] { 2, 3, 7, 9, 10 }, new[] { 1, 1, 1, 1, 1, 1, 1 } })
{
    var entries = weights.Select((w, i) => new WheelCandidate { Id = i.ToString(), Name = i.ToString(), Weight = w });
    var wins = new double[weights.Length];
    void Walk(int[] path, double mass)
    {
        var session = WheelSession.Create(entries, "test", mode, 4, 1, 1, null, true);
        if (mode == WheelMode.Tournament)
            session.InitializeDraw(() => 0);
        foreach (int offset in path)
        {
            int k = 0;
            var step = session.Prepare(() => k++ == 0 ? 0 : offset);
            Check(session.Apply(step.Number), "Replay failed");
        }
        if (!session.Active)
        {
            wins[session.Winner] += mass;
            return;
        }
        var options = session.Options();
        int units = options.Sum(o => o.Units);
        int start = 0;
        foreach (var option in options)
        {
            Check(option.Weight == session.LiveWeights[option.Index], "Wrong branch weight");
            double chance = (double)option.Units / units;
            Check(Math.Abs(chance - option.SpinChance) < 1e-12, "Displayed odds differ from draw");
            Walk(path.Append(start).ToArray(), mass * chance);
            start += option.Units;
        }
    }

    Walk(Array.Empty<int>(), 1);
    for (int i = 0; i < wins.Length; i++)
        Check(Math.Abs(wins[i] - (double)weights[i] / weights.Sum()) < 1e-10, $"{mode}: candidate {i}");
    Console.WriteLine($"{mode} {string.Join(",", weights)} OK");
}

foreach (int n in new[] { 9, 17, 32, 63, 400, 1000 })
{
    var entries = Enumerable.Range(0, n).Select(i => new WheelCandidate { Name = i.ToString(), Weight = i + 1 });
    var session = WheelSession.Create(entries, "test", WheelMode.Tournament, 4, 1, 1, null, true);
    var random = new Random(n);
    int Word() => random.Next(65536);
    session.InitializeDraw(Word);
    int[] Weights(int i) => session.MatchOptions(i).Select(o => o.Weight).ToArray();
    var initial = Enumerable.Range(0, session.Matches.Count).Select(Weights).ToArray();
    while (session.Active)
    {
        Check(session.Options().All(o => o.Weight == session.LiveWeights[o.Index]), "Wrong match weights");
        Check(session.Apply(session.Prepare(Word).Number), "Step failed");
        Check(session.LiveWeights.Sum() == n * (n + 1) / 2, "Total weight changed");
    }
    for (int i = 0; i < session.Matches.Count; i++)
        Check(Weights(i).SequenceEqual(initial[i]), $"Historical odds changed for match {i + 1}");
    Console.WriteLine($"{n} participants OK");
}

// Each stage owns its range. Totals can exceed the 32-bit per-spin representation.
var independent = new SpinTimings();
independent.Elimination[0] = new(50, 10001, 12000);
independent.Tournament[0] = new(0, 10002, 13000);
independent.Tournament[3] = new(3, 1, 1);
Check(independent.Valid(), "Independent stage times were rejected");
var longRun = WheelSession.Estimate(WheelMode.Elimination, 1000, 2, 1, int.MaxValue);
Check(longRun == (999, 999L, 999L * int.MaxValue), "Duration sum overflowed");
independent.Elimination[0].Min = 13000;
Check(!independent.Valid(), "Inverted range accepted");
independent.Elimination[0].Min = 0;
Check(!independent.Valid(), "Zero seconds accepted");
var participants = Enumerable.Range(1, 12).Select(i => new WheelCandidate { Id = i.ToString(), Name = i.ToString() });
foreach (var mode in Enum.GetValues<WheelMode>())
{
    var session = WheelSession.Create(participants, "long", mode, 2, 10001, int.MaxValue);
    Check(session.Duration() == (10001, int.MaxValue), "Long range changed");
    Check(session.Prepare(() => 0).Seconds == 10001, "Long range was not used");
}
Console.WriteLine("Independent stages and long durations OK");

// A session's colour snapshot is cosmetic. Every draw and audit must survive it unchanged.
int[] palette = Enumerable.Range(0, SectorColors.Count)
    .Select(i => (i * 47 % 256 << 16) | (i * 139 % 256 << 8) | (i * 71 % 256)).ToArray();
foreach (var mode in Enum.GetValues<WheelMode>())
foreach (int count in new[] { 2, 3, 5, 16, 31, 32, 33, 65, 400, 1000 })
{
    var roster = Enumerable.Range(0, count).Select(i => new WheelCandidate { Id = i.ToString(), Name = "Title" });
    var session = WheelSession.Create(roster, "colors", mode, 4, 1, 1, null, true);
    session.Id = $"colors-{mode}-{count}";
    session.InitializeDraw(() => 4);
    var hash = WheelAudit.ManifestHash(session);
    var draw = session.DrawWords.ToArray();
    var assigned = SectorColors.Assign(session, palette);
    session.SectorRgb = assigned.ToArray();
    Check(assigned.Length == count && assigned.All(palette.Contains), "Bad colour assignment");
    Check(assigned.Distinct().Count() == Math.Min(count, palette.Length), "Unnecessary reuse of a colour");
    Check(palette.Max(c => assigned.Count(x => x == c)) <= (count + 31) / 32, "Unbalanced palette");
    Check(session.DrawWords.SequenceEqual(draw) && hash == WheelAudit.ManifestHash(session), "Colours changed the draw");
    if (mode == WheelMode.Tournament)
    {
        foreach (var match in session.Matches.Where(m => m.Round == 0))
            CheckRing(match.Slots.Select(s => assigned[s.Candidate]).ToArray());
    }
    else
        CheckRing(assigned);

    if (count > 65)
        continue;
    while (session.Active)
    {
        foreach (var item in session.Options())
            Check(session.SectorRgb[item.Index] == assigned[item.Index], "Winner changed colour");
        Check(session.Apply(session.Prepare(() => 4).Number), "Failed to apply draw");
    }
    Check(assigned.SequenceEqual(SectorColors.Assign(session, palette)), "Replay changed colours");
}

static void CheckRing(int[] rgb)
{
    if (rgb.Length > 1)
        for (int i = 0; i < rgb.Length; i++)
            Check(rgb[i] != rgb[(i + 1) % rgb.Length], "Identical neighbouring colours");
}

// Two complementary pairs with similar shades must not dominate both semifinals.
var four = WheelSession.Create(participants.Take(4), "final", WheelMode.Tournament, 2, 1, 1, null, true);
four.Id = "four-finalists";
four.InitializeDraw(() => 4);
var families = new[] { 0xFE0020, 0x00FEE0, 0x5010F0, 0xE0E000 };
var shades = families.SelectMany(c => Enumerable.Range(0, 8).Select(i => c + i)).ToArray();
int[] finalists = SectorColors.Assign(four, shades);
Check(finalists.Select(c => c & 0xFFFFF0).Distinct().Count() == 4, "Finalists can receive near-identical shades");
Console.WriteLine("Session colours, seams and tournament carry-over OK");

Check(new SpinTimings().Tournament.Select(stage => (stage.Min, stage.Max))
    .SequenceEqual(new[] { (3, 8), (10, 25), (20, 45), (1, 420) }), "Wrong default tournament ranges");

// A uniform range overrides the stages. A zero range selects the saved timing rules.
foreach (var mode in Enum.GetValues<WheelMode>())
foreach (int uniform in new[] { 0, 7 })
{
    var entries = Enumerable.Range(1, 5).Select(i => new WheelCandidate
        { Id = i.ToString(), Name = i.ToString(), Weight = 1, Reddit = i == 1 });
    var spin = WheelSession.Create(entries, "audit", mode, 2, uniform, uniform, new SpinTimings(), true);
    Check(spin.Candidates[0].Reddit && !spin.Candidates[1].Reddit, "Lost Reddit flag in snapshot");
    spin.ManifestHash = WheelAudit.ManifestHash(spin);
    spin.FriendCode = "challenge";
    spin.InitializeDraw(() => 4);
    while (spin.Active)
    {
        var duration = spin.Duration();
        if (uniform > 0)
            Check(duration == (7, 7), "Uniform range was ignored");
        else if (mode == WheelMode.Elimination)
            Check(duration == (spin.Remaining >= 5 ? (8, 15) : spin.Remaining >= 3 ? (15, 25) : (45, 60)),
                "Wrong threshold for remaining participants");
        else if (mode == WheelMode.Tournament)
        {
            var rule = spin.Timings.Tournament[(int)spin.Matches[spin.NextMatch].Stage];
            Check(duration == (rule.Min, rule.Max), "Wrong tournament stage");
        }
        else
            Check(duration == (8, 8), "Existing ordinary presets must retain their default duration");
        Check(spin.Apply(spin.Prepare(() => 4).Number), "Failed to apply draw");
    }
    Check(WheelAudit.ManifestMatches(spin) && WheelAudit.Replays(spin), "Replay failed");
    var block = WheelAudit.BatchId(spin, 0);
    spin.FriendCode = "changed";
    Check(WheelAudit.ManifestMatches(spin) && WheelAudit.BatchId(spin, 0) != block, "Friend code binding failed");
    spin.Candidates[0].Weight++;
    Check(!WheelAudit.ManifestMatches(spin), "Modified odds were accepted");
    Console.WriteLine($"{mode} timing and audit OK ({uniform})");
}
