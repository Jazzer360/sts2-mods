using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The simulator runs on the game's frame (every card's simulations in parallel, the frame waits for
/// them), so one simulation must stay cheap whatever the fight. Checked by counting its work, which is the
/// same on every machine (decision #31), not by timing it:
///  - the bound: every fight, for any mix of enemies, players, orbs and effects, finishes well inside the memory cap (decision
///    #107: SimWork.MaxHeldStates), every step merging identical branches (EveryFightFinishesInsideTheCap);
///  - the scenarios: today's copies, steps and bytes allocated for the heavy fights, with headroom, so a
///    change that makes the simulator do more work fails on any machine. When a change is meant to cost
///    more, raise the limit in the same commit and say why.
/// No limit is on time (decision #708): a scenario's time per simulation is written to the test's output, a number to read (and tools/SimProfile's,
/// on the Release build the game runs), never a pass or a fail, since the machine's load moves it and nothing else does. The scenarios are kept
/// small enough that the whole class runs in a few seconds: the busiest boards (four Defects with ten orbs each) are measured by hand, not here.
/// What's measured is the scenario's own work alone (decision #705): the class runs with no other test of the suite beside it (its collection's
/// DisableParallelization: another test's garbage collections suspend this thread, and its threads take the cores), and every play is warmed up
/// before the measured pass (the first call's JIT and caches are what ran before, not the scenario's).
/// </summary>
[Collection(nameof(SimPerformanceTests))]
public class SimPerformanceTests
{
    private readonly ITestOutputHelper _out;

    public SimPerformanceTests(ITestOutputHelper output) => _out = output;

    private static SimOrb Lightning() => new() { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 };
    private static SimOrb Frost() => new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 };
    private static SimPlay Shatter() => new() { OrbOps = { new OrbOp { Operation = OrbOp.Kind.EvokeAllTwice } } };

    /// <summary>The most work any one of these simulations did, the bytes all of them allocated, and their time a simulation (logged, never a limit).</summary>
    private sealed record Cost(int Copies, int Stepped, int Steps, int MaxStepCopies, int PeakHeld, long Bytes, double Ms);

    private static Cost Measure(SimState state, IReadOnlyList<SimPlay?> plays)
    {
        // Warm up (JIT, first-call allocations) every play the way it would be after the first frame in game: a play left cold put its path's JIT in
        // the measured pass (a pick on a Dazed board: 3.6 ms a simulation where its run takes 0.3).
        foreach (var play in plays) SimEngine.Run(state, play);
        int copies = 0, stepped = 0, steps = 0, maxStep = 0, held = 0;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        foreach (var play in plays)
        {
            var outcome = SimEngine.Run(state, play);
            copies = Math.Max(copies, outcome.Copies);
            stepped = Math.Max(stepped, outcome.Stepped);
            steps = Math.Max(steps, outcome.Steps);
            maxStep = Math.Max(maxStep, outcome.MaxStepCopies);
            held = Math.Max(held, outcome.PeakHeld);
            Assert.False(outcome.Truncated);
        }
        stopwatch.Stop();
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        return new Cost(copies, stepped, steps, maxStep, held, bytes, stopwatch.Elapsed.TotalMilliseconds / plays.Count);
    }

    // ------------------------------------------------------------------ the scenarios

    /// <summary>Three enemies, six Lightning orbs, Juggernaut: ten cards, once per target.</summary>
    private static (SimState, List<SimPlay?>) BranchHeavyHand()
    {
        var state = new SimState();
        for (var i = 0; i < 3; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 20 + i * 7, Block = 5, Hits = new() { 6, 6 } });
        state.You.Orbs = Enumerable.Range(0, 6).Select(_ => Lightning()).ToList();
        state.You.OrbCapacity = 6;
        state.You.Juggernaut = 4;
        state.You.Plating = 3;
        state.WithRelic(Who.You, RelicId.Orichalcum, "Block", value: 6);
        var plays = new List<SimPlay?> { null };
        for (var copy = 0; copy < 10; copy++)
            for (var target = 0; target < 3; target++)
                plays.Add(new SimPlay
                {
                    HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1, HitDamage = { [0] = 9, [1] = 9, [2] = 9 },
                    BlockAmount = 5, BlockGains = copy % 2,
                    OrbOps = { new OrbOp { Operation = OrbOp.Kind.Channel, Orb = Lightning() } },
                });
        return (state, plays);
    }

    /// <summary>
    /// You and three teammates with 6 Lightning orbs each against four enemies (4^24 roll sequences; merged, a few thousand
    /// branches). With 10 orbs each it's about 460,000 copies and 2 s a simulation (decision #107), too slow to run on every push.
    /// </summary>
    private static (SimState, List<SimPlay?>) FourDefects()
    {
        var state = new SimState();
        for (var i = 0; i < 4; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 60 + i * 11, Block = 4, Hits = new() { 9, 9 } });
        state.You.OrbCapacity = 6;
        state.You.Orbs = Enumerable.Range(0, 6).Select(_ => Lightning()).ToList();
        for (var target = 0; target < 3; target++)
            state.Teammates.Add(new SimPlayer { OrbCapacity = 6, HandCount = -1, Orbs = Enumerable.Range(0, 6).Select(_ => Lightning()).ToList() });
        state.TeammatesBeforeMe = 1;
        var plays = new List<SimPlay?> { null };
        plays.AddRange(Enumerable.Range(0, 4).Select(target => new SimPlay { HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1, HitDamage = { [0] = 9, [1] = 9, [2] = 9, [3] = 9 } }));
        return (state, plays);
    }

    /// <summary>
    /// Two players, each with Beacon of Hope, Juggernaut and Frost, against two enemies (four: about 1 s a simulation): every block gain shares block, each share hits a random enemy.
    /// With three or four such players the chain inside each step runs on every branch and meets the work cap (decision #107's
    /// follow-up; SimStepBudgetTests checks the cap stops it).
    /// </summary>
    private static (SimState, List<SimPlay?>) BeaconAndJuggernaut()
    {
        var state = new SimState();
        for (var i = 0; i < 2; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 300, Hits = new() { 6 } });
        void Setup(int id)
        {
            var player = state.MutablePlayer(id);
            player.Juggernaut = 3;
            player.Plating = 4;
            player.WithBeaconOfHope();
            player.OrbCapacity = 3;
            player.Orbs = Enumerable.Range(0, 3).Select(_ => Frost()).ToList();
            state.WithRelic(id, RelicId.Orichalcum, "Block", value: 6);
        }
        state.Teammates.Add(new SimPlayer { Hp = 80, HandCount = -1 });
        Setup(Who.You);
        Setup(Who.Teammate(0));
        var plays = new List<SimPlay?> { null };
        plays.AddRange(Enumerable.Range(0, 4).Select(_ => new SimPlay { BlockAmount = 5, BlockGains = 1 }));
        return (state, plays);
    }

    /// <summary>
    /// A teammate's Stampede twice from a hand nobody else knows (decision #892), a big deck's kinds of Attack and Skills beside them, three enemies: every pair
    /// of cards at every pair of targets, for each card of your hand at each enemy.
    /// </summary>
    private static (SimState, List<SimPlay?>) TeammatesUnseenStampede(int kinds, int picks)
    {
        var state = new SimState();
        for (var i = 0; i < 3; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 60 + i * 11, Block = 4, Hits = new() { 9, 9 } });
        state.You.Hp = state.You.MaxHp = 70;
        var mate = Who.Teammate(teammateIndex: 0);
        SimPlay Attack(int kind, int target) => new()
        {
            Name = $"Attack{kind}", IsAttack = true, HandCard = SimUnseenCards.HandId, HandDelta = -1, TargetId = target,
            Card = new SimCardPlay(new SimCard($"Attack{kind}", SimCardType.Attack), mate, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new AttackAction(Hits: 1 + kind % 2, SimPlay.Target.Single, new DamageSpec(Base: 5 + kind, SimProps.Move)) },
        };
        var cards = Enumerable.Range(start: 0, kinds).Select(kind => new SimUnseenCard(kind,
            new SimHandCard { Id = SimUnseenCards.HandId, Name = $"Attack{kind}", IsAttack = true, Cost = 1, Plays = Enumerable.Range(start: 0, count: 3).Select(target => Attack(kind, target)).ToList() },
            Count: 2, SimUnseenPlace.MaybeInHand)).ToList();
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60, HandCount = 5, Stampede = picks, DrawPileCount = 15, DiscardPileCount = 5, Unseen = new SimUnseenCards(cards) { Others = 12 } });
        var plays = new List<SimPlay?> { null };
        for (var card = 0; card < 5; card++)
            for (var target = 0; target < 3; target++)
                plays.Add(new SimPlay { HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1, HitDamage = { [0] = 6 + card, [1] = 6 + card, [2] = 6 + card } });
        return (state, plays);
    }

    /// <summary>Two enemies, two Lightning orbs and a Frost orb: a few random targets.</summary>
    private static (SimState, List<SimPlay?>) TypicalFight()
    {
        var state = new SimState();
        for (var i = 0; i < 2; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 30, Hits = new() { 8 } });
        state.You.Orbs = new() { Lightning(), Lightning(), Frost() };
        state.You.OrbCapacity = 3;
        var plays = new List<SimPlay?> { null };
        plays.AddRange(Enumerable.Range(0, 16).Select(target => new SimPlay { HitTarget = SimPlay.Target.Single, TargetId = target % 2, Hits = 1, HitDamage = { [0] = 6, [1] = 6 } }));
        return (state, plays);
    }

    /// <summary>
    /// Two cards you pick from your hand to discard (Prepared+, Hidden Daggers) from two plain cards, a Dazed and a Burn, then three Lightning orbs at two
    /// enemies as your turn ends: each way of picking is followed through the orbs' rolls (decision #441), and the orders of picking that end the same are
    /// one (decision #443).
    /// </summary>
    private static (SimState, List<SimPlay?>) PickOnADazedBoard()
    {
        var plain = new SimDrawCard("plain");
        var dazed = new SimDrawCard("dazed") { Fading = true };
        var burn = new SimDrawCard("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
        var state = new SimState();
        for (var i = 0; i < 2; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 30, Hits = new() { 8 } });
        state.You.Orbs = new() { Lightning(), Lightning(), Lightning() };
        state.You.OrbCapacity = 3;
        state.You.HandCount = 1 + 4;
        state.You.Fading = 1;
        state.You.TurnEndCards.Add(burn.TurnEnd!);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 4) } };
        var discard = new SimPlay
        {
            Name = "Prepared", HandCard = 7, HandDelta = -1,
            Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Discarded, Most = 2, PickedFrom = new[] { new SimDrawGroup(plain, Count: 2), new SimDrawGroup(dazed, Count: 1), new SimDrawGroup(burn, Count: 1) } } },
        };
        return (state, new List<SimPlay?> { null, discard });
    }

    /// <summary>
    /// The board of a dev stream (stream-20261204-203459, t≈387.8 to 389.3, turn 3): Phrog Parasite Elite at 17 HP with Infested, five Lightning orbs at 4
    /// (Focus 1), and a Strike for 6 at it. The Strike leaves it at 11 and the third orb's hit as your turn ends kills it; Infested's four Wrigglers join
    /// (each a HP none before it took, 17 to 21: decision #276), and the last two orbs hit them at random. Ending the turn now, the fifth orb kills it.
    /// The stream's searches: the Strike 1,919 copies, 2,400 states held at most, 24 to 35 ms; ending the turn 119 copies, 240 held.
    /// </summary>
    internal static (SimState, List<SimPlay?>) PhrogParasitesWrigglers()
    {
        var state = new SimState { TurnNumber = 3 };
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasiteElite", Hp = 17, Hits = new() { 4, 4, 4, 4 },
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1),
            Spawns = Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 17, 18, 19, 20, 21 })
                { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true, NextMoveId = "SPAWNED_MOVE" }).ToList(),
        });
        state.You.OrbCapacity = 5;
        state.You.Orbs = Enumerable.Range(0, 5).Select(_ => new SimOrb { Kind = OrbKind.Lightning, Passive = 4, Evoke = 9 }).ToList();
        var strike = new SimPlay
        {
            Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0, Hits = 1, HitDamage = { [0] = 6 },
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        return (state, new List<SimPlay?> { null, strike });
    }

    /// <summary>
    /// Limits per scenario: the most state copies, branches stepped and steps of one simulation, and the
    /// bytes allocated for all of them. Measured on the current simulator, plus about 25% (bytes
    /// 50%: they move a little between .NET versions). The times in the notes below are measurements; the time limits they speak of were
    /// taken out of pass and fail by decision #708.
    /// </summary>
    public static IEnumerable<object[]> Scenarios() => new[]
    {
        // Measured (2026-11-19, decision #107: one merged search, nothing cut off): copies, stepped, steps, bytes, ms.
        // branch-heavy hand's stepped: 6,000 from 4,200 (2026-11-25, decision #289): Plating, read from its code, listens to the enemies' turn start (an
        // enemy's Plating comes down there), so every branch steps through that hook too: 4,767 measured.
        // branch-heavy hand's steps 34 from 32 and bytes 330 MB from 290, Beacon of Hope and Juggernaut's stepped 420 from 350 (2026-11-25, decision #302):
        // the enemies' side's turn end runs its hooks (an enemy's Plating gains its block there; Orichalcum's BeforeSideTurnEnd waits on its own field,
        // which the engine couldn't tell is unset there until decision #635), a step each: branch-heavy 33 steps, 5,234 stepped, 289.7 MB (32, 4,767, 266.1 MB with that turn end
        // switched off); Beacon of Hope and Juggernaut 28 steps, 356 stepped, 15.6 MB (27, 331, 15.2 MB switched off); copies unchanged.
        // branch-heavy hand's bytes 335 MB from 330 (2026-11-25, decision #325): measured 329,649,016 bytes before the round's changes and 329,656,520 to
        // 329,662,256 after (alone; 330,005,984 once in the whole suite): the limit sat 0.1% above what it measured, so the suite's run-to-run noise crossed
        // it; the change itself (a creature joining runs its listeners, a power's received pass) adds about 10 KB.
        // branch-heavy hand's time 150 ms from 60 (2026-11-26): it measures about 31 ms, but failed its 60 ms once while two test suites ran at
        // once on the machine; its copies, steps and bytes are what hold it (decision #31).
        // branch-heavy hand's bytes 300 MB from 335 (2026-11-26, decision #375): hot paths make no closure, enumerator, merge table or box they don't
        // use (a read model's step, a hook no one listens to, Enemy(id), a chain left with one branch, a props flag); 334,510,344 bytes to 237,300,344.
        // Four Defects 875.3 MB to 743.6, Beacon of Hope and Juggernaut 16.79 to 14.33, typical 556 KB to 417; copies, steps and branches stepped unchanged.
        // Copies and bytes lowered, four Defects' time 2,000 ms from 3,000 (2026-12-02, decision #498): a roll's last target is its branch itself, not a
        // copy (HitRandom, RandomTarget: a copy fewer per roll, and no parent thrown away old), and a teammate shared between branches keeps its key. Measured
        // (copies, stepped, steps, bytes): branch-heavy 2,874 to 1,913 copies, 237.3 MB to 207.2; four Defects 70,192 to 52,643 copies, 858.7 MB to 667.2,
        // about 834 ms to 562 alone (Release, as the game runs it: 250 to 280 ms to 138) and 1,550 to 1,660 to 1,170 to 1,300 in the whole suite; Beacon of
        // Hope and Juggernaut 1,208 to 604 copies, 15.6 MB to 11.9; typical 6 to 3, 0.41 MB to 0.37; a pick on a Dazed board 54 to 30, 0.24 MB to 0.18
        // (48 with the orders of picking apart). Stepped and steps unchanged. Copies' limits about 25% over, bytes' about 50%.
        // Bytes lowered (2026-12-03, decision #516): a read model's hook its code doesn't answer makes nothing inside a hit. Branch-heavy 209.9 MB to 179.8,
        // Beacon of Hope and Juggernaut 11.99 MB to 11.64; copies, stepped and steps unchanged. Limits about 50% over.
        // Bytes lowered again (2026-12-03, decision #517: the engine's hit path makes only what it uses): branch-heavy 179.8 MB to 148.1, four Defects
        // 673.0 to 598.0, Beacon of Hope and Juggernaut 11.64 to 10.89, typical 381,096 bytes to 326,504, a pick on a Dazed board 191,920 to 168,464.
        // Bytes lowered (2026-12-03, decision #527: the card play in progress one object, none outside a play, shared until a copy changes it): branch-heavy
        // 148.1 MB to 143.2, four Defects 598.0 to 574.9, Beacon of Hope and Juggernaut 11.07 to 10.86, typical 327,016 bytes to 322,952, a pick on a Dazed
        // board 169,600 to 167,576; copies, stepped and steps unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-03, decision #528: an orb's or Juggernaut's random hit makes no closure or delegate): branch-heavy 143.2 MB to 138.7,
        // four Defects 574.9 to 560.8, Beacon of Hope and Juggernaut 10.86 to 10.50, typical 322,952 bytes to 314,792, a pick on a Dazed board 167,576 to
        // 163,224; copies, stepped and steps unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-04, decision #541: a hook makes no closure for each listener): branch-heavy 138.7 MB to 134.3, Beacon of Hope and
        // Juggernaut 10.50 to 10.34, a pick on a Dazed board 163,112 bytes to 162,824; four Defects and typical unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-04, decision #542: a step's merge table taken only for a second branch and kept for the next step, a list a step returns
        // merged as it stands): branch-heavy 134.3 MB to 126.2, four Defects 560.9 to 548.9, Beacon of Hope and Juggernaut 10.34 to 10.25, typical 315,432
        // bytes to 288,832, a pick on a Dazed board 162,824 to 154,208; copies, stepped and steps unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-04, decision #543: no closure for a hook's step, a player's turn-end steps or the run's phases; a listener that can't act
        // as the enemies' side's turn ends passed over): branch-heavy 126.2 MB to 121.9, Beacon of Hope and Juggernaut 10.25 to 10.20, typical 288,832 bytes
        // to 277,048, a pick on a Dazed board 154,208 to 152,752; four Defects unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-04, decision #544: a run's results worked out with loops): typical 277,048 bytes to 252,112, a pick on a Dazed board
        // 152,752 to 149,184, Beacon of Hope and Juggernaut 10.20 MB to 10.17; branch-heavy and four Defects unchanged. Limits about 50% over.
        // Bytes lowered (2026-12-04, decision #546: copies of a state inside a run share their enemies, each copied only as a state changes it): four Defects
        // 548.9 MB to 394.2, branch-heavy 121.9 to 108.1, the projection 247,944 bytes to 200,992; Beacon of Hope and Juggernaut (10.17 MB), typical
        // (253,200 bytes) and a pick on a Dazed board (150,600) within their noise; copies, stepped and steps unchanged. Limits about 50% over.
        // Decision #547 (each enemy's key kept on it until it changes, 8 bytes an enemy): four Defects 394.2 MB to 397.3 and 530 ms to 414, branch-heavy
        // 108.1 MB to 109.0 and 30 ms to 25; the others within 0.6%. Limits unchanged (still about 49% over).
        // Bytes lowered (2026-12-04, decision #548: a play log's entry logged once for a branch's two logs, two logs merged in one array): Beacon of Hope
        // and Juggernaut 10.18 MB to 8.35, the projection 201,896 bytes to 191,352, a pick on a Dazed board 151,176 to 148,744, branch-heavy 109.0 MB to
        // 108.5; four Defects and typical unchanged. Limits about 50% over.
        // Stepped and steps lowered (2026-12-06, decision #635): Orichalcum's BeforeSideTurnEnd waits on its own field, unset as the enemies' turn ends, so
        // that hook is no step there: branch-heavy 5,235 stepped to 4,768 and 33 steps to 32 (110.47 MB to 109.42), Beacon of Hope and Juggernaut 381 to
        // 356 and 29 to 28; copies unchanged, the others unchanged. Limits unchanged.
        // Bytes lowered (2026-12-11, decision #767: the board's own facts one object every copy shares until one changes it): four Defects 440.2 MB to
        // 425.5, branch-heavy 116.0 to 112.9, Beacon of Hope and Juggernaut 10.06 to 9.95, typical 271,600 bytes to 267,792, a pick on a Dazed board 170,200
        // to 168,072, Phrog Parasite's Wrigglers 509,224 to 499,424; copies, stepped and steps unchanged. Each byte limit lowered by its measured share.
        // Bytes lowered (2026-12-11, decision #770: an attack's AttackInfo made once for the attack, not for each listener told of it): four Defects
        // 425,517,992 to 425,511,544, branch-heavy 112,903,952 to 112,903,232, typical 267,792 to 267,408, Phrog Parasite's Wrigglers 499,424 to 499,400;
        // the others unchanged (few attack listeners on these boards). Each byte limit lowered by its measured share.
        // Decision #773 (an enemy's attack's AttackInfo kept with the place its move stops at, not made again for each hit it goes on from): no board's
        // bytes moved past its run-to-run noise (four Defects 425,514,624 to 425,521,960 before, 425,515,960 to 425,518,416 after; the others the same),
        // as these boards seldom stop an enemy's attack after a hit. Limits unchanged: there's no measured share to take off.
        new object[] { "branch-heavy hand", 2_400, 6_000, 34, 157_999_000L },               // 1,913, 4,768, 32, 109.4 MB, 25 ms (was cut off at 128 branches: 926 copies)
        // four Defects' bytes: 1,170 MB from 1,140 (2026-11-24, decision #195): each SimPlayer and SimEnemy holds its models' fields (a reference more
        // in each copy), 1,144.6 MB measured, 1.3% more.
        // Bytes measured 2026-11-24 (decision #216: the branch key made by reference, nothing sorted that has no order to choose): branch-heavy
        // 264.3 MB to 204.4, four Defects 1,167.7 to 652.1, Beacon of Hope and Juggernaut 22.80 to 13.56, typical 552 KB to 436; copies and steps unchanged.
        // four Defects' time 3,000 ms from 1,500 (2026-12-02): it measures about 840 ms alone and 1,550 to 1,660 ms in the whole suite (dev's tip the same,
        // its copies, steps and bytes unchanged: 70,192, 35,905, 48, 858.7 MB), so the suite's run failed it about every other time; its work counts are
        // what hold it (decision #31). Its time has grown from the 294 ms below with no change in copies or branches stepped: worth a profile.
        new object[] { "four Defects", 66_000, 45_000, 55, 571_990_000L },            // 52,643, 35,905, 48, 393.1 MB, 408 ms (six orbs each; ten: 460,000 copies, 2 s)
        // Beacon of Hope and Juggernaut's bytes 25.7 MB from 12.6 (2026-12-04, decision #559): both read from their code, each block gain runs every
        // listener's AfterBlockGained (a read model's run, its arguments and steps) and Juggernaut's hit goes through the damage pipeline (its terms, the
        // hit's hooks) where the engine's rule dealt a fixed amount; Beacon's share is a block gain of its own that runs them again. 8.35 MB to 17.12,
        // 8 ms to 22; copies, stepped and steps unchanged. A proc's random hit without a closure (ProcHitRandom) took 18.94 MB to 17.12. Limit about 50% over.
        // Its time 120 ms from 60, about five times what it takes alone (the check's suite run went past 60 once).
        // Bytes 14.1 MB from 25.7 and time 90 ms from 120 (2026-12-04, decision #561): a block gain no one listens to tells no hook, a hook's facts go to
        // its listeners without a closure, a chain's merge keys its first branches in place, a listener that leaves its branch as it found it is passed
        // over without a merge, a proc's single block or hit makes no list of its terms. 17.12 MB to 9.39, 22 ms to 18 alone (30.7 to 17.7 in one run
        // side by side); branch keys worked out 5,919 to 3,925 a simulation (2,490 before decision #559); copies, stepped and steps unchanged. Branch-heavy
        // 108.5 MB to 105.6, four Defects 397.3 to 393.1, typical 255,648 bytes to 252,384. Bytes about 50% over, time about five times.
        // Its steps 32 from 29 (2026-12-24, decision #934): the enemies' block goes after the hook that starts their turn, a step of its own where something
        // listens there (Beacon of Hope's player on this board): 30 steps, 406 stepped, 10.21 MB; the other boards' steps unchanged, copies unchanged.
        new object[] { "Beacon of Hope and Juggernaut", 760, 420, 32, 13_950_000L },          // 604, 406, 30, 9.61 MB, 18 ms (two players, two enemies)
        // A teammate's Stampede twice from eight kinds of Attack they could hold, at three enemies (decision #892): 600 copies, 12,317 stepped, 8,429 steps (each
        // pick's play is a run of its own steps, 24 options at the first pick and 24 for each of its branches at the second), 128.9 MB for its 16
        // simulations, 11 ms each on the Release build. Copies' and stepped limits about 25% over, bytes 50%.
        new object[] { "a teammate's Stampede from a hand not known", 750, 15_400, 10_500, 193_000_000L },
        new object[] { "typical fight", 4, 48, 27, 373_400L },                              // 3, 34, 21, 0.25 MB, 0.1 ms
        // A pick on a Dazed board (2026-11-28, decision #443): 60 copies, 169 stepped, 46 steps, 0.25 MB, 0.4 ms, with the orders of picking the same two
        // cards one way (16 branches at the end); 90, 244, 46, 0.29 MB and 28 branches with each order its own. The copies' and stepped limits sit under those.
        // Since decision #498: 30 copies, 154 stepped, 0.18 MB; 48 copies and 244 stepped with each order its own. Since decision #517: 0.17 MB (169,600 bytes; 167,576 since decision #527; 163,224 since #528; 162,824 since #541; 154,208 since #542; 152,752 since #543; 149,184 since #544; 150,600 since #546; 148,744 since #548).
        new object[] { "a pick on a Dazed board", 38, 211, 58, 221_000L },
        // Phrog Parasite's Wrigglers (2026-12-05, decision #580): the dev stream's board, 1,919 copies, 6,616 stepped, 23 steps, 2,400 held, 5.11 MB for
        // its two simulations and 29 ms each with every order of the four Wrigglers' starting HPs a branch (Release: 13.1 ms and 2.49 MB a simulation);
        // with the orders of the same HPs one, 124, 291, 23, 100 held, 503,328 bytes, 8 ms (Release 1.30 ms, 0.25 MB). Copies' and stepped limits about
        // 25% over, bytes 50%, time about five times.
        new object[] { "Phrog Parasite's Wrigglers", 155, 365, 29, 740_960L },
    };

    internal static (SimState State, List<SimPlay?> Plays) Build(string name) => name switch
    {
        "branch-heavy hand" => BranchHeavyHand(),
        "four Defects" => FourDefects(),
        "Beacon of Hope and Juggernaut" => BeaconAndJuggernaut(),
        "a teammate's Stampede from a hand not known" => TeammatesUnseenStampede(kinds: 8, picks: 2),
        "typical fight" => TypicalFight(),
        "a pick on a Dazed board" => PickOnADazedBoard(),
        "Phrog Parasite's Wrigglers" => PhrogParasitesWrigglers(),
        _ => throw new ArgumentException(name),
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void EachScenarioStaysInsideItsWork(string name, int maxCopies, int maxStepped, int maxSteps, long maxBytes)
    {
        var (state, plays) = Build(name);
        var cost = Measure(state, plays);
        _out.WriteLine($"{name}: copies {cost.Copies}, stepped {cost.Stepped}, steps {cost.Steps}, most copies in a step {cost.MaxStepCopies}, most held {cost.PeakHeld}, {cost.Bytes} bytes for {plays.Count} simulations, {cost.Ms:0.00} ms each");
        Assert.True(cost.Copies <= maxCopies, $"{name}: {cost.Copies} state copies (limit {maxCopies})");
        Assert.True(cost.Stepped <= maxStepped, $"{name}: {cost.Stepped} branches stepped (limit {maxStepped})");
        Assert.True(cost.Steps <= maxSteps, $"{name}: {cost.Steps} steps (limit {maxSteps})");
        Assert.True(cost.Bytes <= maxBytes, $"{name}: {cost.Bytes} bytes allocated (limit {maxBytes})");
    }

    /// <summary>
    /// The Intent Forecast's projection of a big board (decision #304: SimEngine.Project, on a worker as a SimJob): four enemies, three forecast
    /// turns, two random picks on the last, three Lightning orbs and Juggernaut (ProjectionTests.BigBoard). Measured (2026-11-25): see the limits.
    /// </summary>
    [Fact]
    public void TheProjectionOfABigBoardStaysInsideItsWork()
    {
        var (state, turns) = ProjectionTests.BigBoard();
        SimEngine.Project(state, turns); // warm up
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        var projection = SimEngine.Project(state, turns);
        stopwatch.Stop();
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        var milliseconds = stopwatch.Elapsed.TotalMilliseconds; // logged, never a limit (decision #708)
        _out.WriteLine($"projection of a big board: copies {projection.Copies}, stepped {projection.Stepped}, steps {projection.Steps}, most held {projection.PeakHeld}, {bytes} bytes, {milliseconds:0.00} ms");
        Assert.Null(projection.CapHit);
        Assert.True(projection.Copies <= ProjectionLimits.Copies, $"{projection.Copies} state copies (limit {ProjectionLimits.Copies})");
        Assert.True(projection.Stepped <= ProjectionLimits.Stepped, $"{projection.Stepped} branches stepped (limit {ProjectionLimits.Stepped})");
        Assert.True(projection.Steps <= ProjectionLimits.Steps, $"{projection.Steps} steps (limit {ProjectionLimits.Steps})");
        Assert.True(projection.PeakHeld <= ProjectionLimits.Held, $"{projection.PeakHeld} states held (limit {ProjectionLimits.Held})");
        Assert.True(bytes <= ProjectionLimits.Bytes, $"{bytes} bytes allocated (limit {ProjectionLimits.Bytes})");
    }

    /// <summary>
    /// The scenarios' counted work is their own (decision #705): a scenario measured while another thread searches a heavy board beside it (the
    /// suite's other tests, the game's other searches: the shared count of states held, the shared caches, the garbage collector) copies, steps
    /// and allocates on its own thread exactly what it does alone.
    /// </summary>
    [Fact]
    public async Task AScenariosCountedWorkIsTheSameWithASearchBesideIt()
    {
        var (state, plays) = Build("a pick on a Dazed board");
        var alone = Measure(state, plays);
        var (heavy, heavyPlays) = Build("four Defects");
        using var stop = new CancellationTokenSource();
        var beside = Task.Run(() => { while (!stop.IsCancellationRequested) foreach (var play in heavyPlays) SimEngine.Run(heavy, play); });
        try
        {
            while (SimWork.HeldEverywhere == 0 && !beside.IsCompleted) Thread.Yield(); // the other search is under way
            var withOther = Measure(state, plays);
            Assert.Equal(alone with { Ms = 0 }, withOther with { Ms = 0 });
        }
        finally
        {
            stop.Cancel();
            await beside;
        }
    }

    /// <summary>
    /// The class runs with nothing beside it (decision #705): a scenario timed beside the suite's other tests (four Defects' 400 MB, a branch-heavy
    /// hand's 110 MB) took their garbage collections' pauses and their threads' cores into its time (a pick on a Dazed board: 10.3 ms a simulation
    /// where it takes 0.3, past what was its 10 ms limit, in one of four suites run side by side).
    /// </summary>
    [Fact]
    public void TheScenariosRunWithNoOtherTestBesideThem()
    {
        static string NameOf(Type type, Type attribute) =>
            (string)type.CustomAttributes.Single(data => data.AttributeType == attribute).ConstructorArguments[0].Value!;
        var definition = typeof(SimPerformanceCollection).GetCustomAttributes(typeof(CollectionDefinitionAttribute), inherit: false).Cast<CollectionDefinitionAttribute>().Single();
        Assert.True(definition.DisableParallelization);
        Assert.Equal(NameOf(typeof(SimPerformanceCollection), typeof(CollectionDefinitionAttribute)), NameOf(typeof(SimPerformanceTests), typeof(CollectionAttribute)));
    }

    /// <summary>
    /// The projection scenario's limits: measured plus about 25% (bytes 50%), as the scenarios above; no time limit (decision #708: one timed run of
    /// about 1 ms is at the machine's mercy, and a 15 ms limit failed once at 15.18 ms, 2026-11-25): the work counts are what hold it. Measured 2026-11-25 (decision #308: it follows only what the forecast shows, so the orbs' and Juggernaut's random targets, which change
    /// only HP and block, are one branch, and each phase ends on what every outcome shares): 89 copies, 101 stepped, 84 steps, 12 states held at most
    /// (the last turn's six pick branches and the step making them), 0.44 MB, about 1.3 ms in a debug test run. Before (decision #305): 24,225 copies,
    /// 41,427 stepped, 68 steps, 11,628 held, 161.5 MB, about 680 ms. Bytes 450,000 from 670,000 (2026-12-03, decision #516: a read model's hook its code
    /// doesn't answer makes nothing inside a hit): 331,032 bytes to 299,736, 69 copies. Bytes 420,000 (decision #517, the hit path): 279,456.
    /// Bytes 412,000 (decision #527, the card play in progress one object): 280,936 to 274,776. Bytes 408,000 (decision #528, orb hits): 272,216.
    /// Bytes 395,000 (decision #541, no closure for each listener of a hook): 263,152. Bytes 383,000 (decision #542, a step's scratch): 255,216.
    /// Bytes 372,000 (decision #543, no closure for a hook's step or the run's phases): 247,944. Bytes 302,000 (decision #546, enemies shared by
    /// copies until one changes them): 200,992. Bytes 287,000 (decision #548, the play logs): 191,352. Raised 2026-12-04 (decision #571: the enemies'
    /// HP is followed through the enemy turn ending yours now, so this turn's end's random Lightning and Juggernaut hits, which leave the four enemies'
    /// HP apart, are branches there until the phase ends on what they share): 162 copies, 311 stepped, 88 steps, 70 held, 376,848 bytes, 2.5 ms.
    /// Bytes 553,000 (decision #767, the board's own facts one shared object): 417,440 to 408,552.
    /// </summary>
    private static class ProjectionLimits
    {
        public const int Copies = 200, Stepped = 390, Steps = 110, Held = 88;
        public const long Bytes = 553_000L;
    }

    // ------------------------------------------------------------------ the bound

    /// <summary>
    /// The bound, for any fight (decision #107): every one finishes, holding well under the memory cap's share for one search
    /// (SimWork.MinCapped), so the cap is for the rare board past all of these, not for any of them. Fights from one enemy to
    /// five, one player to four, no orbs to six, Beacon of Hope and Juggernaut on one player or none; random hits, Shatter,
    /// channelling.
    /// </summary>
    [Fact]
    public void EveryFightFinishesInsideTheCap()
    {
        var worstHeld = 0;
        var worstCopies = 0;
        var runs = 0;
        foreach (var enemies in new[] { 1, 2, 3, 5 })
        foreach (var players in new[] { 1, 2, 4 })
        foreach (var orbs in new[] { 0, 3, 6 })
        foreach (var beacon in new[] { false, true })
        {
            // Beacon of Hope with Juggernaut on two or more players runs a chain inside every step on every branch (decision #107's
            // follow-up): seconds a simulation, up to the work cap. Checked on its own (SimStepBudgetTests), not here.
            if (beacon && players > 1) continue;
            // Six orbs on four players or on five enemies, or any orbs on four players against five enemies: tens of thousands of
            // distinct states (five enemies, four players with three orbs each and Shatter: 124,740 held, near the memory cap),
            // seconds each. Measured by hand, too slow for every push.
            if ((players == 4 && orbs == 6) || (enemies == 5 && orbs == 6) || (enemies == 5 && players == 4 && orbs > 0)) continue;
            var state = new SimState();
            for (var i = 0; i < enemies; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 200, Hits = new() { 7, 7 } });
            SimPlayer Setup(SimPlayer player)
            {
                player.OrbCapacity = Math.Max(orbs, 1);
                player.Orbs = Enumerable.Range(0, orbs).Select(index => index % 3 == 2 ? Frost() : Lightning()).ToList();
                player.Plating = 4;
                if (beacon)
                {
                    player.Juggernaut = 3;
                    player.WithBeaconOfHope();
                }
                return player;
            }
            Setup(state.You);
            for (var teammate = 1; teammate < players; teammate++) state.Teammates.Add(Setup(new SimPlayer { Hp = 80, HandCount = -1 }));
            var plays = new SimPlay?[]
            {
                null,
                Shatter(),
                new() { HitTarget = SimPlay.Target.Random, Hits = 5, HitDamage = Enumerable.Range(0, enemies).ToDictionary(enemyId => enemyId, _ => 4) },
                new() { BlockAmount = 6, BlockGains = 2, OrbOps = { new OrbOp { Operation = OrbOp.Kind.Channel, Orb = Lightning() } } },
            };
            foreach (var play in plays)
            {
                var outcome = SimEngine.Run(state, play);
                runs++;
                var what = $"{enemies} enemies, {players} players, {orbs} orbs, beacon {beacon}, play {play?.Name ?? (play == null ? "none" : "?")}";
                Assert.False(outcome.Truncated, what);
                Assert.True(outcome.PeakHeld <= MaxHeldInAnyFight, $"{what}: held {outcome.PeakHeld} states (limit {MaxHeldInAnyFight})");
                if (outcome.PeakHeld > worstHeld) _out.WriteLine($"{what}: held {outcome.PeakHeld}, {outcome.Copies} copies");
                worstHeld = Math.Max(worstHeld, outcome.PeakHeld);
                worstCopies = Math.Max(worstCopies, outcome.Copies);
            }
        }
        _out.WriteLine($"{runs} fights: most states held {worstHeld}, most copies {worstCopies}");
    }

    /// <summary>The most states any fight above holds at once: measured, plus about 25%; far under SimWork.MinCapped.</summary>
    private const int MaxHeldInAnyFight = 22_000; // 17,640 (2026-11-19)

    // ------------------------------------------------------------------ the caps hold (decision #676)

    /// <summary>A search a cap stopped in a dev review (Cases/Caps): the report's start state and the card's play as the board built it.</summary>
    internal static (SimState State, SimPlay Play) CapCase(string file)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", "Caps", file)));
        var state = SimState.FromJson(doc.RootElement.GetProperty("state").GetRawText());
        var play = System.Text.Json.JsonSerializer.Deserialize<SimPlay>(doc.RootElement.GetProperty("play").GetRawText(), SimJson.Options)!;
        play.AutoPlay = false; // played from your hand
        return (state, play);
    }

    /// <summary>
    /// The Fool's report (2026-12-08, 20261209-041043-eaebcb): its second auto-play played a card that auto-plays ten cards off the draw pile (The
    /// Devil's script), a chain inside one branch's step that made 190,614 states and 2.3 million copies before the step was over and the memory cap
    /// was asked: past the cap by a quarter, 14.9 s. The chain and the auto-played card's own branch set ask the cap as they go now (SimWork.Room):
    /// held to a cap of its own here, it stops there, a few dozen states past it at most (one branch's results), long before the chain's end.
    /// Measured: with the game's caps, stopped at 150,002 states, 1,545,502 copies, 1,478 steps, about 10 s in a Debug test run (was 190,614 held,
    /// 2,302,029 copies, 14 to 17 s). Decision #684: the cards it auto-played (from a pile the board hadn't built plays for: The Devil was drawn into
    /// the hand during the play) are one unknown branch, the pile not followed after it, where each was a branch of its own that differed from the
    /// others only in the pile: the search finishes. Measured: 2,105 steps, 401 copies, 776 states held at most (Release, 145 ms; was 5.6 s at the
    /// memory cap); its limits about 25% over.
    /// </summary>
    [Fact]
    public void TheFoolsAutoPlayOfCardsNotBuiltFinishes()
    {
        var (state, play) = CapCase("the-fool-memory-cap.json");
        var stopwatch = Stopwatch.StartNew();
        var outcome = SimEngine.Run(state, SimScript.Of(play), new SimWork());
        _out.WriteLine($"The Fool: {outcome.CapHit ?? "finished"}, steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}, {stopwatch.Elapsed.TotalMilliseconds:0} ms");
        Assert.False(outcome.Truncated);
        Assert.InRange(outcome.Steps, 1, 2_650);
        Assert.InRange(outcome.Copies, 1, 500);
        Assert.InRange(outcome.PeakHeld, 1, 970);
    }

    /// <summary>
    /// The memory cap asked inside a chain as it goes (decision #676), on The Devil's report's search (its auto-play's states all made inside one
    /// branch's step): held to a cap of its own, it stops there, a few dozen states past it at most (one branch's results), long before the chain's end.
    /// </summary>
    [Fact]
    public void AChainsStatesStopAtTheMemoryCapAsTheyGo()
    {
        var (state, play) = CapCase("the-devil-work-cap.json");
        var work = new SimWork { OwnCap = 20_000 };
        var outcome = SimEngine.Run(state, SimScript.Of(play), work);
        _out.WriteLine($"The Devil at a 20,000 cap: {outcome.CapHit}, steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}");
        Assert.True(outcome.Truncated);
        Assert.Equal("the memory cap", outcome.CapHit);
        Assert.InRange(outcome.PeakHeld, 20_001, 20_100);
        Assert.True(outcome.Copies <= 150_000, $"{outcome.Copies} copies before it stopped");
    }

    /// <summary>
    /// The Devil's report (2026-12-08, 20261209-041325-c005b2): ten cards auto-played off an unordered draw pile, each order a card's play inside
    /// another's, two states held by the search's own steps and three steps a copy: 9,020,660 steps and 117.5 s before the copies' cap (3,000,000)
    /// stopped it. Steps count toward the work cap now (SimWork.StepCap): it stops at its cap's step. Measured: with the game's caps, stopped at
    /// 1,000,001 steps, 337,873 copies, about 16 s in a Debug test run beside The Fool's (about 11 s alone); held to 20,000 steps here.
    /// </summary>
    [Fact]
    public void TheDevilsAutoPlaysStopAtTheWorkCapsSteps()
    {
        var (state, play) = CapCase("the-devil-work-cap.json");
        var work = new SimWork { StepCap = 20_000 };
        var stopwatch = Stopwatch.StartNew();
        var outcome = SimEngine.Run(state, SimScript.Of(play), work);
        _out.WriteLine($"The Devil: {outcome.CapHit}, steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}, {stopwatch.Elapsed.TotalMilliseconds:0} ms");
        Assert.True(outcome.Truncated);
        Assert.Equal("the work cap", outcome.CapHit);
        Assert.Equal(20_001, outcome.Steps);
    }

    /// <summary>
    /// The same play as the play check makes it again, held to the cards the game auto-played (decision #738; decision #879): seven of its draw pile's cards
    /// in turn (your hand's seven other cards exhausted, as many played off the top; its three unplayable cards not among them), each auto-play following
    /// only the card the game played next. Where the
    /// shown search stops at the work cap, the held one finishes with nothing unknown, so the play is checked. Measured: 4,475 steps, 1,161 copies, 186
    /// states held at most, 11 branches (rolls inside the cards' own plays); its limits about 25% over.
    /// </summary>
    [Fact]
    public void TheDevilsPlayHeldToTheCardsTheGamePlayedFinishes()
    {
        var (state, play) = CapCase("the-devil-work-cap.json");
        var made = new[] { "StrikeFool", "KiWhip", "WahBlast", "ChoBarbs", "KiRest", "RainShot", "Jest" }.Select(name =>
        {
            var card = state.You.Draw!.Rest.First(group => group.Card.Key.StartsWith(name + "+", StringComparison.Ordinal)).Card;
            var aimed = card.FromPile!.Plays.FirstOrDefault(cardPlay => cardPlay.TargetId >= 0);
            return new SimMadeAutoPlay(HandId: 0, new[] { card.Key }, aimed?.TargetId ?? Who.None);
        }).ToList();
        var outcome = SimEngine.Run(state.WithMadeAutoPlays(made), SimScript.Of(play), new SimWork());
        _out.WriteLine($"The Devil held: {outcome.CapHit ?? "finished"}, steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}, branches {outcome.Branches.Count}");
        Assert.False(outcome.Truncated);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.InRange(outcome.Steps, 1, 5_600);
        Assert.InRange(outcome.Copies, 1, 1_450);
        Assert.InRange(outcome.PeakHeld, 1, 235);
    }

    /// <summary>
    /// Wah Touch with Lost Lute 2 (issue 438's slowest search was a Wah Touch, 9 s to the work cap with 120,487 states held): the first Wah plays two cards
    /// off the top of a pile of 17, the first Cho and Ki among them two more each, one of them Wah Ki (your pick from the discard pile). It stops at the work
    /// cap, as The Devil's does, and in 2.2.2 nearly all of its time went to leaving out ways of picking that end the same: every way listed again after each
    /// one left out, 74 s with the game's caps. One walk now (decision #902: EqualPicks), about 4 s, the same 178,969 copies and 85,829 states held. Held to
    /// 200,000 steps here: 33,752 copies; its bytes tell the walk (273.8 MB) from a list made again for each way left out (395.9 MB, and 400.8 looked up by how
    /// they end: decision #892). Limits about 25% over.
    /// </summary>
    [Fact]
    public void LostLutesPicksAreMergedInOneWalk()
    {
        var (state, play) = CapCase("lost-lute-work-cap.json");
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        var outcome = SimEngine.Run(state, SimScript.Of(play), new SimWork { StepCap = 200_000 });
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        _out.WriteLine($"Lost Lute: {outcome.CapHit}, steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}, {bytes:N0} bytes, {stopwatch.Elapsed.TotalMilliseconds:0} ms");
        Assert.Equal("the work cap", outcome.CapHit);
        Assert.InRange(outcome.Copies, 1, 42_000);
        Assert.InRange(bytes, 1, 342_000_000);
    }
}

/// <summary>SimPerformanceTests' collection: run after the suite's other tests, with none of them beside it (decision #705).</summary>
[CollectionDefinition(nameof(SimPerformanceTests), DisableParallelization = true)]
public sealed class SimPerformanceCollection;
