using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The session's counts (decision #108): how each turn is classified from the audits' events, what a summary holds, and that a
/// summary survives the file it's kept in until it's sent.
/// </summary>
public class SessionStatsTests
{
    private static readonly SessionInfo Info = new("1.2.3", "0.9", OtherMods: false);

    private static SessionStats Fight(params DevEvent[] events)
    {
        var sessionStats = new SessionStats();
        sessionStats.Post(new CombatStarted("Jaw Worm", Players: 1, "Ironclad"));
        foreach (var devEvent in events) sessionStats.Post(devEvent);
        return sessionStats;
    }

    [Fact]
    public void ATurnCheckedAndMatchedIsClean()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone("play", Turn: 1, Matched: true, "Strike"), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null), new TurnStarted(Turn: 2));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(2, sessionSummary.Turns);
        Assert.Equal(2, sessionSummary.Clean); // turn 2 is the fight's last so far: its plays decide (it has none)
        Assert.Equal((1, 1), (sessionSummary.Forecast.Checked, sessionSummary.Forecast.Matched));
        Assert.Equal((1, 1), (sessionSummary.Plays.Checked, sessionSummary.Plays.Matched));
    }

    /// <summary>
    /// The audits outside the turns (intent rolls, potions, reminders, rest) are counted on their own: a mismatch or a skip there is in
    /// the summary but never changes how a fight's turn is classified, and never mixes into the plays' counts.
    /// </summary>
    [Fact]
    public void AuditsOutsideTheTurnsAreCountedApart()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone(Audits.Play, Turn: 1, Matched: true, "Strike"), new CheckDone(Audits.Forecast, Turn: 1, Matched: true, Detail: null),
            new CheckDone(Audits.Intent, Turn: 0, Matched: false, "JawWorm"), new CheckDone(Audits.Intent, Turn: 0, Matched: true, "JawWorm"),
            new CheckSkipped(Audits.Intent, Turn: 0, SkipReason.MoveRulesUnread, "Doormaker"),
            new CheckDone(Audits.Potion, Turn: 0, Matched: true, "FirePotion"), new TurnStarted(Turn: 2));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(2, sessionSummary.Clean);
        Assert.Equal((1, 1, 0), (sessionSummary.Plays.Checked, sessionSummary.Plays.Matched, sessionSummary.Plays.Skipped));
        Assert.Equal((2, 1, 1), (sessionSummary.Others[Audits.Intent].Checked, sessionSummary.Others[Audits.Intent].Matched, sessionSummary.Others[Audits.Intent].Skipped));
        Assert.Equal(1, sessionSummary.Others[Audits.Intent].Mismatches["JawWorm"]);
        Assert.Equal(1, sessionSummary.Others[Audits.Intent].SkipReasons["the enemy's move rules couldn't be read"]);
        Assert.Equal((1, 1), (sessionSummary.Others[Audits.Potion].Checked, sessionSummary.Others[Audits.Potion].Matched));
        var back = SessionSummary.FromJson(sessionSummary.ToJson())!;
        Assert.Equal(2, back.Others[Audits.Intent].Checked);
    }

    [Fact]
    public void TheWorstThingThatHappenedInATurnDecidesIt()
    {
        var sessionStats = Fight(
            new TurnStarted(Turn: 1), new CheckDone("play", Turn: 1, Matched: false, "proc"), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null),
            new TurnStarted(Turn: 2), new CheckSkipped("play", Turn: 2, SkipReason.SimulationPending, "Bash"),
            new SearchDone("the turn forecast", SearchDone.ContextOf(combat: 1, turn: 2), Steps: 10, Copies: 1000, PeakHeld: 100, Ms: 5, Background: false, "the memory cap", Cancelled: false),
            new CheckDone("forecast", Turn: 2, Matched: true, Detail: null),
            new TurnStarted(Turn: 3), new CheckSkipped("forecast", Turn: 3, SkipReason.ExtraTurn, Detail: null),
            new TurnStarted(Turn: 4), new CheckDone("forecast", Turn: 4, Matched: true, Detail: null),
            new TurnStarted(Turn: 5));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(5, sessionSummary.Turns);
        Assert.Equal(1, sessionSummary.Mismatched); // turn 1
        Assert.Equal(1, sessionSummary.Capped);     // turn 2: the cap outranks its skip
        Assert.Equal(1, sessionSummary.Unchecked);  // turn 3
        Assert.Equal(2, sessionSummary.Clean);      // turns 4 and 5
        Assert.Equal(1, sessionSummary.Plays.Mismatches["proc"]);
        Assert.Equal(1, sessionSummary.Searches.Caps["the memory cap"]);
    }

    [Fact]
    public void ATurnWhoseEnemyTurnWasNeverCheckedIsAGapUnlessTheFightEndedThere()
    {
        // Turn 1's enemy turn came (turn 2 followed) but no check said anything: unchecked, with that as the reason.
        var sessionStats = Fight(new TurnStarted(Turn: 1), new TurnStarted(Turn: 2), new CheckDone("play", Turn: 2, Matched: true, "Strike"), new CombatEnded(),
            new CombatStarted("Cultist", Players: 1, "Ironclad"), new TurnStarted(Turn: 1));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(3, sessionSummary.Turns);
        Assert.Equal(1, sessionSummary.Unchecked);
        Assert.Equal(2, sessionSummary.Clean); // the first fight's last turn (it won the fight), and the second fight's turn so far
        Assert.Equal(1, sessionSummary.Forecast.SkipReasons["no check came for this turn's enemy turn"]);
        Assert.Equal(2, sessionSummary.Combats);
    }

    [Fact]
    public void AChecksThatComesAfterItsFightEndedCountsInItsLastTurn()
    {
        // The killing play's check comes a frame after the fight is over (no turn number to read then: 0).
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null), new TurnStarted(Turn: 2), new CombatEnded(),
            new CheckDone("play", Turn: 0, Matched: false, "damage"));
        var sessionSummary = sessionStats.Summary("won", Info);
        Assert.Equal(2, sessionSummary.Turns);
        Assert.Equal(1, sessionSummary.Mismatched);
        Assert.Equal(1, sessionSummary.Clean);
    }

    [Fact]
    public void AnExpectedSkipIsCountedButLeavesTheTurnClean()
    {
        // The play that won the fight: its state after it can never be checked (decision #577: nothing to check, by its reason).
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null), new TurnStarted(Turn: 2),
            new CheckSkipped("play", Turn: 2, SkipReason.FightEnded.Under("state after the play"), "Strike"), new CheckDone("play", Turn: 2, Matched: true, "Strike"),
            new CombatEnded());
        var sessionSummary = sessionStats.Summary("won", Info);
        Assert.Equal(2, sessionSummary.Clean);
        Assert.Equal(0, sessionSummary.Unchecked);
        Assert.Equal(1, sessionSummary.Plays.Skipped);
        Assert.Equal(1, sessionSummary.Plays.SkipReasons["state after the play: the fight ended (expected)"]);
        // A gap still makes the turn unchecked.
        sessionStats.Post(new CombatStarted("Cultist", Players: 1, "Ironclad"));
        sessionStats.Post(new TurnStarted(Turn: 1));
        sessionStats.Post(new CheckSkipped("play", Turn: 1, SkipReason.NotCaptured.Under("state after the play"), "Strike"));
        Assert.Equal(1, sessionStats.Summary("menu", Info).Unchecked);
    }

    /// <summary>
    /// Decision #577: a skip another check holds (Cloak Clasp's block, paid as your turn ends: the enemy turn's check holds what it pays)
    /// counts by that check's result, never as a gap of its own: clean when it matched, mismatched when it didn't, unchecked for its own gap
    /// or when none came though the fight went on; on the fight's last turn, with no enemy turn, the plays decide.
    /// </summary>
    [Fact]
    public void ASkipHeldByTheEnemyTurnsCheckCountsByThatChecksResult()
    {
        var held = SkipReason.PayoutAtTurnEnd.Under("given up");
        var sessionStats = Fight(
            new TurnStarted(Turn: 1), new CheckSkipped(Audits.Play, Turn: 1, held, "Strike"), new CheckDone(Audits.Forecast, Turn: 1, Matched: true, Detail: null),
            new TurnStarted(Turn: 2), new CheckSkipped(Audits.Play, Turn: 2, held, "Strike"), new CheckDone(Audits.Forecast, Turn: 2, Matched: false, "HP lost"),
            new TurnStarted(Turn: 3), new CheckSkipped(Audits.Play, Turn: 3, held, "Strike"), new CheckSkipped(Audits.Forecast, Turn: 3, SkipReason.ForecastBranchNotModelled, Detail: null),
            new TurnStarted(Turn: 4), new CheckSkipped(Audits.Play, Turn: 4, held, "Strike"),
            new TurnStarted(Turn: 5), new CheckSkipped(Audits.Play, Turn: 5, held, "Strike"));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal((2, 1, 2), (sessionSummary.Clean, sessionSummary.Mismatched, sessionSummary.Unchecked)); // clean: 1 and 5; unchecked: 3 and 4
        Assert.Equal(5, sessionSummary.Plays.SkipReasons[held.Text + " (held)"]);
        Assert.Equal(1, sessionSummary.Forecast.SkipReasons[SkipReason.NoCheckCame.Text]); // turn 4
    }

    /// <summary>
    /// Decision #577: what each turn counts as is posted as it changes (TurnCounted), with what made it so in words: the dev dashboard's
    /// squares show these, so the squares, the headline and the session's counts are one rule.
    /// </summary>
    [Fact]
    public void EachTurnsCountIsPostedAsItChangesWithWhatMadeItSo()
    {
        var posted = new List<TurnCounted>();
        var sessionStats = new SessionStats(post: devEvent => posted.Add(Assert.IsType<TurnCounted>(devEvent)));
        sessionStats.Post(new CombatStarted("Jaw Worm", Players: 1, "Ironclad"));
        sessionStats.Post(new TurnStarted(Turn: 1));
        sessionStats.Post(new CheckDone(Audits.Play, Turn: 1, Matched: true, "Strike"));
        sessionStats.Post(new CheckSkipped(Audits.Play, Turn: 1, SkipReason.FightEnded.Under("state after the play"), "Strike")); // nothing to check: no change
        sessionStats.Post(new CheckSkipped(Audits.Play, Turn: 1, SkipReason.OutcomeCapOrUnmodelled.Under("preview"), "Purity"));
        sessionStats.Post(new CheckSkipped(Audits.Play, Turn: 1, SkipReason.OutcomeCapOrUnmodelled.Under("preview"), "Purity")); // the same why: no change
        sessionStats.Post(new TurnStarted(Turn: 2)); // turn 1's enemy turn came, with no check of it
        sessionStats.Post(new CheckDone(Audits.Forecast, Turn: 1, Matched: false, "HP lost"));
        Assert.Equal(new[]
        {
            "1 clean: ",
            "1 unchecked: preview: its outcome stopped at a cap or met something not modelled (shown with a ?)",
            "1 unchecked: preview: its outcome stopped at a cap or met something not modelled (shown with a ?) | " + SkipReason.NoCheckCame.Text,
            "2 clean: ",
            "1 mismatched: enemy turn: HP lost",
        }, posted.Select(turnCounted => $"{turnCounted.Turn} {turnCounted.CountsAs}: {string.Join(" | ", turnCounted.Why)}"));
        // The summary counts the same turns the same way.
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal((1, 1), (sessionSummary.Mismatched, sessionSummary.Clean));
    }

    /// <summary>
    /// Decision #578: a skip's group is its reason's own (a SkipReason), never read from its text: what your turn's end pays is held by the enemy
    /// turn's check; the fight's end, your turn's end and your picks inside a play (a count you choose too: the owner's call) leave nothing to check;
    /// the rest are gaps naming their TRACKER item. A variable part or the check it skips leaves the group as it is, and the stream's text reads
    /// as before.
    /// </summary>
    [Fact]
    public void EverySkipCarriesItsReasonsGroup()
    {
        (SkipReason Reason, SkipGroup Group, string Item)[] expected =
        {
            (SkipReason.PayoutAtTurnEnd.Under("given up"), SkipGroup.Held, Audits.Forecast),
            (SkipReason.SetOffAfterThePlay.Under("didn't fire"), SkipGroup.Held, Audits.Forecast),
            (SkipReason.FightEndedPayout.Under("given up"), SkipGroup.Expected, "the fight ended before the check could look"),
            (SkipReason.TurnEnded.Under("state after the play"), SkipGroup.Expected, "your turn's end ran before the check could look"),
            (SkipReason.PickTookFollowedCard.Under("lethal"), SkipGroup.Expected, "a pick inside the play is a decision of its own (decision #167)"),
            (SkipReason.PickPlayedItself.Under("budget"), SkipGroup.Expected, "a pick inside the play is a decision of its own (decision #167)"),
            (SkipReason.PickHowManyFromHand.Under("state after the play"), SkipGroup.Expected, "a pick inside the play is a decision of its own (decision #167)"),
            (SkipReason.SimulationPending, SkipGroup.Gap, "Skip reasons the play and forecast audits still count"),
            (SkipReason.NotModelled.With("a Sly card you discard plays itself, and its play isn't built").Under("state after the play"), SkipGroup.Gap, "Not modelled, or stopped at a cap"),
            (SkipReason.RandomAutoPlays.Under("budget"), SkipGroup.Gap, "Auto-plays inside a play ("),
            (SkipReason.ShownNotFinished, SkipGroup.Gap, "The shown-tabs check (tabs in hand against the play's start)"),
            (SkipReason.ForecastNoResult, SkipGroup.Gap, "The forecast audit skips"),
        };
        foreach (var (reason, group, item) in expected)
        {
            var skipped = new CheckSkipped(Audits.Play, Turn: 1, reason, Detail: null);
            Assert.Equal((group, item), (reason.Group, reason.Item));
            Assert.Equal((SkipGroups.Name(group), item, group == SkipGroup.Expected), (skipped.Group, skipped.Item, skipped.Expected));
        }
        Assert.Equal("budget: random auto-plays", SkipReason.RandomAutoPlays.Under("budget").Text);
        Assert.Equal("projection: SummonNextTurnPower's AfterPlayerTurnStart isn't read", SkipReason.ProjectionUnknown.With("SummonNextTurnPower's AfterPlayerTurnStart isn't read").Text);
        Assert.Same(SkipReason.NotModelled, SkipReason.NotModelled.With("x").Under("lethal").Declared);
    }

    /// <summary>Decision #578: the stream's line keeps its reason as text, with its group and item beside it; the typed reason itself isn't written.</summary>
    [Fact]
    public void TheStreamWritesASkipsReasonAsText()
    {
        var line = DevSink.Line(seconds: 1, new CheckSkipped(Audits.Play, Turn: 2, SkipReason.RandomAutoPlays.Under("budget"), "Strike"));
        Assert.Contains("\"reason\":\"budget: random auto-plays\"", line);
        Assert.Contains("\"group\":\"gap\"", line);
        Assert.Contains("\"item\":\"Auto-plays inside a play (\"", line);
        Assert.DoesNotContain("\"why\"", line);
    }

    [Fact]
    public void ASearchFromAnotherFightDoesntMarkThisOnesTurn()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null),
            new SearchDone("old", SearchDone.ContextOf(combat: 0, turn: 1), Steps: 1, Copies: 1, PeakHeld: 1, Ms: 1, Background: true, "the work cap", Cancelled: false), new TurnStarted(Turn: 2));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(0, sessionSummary.Capped);
        Assert.Equal(1, sessionSummary.Searches.Caps["the work cap"]); // still counted among the searches
    }

    [Fact]
    public void SearchesWaitsAndFramesAreSummed()
    {
        var sessionStats = Fight(
            new SearchDone("a", Context: 0, Steps: 5, Copies: 100, PeakHeld: 10, Ms: 2, Background: false, Cap: null, Cancelled: false),
            new SearchDone("b", Context: 0, Steps: 50, Copies: 30_000, PeakHeld: 900, Ms: 40, Background: true, Cap: null, Cancelled: false),
            new SearchDone("c", Context: 0, Steps: 3, Copies: 70, PeakHeld: 5, Ms: 1, Background: true, Cap: null, Cancelled: true),
            new FrameWait(Ms: 8, Missed: true), new FrameWait(Ms: 1, Missed: false), new Unsettled(Ms: 120), new ReportSent("proc", "abc"));
        foreach (var milliseconds in new[] { 1.0, 2, 3, 45 }) sessionStats.Frame(milliseconds, gapMs: 16);
        sessionStats.Frame(modMs: 1, gapMs: 120); // a stall of the game's own
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(3, sessionSummary.Searches.Count);
        Assert.Equal(1, sessionSummary.Searches.Background);
        Assert.Equal(1, sessionSummary.Searches.Cancelled);
        Assert.Equal(70, sessionSummary.Searches.CancelledCopies);
        Assert.Equal(30_170, sessionSummary.Searches.Copies);
        Assert.Equal(900, sessionSummary.Searches.MaxHeld);
        Assert.Equal("b", sessionSummary.Searches.Slowest);
        Assert.Equal(40, sessionSummary.Searches.Ms.Max);
        Assert.Equal(2, sessionSummary.Waits.Ms.Count);
        Assert.Equal(1, sessionSummary.Waits.Missed);
        Assert.Equal(120, sessionSummary.Unsettled.Max);
        Assert.Equal(5, sessionSummary.Frames.ModMs.Count);
        Assert.Equal(1, sessionSummary.Frames.Slow);
        Assert.Equal(1, sessionSummary.Frames.GameStalls);
        Assert.Equal(1, sessionSummary.Reports["proc"]);
    }

    [Fact]
    public void FightFramesAreCountedAgainstTheBudgetOfAFrameAt165Fps()
    {
        // Decision #407: a fight frame where the mod took over 6 ms is one a player at 165 fps loses. Counted with the feature that took most of it
        // (the game's hooks aside: outside the frame's time), and the longest run of them in a row with the feature behind most of its frames.
        var sessionStats = new SessionStats();
        sessionStats.Frame(modMs: 20, gapMs: 16); // before any fight: not counted
        sessionStats.Post(new CombatStarted("Jaw Worm", Players: 1, "Ironclad"));
        var forecast = new[] { ("turn-forecast", 7.0), ("hook:AfterCardPlayed", 30.0) };
        var tabs = new[] { ("card-tabs", 8.0), ("turn-forecast", 1.0) };
        sessionStats.Frame(modMs: 7, gapMs: 15, forecast);
        sessionStats.Frame(modMs: 2, gapMs: 15, forecast); // under the budget: the run ends
        sessionStats.Frame(modMs: 9, gapMs: 15, tabs);
        sessionStats.Frame(modMs: 7, gapMs: 15, forecast);
        sessionStats.Frame(modMs: 10, gapMs: 15, tabs);
        sessionStats.Frame(modMs: 6, gapMs: 15, tabs); // at the budget: not over
        sessionStats.Post(new CombatEnded());
        sessionStats.Frame(modMs: 20, gapMs: 16); // after it: not counted
        var fights = sessionStats.Summary("menu", Info).FightFrames;
        Assert.Equal(6, fights.Frames);
        Assert.Equal(4, fights.OverBudget);
        Assert.Equal(3, fights.LongestRun);
        Assert.Equal("card-tabs", fights.LongestRunBy);
        Assert.Equal(2, fights.OverBudgetBy["card-tabs"]);
        Assert.Equal(2, fights.OverBudgetBy["turn-forecast"]);
        Assert.False(fights.OverBudgetBy.ContainsKey("hook:AfterCardPlayed"));
        Assert.Equal(67, fights.Fps); // 6 frames 15 ms apart
        // Kept through the file the summary waits in.
        var kept = SessionSummary.FromJson(sessionStats.Summary("menu", Info).ToJson())!.FightFrames;
        Assert.Equal((4, 3, "card-tabs"), (kept.OverBudget, kept.LongestRun, kept.LongestRunBy));
    }

    [Fact]
    public void TakingTheSummaryChangesNothing()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckDone("forecast", Turn: 1, Matched: true, Detail: null), new TurnStarted(Turn: 2));
        var summary = sessionStats.Summary("unseen", Info).ToJson();
        var sessionSummary = sessionStats.Summary("unseen", Info);
        Assert.Equal(2, sessionSummary.Turns);
        Assert.Equal(SessionSummary.FromJson(summary)!.Clean, sessionSummary.Clean);
    }

    [Fact]
    public void ReasonListsKeepTheMostFrequent()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1));
        for (var i = 0; i < SessionStats.MaxReasons + 5; i++)
            for (var repeat = 0; repeat <= i; repeat++) sessionStats.Post(new CheckSkipped("play", Turn: 1, SkipReason.NotModelled.With($"reason {i}"), Detail: null));
        var sessionSummary = sessionStats.Summary("menu", Info);
        Assert.Equal(SessionStats.MaxReasons, sessionSummary.Plays.SkipReasons.Count);
        Assert.Contains($"not modelled: reason {SessionStats.MaxReasons + 4}", sessionSummary.Plays.SkipReasons.Keys);
        Assert.DoesNotContain("not modelled: reason 0", sessionSummary.Plays.SkipReasons.Keys);
    }

    [Fact]
    public void TheSummaryRoundTripsThroughItsFile()
    {
        var sessionStats = Fight(new TurnStarted(Turn: 1), new CheckSkipped("forecast", Turn: 1, SkipReason.ForecastBranchNotModelled, Detail: null));
        var json = sessionStats.Summary("unseen", Info).ToJson();
        Assert.Contains("\"v\":1", json);
        Assert.Contains("\"gc\":{\"gen0\":", json); // the Sentry sync reads gc.gen0 (session-metrics.mjs)
        Assert.Contains("\"skipReasons\":{\"a branch the forecast didn't model\":1}", json);
        var back = SessionSummary.FromJson(json)!;
        Assert.Equal(SessionSummary.Format, back.FormatVersion);
        Assert.Equal("1.2.3", back.Mod);
        Assert.Equal(1, back.Unchecked);
        Assert.Null(SessionSummary.FromJson("{not json"));
    }

    [Theory]
    [InlineData(new[] { 1.0, 2, 3, 4, 100 }, 0.5, 3.1)]
    [InlineData(new[] { 0.05 }, 0.95, 0.05)]
    [InlineData(new[] { 25.0, 25.5 }, 1.0, 25.5)]
    [InlineData(new double[0], 0.95, 0)]
    public void PercentilesAreTheirBucketsUpperEdgeNeverAboveTheLargest(double[] values, double percentile, double expected)
    {
        var histogram = new Histogram();
        foreach (var value in values) histogram.Add(value);
        Assert.Equal(expected, histogram.Percentile(percentile), 6);
    }

    [Fact]
    public void EventKindsAreKebabCase()
    {
        Assert.Equal("search-done", new SearchDone("x", Context: 0, Steps: 0, Copies: 0, PeakHeld: 0, Ms: 0, Background: false, Cap: null, Cancelled: false).Kind);
        Assert.Equal("combat-ended", new CombatEnded().Kind);
    }

    [Fact]
    public async Task ASearchPostsWhatItDidWithTheTurnItStartedOn()
    {
        var seen = new List<SearchDone>();
        void Take(DevEvent devEvent) { if (devEvent is SearchDone searchDone && searchDone.Label == "telemetry test") lock (seen) seen.Add(searchDone); }
        DevEvents.Posted += Take;
        try
        {
            SimJob.Context = SearchDone.ContextOf(combat: 7, turn: 3);
            var state = new SimState();
            state.Enemies.Add(new SimEnemy { Id = 0, Name = "E", Hp = 20, Hits = new() { 5 } });
            var job = SimJob.Start(SimSearch.Of(state, play: null), "telemetry test");
            SimJob.Context = 0;
            // Up to a minute: the search queues behind the other tests' on the shared workers; one that never finishes still fails (a timeout).
            await job.Ready.WaitAsync(TimeSpan.FromSeconds(60));
            SpinWait.SpinUntil(() => { lock (seen) return seen.Count > 0; }, 60_000);
            var searchDone = Assert.Single(seen);
            Assert.Equal(7, searchDone.Combat);
            Assert.Equal(3, searchDone.Turn);
            Assert.False(searchDone.Cancelled);
            Assert.Null(searchDone.Cap);
            Assert.True(searchDone.Steps > 0);
        }
        finally
        {
            DevEvents.Posted -= Take;
        }
    }
}
