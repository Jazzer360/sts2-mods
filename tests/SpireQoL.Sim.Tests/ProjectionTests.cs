using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The Intent Forecast's later turns, projected (decisions #304, #308: SimEngine.Project): the board through this turn's end with no plays, the enemy
/// turn and the enemies' turn end, then each forecast turn (your next turn's start and end with no plays, the enemies' turn start, each enemy's
/// forecast move, their turn's end), each move's hits on you as they land and as its intent reads when your turn starts. What's predictable counts
/// (Ritual's Strength, Weak wearing off, a move's own buff before its hits); it follows only what the forecast shows, never anyone's HP or death, so a
/// random hit on an enemy doesn't split it; where a roll changes what it follows only what's certain counts, and what the simulator can't follow
/// leaves the number unknown.
/// </summary>
public class ProjectionTests
{
    private static SimEnemy Attacker(int id, int hp, int hit) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    /// <summary>An attack move of <paramref name="hits"/> hits of <paramref name="damage"/>, with its code's steps (its attacks, in order).</summary>
    private static ProjectedMove Attack(string id, int damage, int hits = 1) => new(id)
    {
        Intent = Enumerable.Repeat(new IntentHit(Base: damage), hits).ToList(),
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: hits) },
        OnlyAttacks = true,
    };

    private static ProjectedChoice Certain(int enemyId, ProjectedMove move) => new(enemyId, new[] { (move, 1.0) });

    private static IReadOnlyList<IReadOnlyList<ProjectedChoice>> Turns(params ProjectedChoice[][] turns) => turns;

    /// <summary>
    /// A big board for a projection: four enemies (one with Ritual, one Weak), three forecast turns, two random picks on the last (three moves and
    /// two), three Lightning orbs (a random enemy each, at each of your turns' ends) and Juggernaut on your block gains.
    /// </summary>
    internal static (SimState State, IReadOnlyList<IReadOnlyList<ProjectedChoice>> Turns) BigBoard()
    {
        var state = Fight(Attacker(id: 0, hp: 90, hit: 6), Attacker(id: 1, hp: 80, hit: 9), Attacker(id: 2, hp: 70, hit: 5), Attacker(id: 3, hp: 85, hit: 7));
        state.You.Hp = 400; // you live through all three turns
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Ritual, amount: 2);
        state.Enemies[2].Powers = PowerSet.Empty.With(PowerId.Weak, amount: 2);
        state.You.Orbs = Enumerable.Range(0, 3).Select(_ => new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 }).ToList();
        state.You.OrbCapacity = 3;
        state.You.Juggernaut = 3;
        state.You.Plating = 4;
        var shout = new ProjectedMove("SHOUT") { Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 0, 1, 2, 3 }, Debuff: false) } };
        var guard = new ProjectedMove("GUARD") { Actions = new SimAction[] { new MoveBlockAction(Amount: 10, To: new[] { 2 }) } };
        IReadOnlyList<ProjectedChoice> Certain4(int damage) => new[]
        {
            Certain(enemyId: 0, Attack("CLAW", damage: damage, hits: 2)), Certain(enemyId: 1, Attack("SLAM", damage: damage + 3)),
            Certain(enemyId: 2, Attack("JAB", damage: damage - 1, hits: 3)), Certain(enemyId: 3, Attack("BITE", damage: damage + 1)),
        };
        var last = new[]
        {
            Certain(enemyId: 0, Attack("CLAW", damage: 6, hits: 2)),
            new ProjectedChoice(EnemyId: 1, new[] { (shout, 0.4), (Attack("SLAM", damage: 9), 0.4), (guard, 0.2) }),
            new ProjectedChoice(EnemyId: 2, new[] { (Attack("JAB", damage: 5, hits: 3), 0.5), (guard, 0.5) }),
            Certain(enemyId: 3, Attack("BITE", damage: 7)),
        };
        return (state, new[] { Certain4(damage: 6), Certain4(damage: 6), last });
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(5, 9)] // Osty dies to the first hit: the second reaches you
    [InlineData(9, 9)]
    [InlineData(30, 7)] // he lives through both: Suck counts no hit on a pet
    public void OstyDiesInTheEnemyTurnEndingYoursNowAndTheHitsAfterReachYou(int osty, int bite)
    {
        // Decision #936: SuckPower.AfterAttack counts the hits whose unblocked damage reached a creature that isn't a pet. The first enemy's 15 takes Osty,
        // the second's 7 then reaches you: 2 Strength.
        var state = Fight(Attacker(id: 0, hp: 50, hit: 15), Attacker(id: 1, hp: 50, hit: 7));
        if (osty > 0) state.You.WithOsty(hp: osty);
        state.Enemies[1].Powers = PowerSet.Empty.With(PowerId.Suck, amount: 2);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("HEADBUTT", damage: 15)), Certain(enemyId: 1, Attack("BITE", damage: 7)) }));
        Assert.Equal(new[] { bite }, projection.Of(turn: 0, enemyId: 1, "BITE")!.AtYourTurnStart);
    }

    [Fact]
    public void ABigBoardProjectsEveryTurn()
    {
        // Every turn is projected; on the last, the second enemy's random pick (its Shout gives every enemy 2 Strength on one branch) changes the
        // fourth's hit, which acts after it: only what's certain counts, its intent as your turn starts (7), and it says so.
        var (state, turns) = BigBoard();
        var projection = SimEngine.Project(state, turns);
        Assert.True(projection.Turns.Count == 3, string.Join("; ", projection.Turns.SelectMany(row => row.Values.SelectMany(moves => moves.Values)).Select(hits => hits.Unknown).Where(why => why != null).Distinct()));
        Assert.Null(projection.CapHit);
        Assert.Equal(new[] { 7 }, projection.Of(turn: 2, enemyId: 3, move: "BITE")!.Lands);
        Assert.NotNull(projection.Of(turn: 2, enemyId: 3, move: "BITE")!.Uncertain);
        Assert.Equal(new[] { 8, 8 }, projection.Of(turn: 0, enemyId: 0, move: "CLAW")!.Lands); // Ritual's 2 Strength from this turn's end
        Assert.Equal(new[] { 10, 10 }, projection.Of(turn: 1, enemyId: 0, move: "CLAW")!.Lands);
        Assert.Equal(new[] { 3, 3, 3 }, projection.Of(turn: 0, enemyId: 2, move: "JAB")!.Lands); // Weak 2: this turn's attack and the next
        Assert.Equal(new[] { 5, 5, 5 }, projection.Of(turn: 1, enemyId: 2, move: "JAB")!.Lands);
    }

    [Fact]
    public void ACreatureWhoseHpWasRolledIsProjectedWithUndyingSigil()
    {
        // Decision #933: an egg hatched in the projection has an HP that's a roll, which Undying Sigil asks against its Doom. With none, or less than the
        // least it may hold, its bite is whole on every turn; past that least which it is isn't known, and its number says so where another's stays.
        foreach (var (doom, known) in new[] { (0, true), (18, true), (25, false) })
        {
            var egg = Attacker(id: 0, hp: 20, hit: 4);
            (egg.MaxHp, egg.HpRolled) = (20, true);
            egg.Powers = egg.Powers.With(PowerId.Doom, doom);
            var state = Fight(egg, Attacker(id: 1, hp: 60, hit: 7));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            var turn = new[] { Certain(enemyId: 0, Attack("NIBBLE", damage: 4)), Certain(enemyId: 1, Attack("SMASH", damage: 7)) };
            var projection = SimEngine.Project(state, Turns(turn, turn));
            var nibble = projection.Of(turn: 0, enemyId: 0, move: "NIBBLE")!;
            if (known)
            {
                Assert.Equal(new[] { 4 }, nibble.AtYourTurnStart);
                Assert.Equal(new[] { 4 }, nibble.Lands);
                Assert.Equal(new[] { 4 }, projection.Of(turn: 1, enemyId: 0, move: "NIBBLE")!.Lands);
            }
            else Assert.NotNull(nibble.Unknown);
            if (known) Assert.Equal(new[] { 7 }, projection.Of(turn: 1, enemyId: 1, move: "SMASH")!.Lands);
        }
    }

    private const string SteamEruptionDamage = "Monster.WaterfallGiant.SteamEruptionDamage";

    /// <summary>
    /// A Waterfall Giant brought back about to blow (a dev review): About to Blow stores its Steam Eruption as SteamEruptionDamage
    /// (WaterfallGiant.AboutToBlowMove), which its Explode's Death Blow intent is (() => SteamEruptionDamage): 0 until then.
    /// </summary>
    private static SimState AboutToBlow(int steam)
    {
        var giant = new SimEnemy { Id = 0, Name = "Waterfall Giant", Monster = "WaterfallGiant", Hp = 999999999 };
        giant.Powers = PowerSet.Empty.With(PowerId.SteamEruption, amount: steam);
        giant.Move = new SimAction[] { new MoveStoreAction(SteamEruptionDamage, Amount: 0, OwnPower: PowerId.SteamEruption) };
        return Fight(giant);
    }

    private static ProjectedMove Explode() => new("EXPLODE_MOVE")
    {
        Intent = new[] { new IntentHit(Base: 0) { BaseFrom = SteamEruptionDamage } },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    [Fact]
    public void AGiantAboutToBlowExplodesForItsSteamEruption()
    {
        // Decision #337: the move on screen stores the Steam Eruption it has then; the Explode after it reads it, where its intent read now says 0.
        var projection = SimEngine.Project(AboutToBlow(steam: 41), Turns(new[] { Certain(enemyId: 0, Explode()) }));
        var hits = projection.Of(turn: 0, enemyId: 0, move: "EXPLODE_MOVE")!;
        Assert.Null(hits.Unknown);
        Assert.Equal(new[] { 41 }, hits.AtYourTurnStart);
        Assert.Equal(new[] { 41 }, hits.Lands);
    }

    [Fact]
    public void AStoreThatAddsCountsEachTimeItsMoveIsMade()
    {
        // Pressure Gun's CurrentPressureGunDamage += 5 after its attack: each Pressure Gun hits 5 more than the last, from the value read now.
        const string pressure = "Monster.WaterfallGiant.CurrentPressureGunDamage";
        var gun = new ProjectedMove("PRESSURE_GUN_MOVE")
        {
            Intent = new[] { new IntentHit(Base: 17) { BaseFrom = pressure } },
            Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveStoreAction(pressure, Amount: 5, Adds: true, Now: 17) },
            OnlyAttacks = true,
        };
        var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 200, hit: 0)), Turns(new[] { Certain(enemyId: 0, gun) }, new[] { Certain(enemyId: 0, gun) }));
        Assert.Equal(new[] { 17 }, projection.Of(turn: 0, enemyId: 0, move: "PRESSURE_GUN_MOVE")!.Lands);
        Assert.Equal(new[] { 22 }, projection.Of(turn: 1, enemyId: 0, move: "PRESSURE_GUN_MOVE")!.Lands);
    }

    [Fact]
    public void AStoreToWhatAHitCountAddsGivesTheNextMoveMoreHits()
    {
        // Decision #418: Multi Claw's hits are BaseMultiClawCount + ExtraMultiClawCount, and its move adds 1 to ExtraMultiClawCount after its
        // attack; read with 3 hits and the property at 0, the next Multi Claw hits 4 times, the one after 5.
        const string extra = "Monster.TestSubject.ExtraMultiClawCount";
        var claw = new ProjectedMove("MULTI_CLAW_MOVE")
        {
            Intent = new[] { new IntentHit(Base: 8), new IntentHit(Base: 8), new IntentHit(Base: 8) },
            Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 3), new MoveStoreAction(extra, Amount: 1, Adds: true, Now: 0) },
            OnlyAttacks = true,
            HitsFrom = extra,
            HitsFieldAtRead = 0,
        };
        var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 200, hit: 0)), Turns(new[] { Certain(enemyId: 0, claw) }, new[] { Certain(enemyId: 0, claw) }));
        Assert.Equal(new[] { 8, 8, 8 }, projection.Of(turn: 0, enemyId: 0, move: "MULTI_CLAW_MOVE")!.Lands);
        Assert.Equal(new[] { 8, 8, 8, 8 }, projection.Of(turn: 1, enemyId: 0, move: "MULTI_CLAW_MOVE")!.Lands);
    }

    [Fact]
    public void AStoreItCantReadLeavesTheProjectionUnknown()
    {
        var state = AboutToBlow(steam: 41);
        state.Enemies[0].Move = new SimAction[] { new MoveStoreAction(SteamEruptionDamage, Amount: 0, Unknown: "a value not read") };
        var hits = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Explode()) })).Of(turn: 0, enemyId: 0, move: "EXPLODE_MOVE")!;
        Assert.NotNull(hits.Unknown);
    }

    [Fact]
    public void AStoreDoesNothingOutsideAProjection()
    {
        // Only a projection has a later turn whose hit reads it: the turn's own simulation leaves the enemy's fields as they were.
        var branch = Assert.Single(SimEngine.Run(AboutToBlow(steam: 41)).Branches);
        Assert.False(branch.Enemy(id: 0)!.Fields.Has(SteamEruptionDamage));
    }

    [Fact]
    public void RandomHitsOnTheEnemiesDontSplitTheProjection()
    {
        // The orbs' Lightning and Juggernaut hit a random enemy at each of your turns' ends: which one changes only HP and block. A projection follows
        // the enemies' HP only through the enemy turn ending yours now (decision #571), so this turn's end's targets are branches until that phase
        // ends on what they share (the four enemies' HP: 70 held at most); at the later turns' ends every target is one branch.
        var (state, turns) = BigBoard();
        var projection = SimEngine.Project(state, turns);
        Assert.True(projection.PeakHeld <= 75, $"{projection.PeakHeld} states held at once");
        Assert.True(projection.Copies < 200, $"{projection.Copies} state copies");
        var later = SimEngine.Project(state, turns);
        Assert.Equal(projection.Copies, later.Copies); // the same work every time
    }

    [Fact]
    public async Task AProjectionOnAWorkerIsTheSameAsOnTheSpot()
    {
        // SimJob.StartProjection (decision #107): the frame waits for it as for any search; its result is the projection made on the spot, whether it
        // finished before its background turn or after.
        var (state, turns) = BigBoard();
        var here = SimEngine.Project(state, turns);
        var job = SimJob.StartProjection(state, turns, "test", firstBudget: 1);
        await job.Ready.WaitAsync(TimeSpan.FromSeconds(60)); // up to a minute: it queues behind the other tests' searches; a hang still fails
        Assert.True(job.Finished);
        Assert.Null(job.Latest);
        Assert.Equal(Describe(here), Describe(job.Projected!));
    }

    [Fact]
    public async Task ACancelledProjectionHasNoResult()
    {
        var (state, turns) = BigBoard();
        var job = SimJob.StartProjection(state, turns, "test", firstBudget: 1);
        job.Cancel();
        await Task.WhenAny(job.Ready, Task.Delay(TimeSpan.FromMilliseconds(500)));
        Assert.True(job.Projected == null || job.Finished); // cancelled before it was over: nothing; over first: the whole projection
        Assert.False(job.Ready.IsFaulted);
    }

    private static string Describe(Projection projection) => string.Join("\n", projection.Turns.SelectMany((row, turn) => row.OrderBy(entry => entry.Key)
        .SelectMany(entry => entry.Value.OrderBy(move => move.Key, StringComparer.Ordinal).Select(move =>
            $"{turn} {entry.Key} {move.Key}: {(move.Value.Lands is { } lands ? string.Join(",", lands) : "?")} / {(move.Value.AtYourTurnStart is { } start ? string.Join(",", start) : "?")} {move.Value.Unknown}"))));

    [Fact]
    public void RitualsStrengthCountsInTheNextAttack()
    {
        // RitualPower.AfterSideTurnEnd: its owner taking part, the enemies as their turn ends: 3 Strength after this turn's attack, so the next 6 hits for 9,
        // the one after that for 12.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 6));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Ritual, amount: 3);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("CLAW", damage: 6)) }, new[] { Certain(enemyId: 0, Attack("CLAW", damage: 6)) }));
        Assert.Equal(new[] { 9 }, projection.Of(turn: 0, enemyId: 0, move: "CLAW")!.Lands);
        Assert.Equal(new[] { 9 }, projection.Of(turn: 0, enemyId: 0, move: "CLAW")!.AtYourTurnStart);
        Assert.Equal(new[] { 12 }, projection.Of(turn: 1, enemyId: 0, move: "CLAW")!.Lands);
    }

    [Fact]
    public void WeakWearsOffOnSchedule()
    {
        // WeakPower.AfterSideTurnEnd: side == CombatSide.Enemy. Weak 1 weakens this turn's attack, then goes: the next 10 hits for 10.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 10));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Weak, amount: 1);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("BITE", damage: 10)) }));
        Assert.Equal(new[] { 10 }, projection.Of(turn: 0, enemyId: 0, move: "BITE")!.Lands);
        // Vulnerable on you lasts its turns: 2 stacks make the next attack hit for 50% more, then 1 is left.
        state.Enemies[0].Powers = PowerSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 2);
        var vulnerable = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("BITE", damage: 10)) }, new[] { Certain(enemyId: 0, Attack("BITE", damage: 10)) }));
        Assert.Equal(new[] { 15 }, vulnerable.Of(turn: 0, enemyId: 0, move: "BITE")!.Lands);
        Assert.Equal(new[] { 10 }, vulnerable.Of(turn: 1, enemyId: 0, move: "BITE")!.Lands);
    }

    [Fact]
    public void AMoveThatBuffsItselfFirstCountsItsBuff()
    {
        // Its code gives it 2 Strength before its attack: its hit lands for 8; as your turn starts its intent reads 6 (what the game shows then).
        var state = Fight(Attacker(id: 0, hp: 60, hit: 5));
        var roar = new ProjectedMove("ROAR")
        {
            Intent = new List<IntentHit> { new(Base: 6) },
            Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 0 }, Debuff: false), new MoveAttackAction(FirstHit: 0, Hits: 1) },
        };
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, roar) }));
        Assert.Equal(new[] { 8 }, projection.Of(turn: 0, enemyId: 0, move: "ROAR")!.Lands);
        Assert.Equal(new[] { 6 }, projection.Of(turn: 0, enemyId: 0, move: "ROAR")!.AtYourTurnStart);
    }

    [Fact]
    public void AnAttackThatAddsItsOwnPowerReadsItAfterTheMoveBeforeIt()
    {
        // Decision #344: The Forgotten's Dread is 13 + its own Dexterity (DreadDamage), read now with none; its Miasma the turn before gives it 2
        // Dexterity (PowerCmd.Apply<DexterityPower> on itself), so the Dread after it hits for 15, and the Dread after another Miasma for 17.
        var forgotten = Attacker(id: 0, hp: 200, hit: 0);
        var miasma = new ProjectedMove("MIASMA") { Actions = new SimAction[] { new MovePowerAction(PowerId.Dexterity, Amount: 2, To: new[] { 0 }, Debuff: false) } };
        var dread = new ProjectedMove("DREAD")
        {
            Intent = new[] { new IntentHit(Base: 13) { BasePower = PowerId.Dexterity, BasePowerAtRead = 0 } },
            Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
            OnlyAttacks = true,
        };
        var projection = SimEngine.Project(Fight(forgotten), Turns(new[] { Certain(enemyId: 0, miasma) }, new[] { Certain(enemyId: 0, dread) },
            new[] { Certain(enemyId: 0, miasma) }, new[] { Certain(enemyId: 0, dread) }));
        Assert.Equal(new[] { 15 }, projection.Of(turn: 1, enemyId: 0, move: "DREAD")!.Lands);
        Assert.Equal(new[] { 17 }, projection.Of(turn: 3, enemyId: 0, move: "DREAD")!.Lands);
    }

    [Fact]
    public void AnotherEnemysRandomPickCountsOnlyWhatsCertain()
    {
        // The first enemy picks at random between giving the second 3 Strength and attacking; the second, acting after it, hits for 7 or 10: a roll
        // decides it, so only what's certain counts (its intent as your turn starts, 7), and it says why. The turn after, the Strength only one
        // outcome gave isn't counted either.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 4), Attacker(id: 1, hp: 60, hit: 7));
        var shout = new ProjectedMove("SHOUT") { Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 3, To: new[] { 1 }, Debuff: false) } };
        var pick = new ProjectedChoice(EnemyId: 0, new[] { (shout, 0.5), (Attack("JAB", damage: 4), 0.5) });
        var projection = SimEngine.Project(state, Turns(new[] { pick, Certain(enemyId: 1, Attack("CLUB", damage: 7)) }, new[] { Certain(enemyId: 1, Attack("CLUB", damage: 7)) }));
        var club = projection.Of(turn: 0, enemyId: 1, move: "CLUB")!;
        Assert.Equal(new[] { 7 }, club.Lands);
        Assert.Equal(new[] { 7 }, club.AtYourTurnStart);
        Assert.NotNull(club.Uncertain);
        Assert.Null(club.Unknown);
        Assert.Equal(new[] { 7 }, projection.Of(turn: 1, enemyId: 1, move: "CLUB")!.Lands);
        // Each of the first enemy's own moves is known on its own branch.
        Assert.Equal(new[] { 4 }, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Empty(projection.Of(turn: 0, enemyId: 0, move: "SHOUT")!.Lands!);
        Assert.Null(projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Uncertain);
    }

    [Fact]
    public void ARitualOnlySomeOutcomesGiveMakesTheLaterHitsCountOnlyWhatsCertain()
    {
        // Decision #604: the first enemy picks at random between giving the second Ritual 3 and attacking. Ritual changes the second's damage math
        // only as later turns end (its Strength), after the probe of its hits, which agree; only what's certain counts from here (the Ritual as it was:
        // none), and its later hits say why, where before they read as exact without it.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 4), Attacker(id: 1, hp: 60, hit: 7));
        var chant = new ProjectedMove("CHANT") { Actions = new SimAction[] { new MovePowerAction(PowerId.Ritual, Amount: 3, To: new[] { 1 }, Debuff: false) } };
        var pick = new ProjectedChoice(EnemyId: 0, new[] { (chant, 0.5), (Attack("JAB", damage: 4), 0.5) });
        IReadOnlyList<ProjectedChoice> Club() => new[] { Certain(enemyId: 1, Attack("CLUB", damage: 7)) };
        var projection = SimEngine.Project(state, Turns(new[] { Club()[0], pick }, Club().ToArray(), Club().ToArray()));
        foreach (var turn in new[] { 1, 2 })
        {
            var club = projection.Of(turn: turn, enemyId: 1, move: "CLUB")!;
            Assert.Null(club.Unknown);
            Assert.Equal(new[] { 7 }, club.Lands); // the Strength only one outcome gives isn't counted
            Assert.Contains("a roll changes what E1's hits count", club.Uncertain);
        }
        // A power only some outcomes give that nothing acts on (no model, nothing checks it) changes no later hit: the hits stay exact.
        var marked = new ProjectedMove("MARK") { Actions = new SimAction[] { new MovePowerAction(new PowerId("NothingChecksItPower"), Amount: 1, To: new[] { 1 }, Debuff: false) } };
        var plain = SimEngine.Project(state, Turns(new[] { Club()[0], new ProjectedChoice(EnemyId: 0, new[] { (marked, 0.5), (Attack("JAB", damage: 4), 0.5) }) }, Club().ToArray()));
        Assert.Null(plain.Of(turn: 1, enemyId: 1, move: "CLUB")!.Uncertain);
    }

    [Fact]
    public void ARitualOnlyTheLaterOutcomeGivesMakesTheLaterHitsCountOnlyWhatsCertainToo()
    {
        // Decision #604 with the attack the first outcome: the first branch is the one without Ritual, which only the other has.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 4), Attacker(id: 1, hp: 60, hit: 7));
        var chant = new ProjectedMove("CHANT") { Actions = new SimAction[] { new MovePowerAction(PowerId.Ritual, Amount: 3, To: new[] { 1 }, Debuff: false) } };
        var pick = new ProjectedChoice(EnemyId: 0, new[] { (Attack("JAB", damage: 4), 0.5), (chant, 0.5) });
        IReadOnlyList<ProjectedChoice> Club() => new[] { Certain(enemyId: 1, Attack("CLUB", damage: 7)) };
        var projection = SimEngine.Project(state, Turns(new[] { Club()[0], pick }, Club().ToArray()));
        var club = projection.Of(turn: 1, enemyId: 1, move: "CLUB")!;
        Assert.Equal(new[] { 7 }, club.Lands);
        Assert.Contains("a roll changes what E1's hits count", club.Uncertain);
    }

    [Fact]
    public void VulnerableOnlySomeOutcomesAddToMakesTheLaterHitsCountOnlyWhatsCertain()
    {
        // Decision #608: you're Vulnerable already, and the first enemy picks at random between adding 2 more and attacking. Both outcomes leave you
        // Vulnerable, so the probe of the second's hits agrees; but the two wear off on different turns, and Certain puts it back as it was. Its later
        // hits count only what's certain, and say why. Frail on you (out of its damage math on you) leaves them exact.
        foreach (var (power, named) in new[] { (PowerId.Vulnerable, true), (PowerId.Frail, false), (PowerId.Weak, false) })
        {
            var state = Fight(Attacker(id: 0, hp: 60, hit: 4), Attacker(id: 1, hp: 60, hit: 10));
            state.You.Hp = 200;
            state.You.Powers = PowerSet.Empty.With(power, amount: 3);
            var expose = new ProjectedMove("EXPOSE") { Actions = new SimAction[] { new MovePowerAction(power, Amount: 2, To: new[] { Who.You }, Debuff: true) } };
            var pick = new ProjectedChoice(EnemyId: 0, new[] { (expose, 0.5), (Attack("JAB", damage: 4), 0.5) });
            IReadOnlyList<ProjectedChoice> Club() => new[] { Certain(enemyId: 1, Attack("CLUB", damage: 10)) };
            var projection = SimEngine.Project(state, Turns(new[] { Club()[0], pick }, Club().ToArray(), Club().ToArray()));
            foreach (var turn in new[] { 1, 2 })
            {
                var club = projection.Of(turn: turn, enemyId: 1, move: "CLUB")!;
                Assert.Null(club.Unknown);
                if (named) Assert.Contains("a roll changes what E1's hits count", club.Uncertain);
                else Assert.Null(club.Uncertain);
            }
        }
    }

    [Fact]
    public void AFieldItsHitsReadThatOnlySomeOutcomesSetMakesItsLaterHitsCountOnlyWhatsCertain()
    {
        // Decision #608: the enemy picks at random between a move that adds 6 to the property its Blast's damage is (decision #337) and one that does
        // nothing; its Blast next turn hits 9 or 15. Certain puts the property back as it was: 9 is what's certain, and the hit says so. A field no
        // hit reads (what it picks next: Fabricator's last bot) leaves the hit exact.
        const string charge = "Monster.Test.ChargeDamage";
        var blast = new ProjectedMove("BLAST")
        {
            Intent = new[] { new IntentHit(Base: 9) { BaseFrom = charge } },
            Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
            OnlyAttacks = true,
        };
        var wait = new ProjectedMove("WAIT") { Actions = Array.Empty<SimAction>() };
        var stoke = new ProjectedMove("STOKE") { Actions = new SimAction[] { new MoveStoreAction(charge, Amount: 6, Adds: true, Now: 9) } };
        var projection = SimEngine.Project(Fight(Attacker(id: 1, hp: 60, hit: 9)),
            Turns(new[] { new ProjectedChoice(EnemyId: 1, new[] { (stoke, 0.5), (wait, 0.5) }) }, new[] { Certain(enemyId: 1, blast) }));
        var hits = projection.Of(turn: 1, enemyId: 1, move: "BLAST")!;
        Assert.Null(hits.Unknown);
        Assert.Equal(new[] { 9 }, hits.Lands);
        Assert.Contains("a roll changes what E1's hits count", hits.Uncertain);

        var mark = new ProjectedMove("MARK") { Actions = new SimAction[] { new MoveStoreAction("Monster.Test.LastBot", Amount: 1, Now: 0) } };
        var plain = SimEngine.Project(Fight(Attacker(id: 1, hp: 60, hit: 9)),
            Turns(new[] { new ProjectedChoice(EnemyId: 1, new[] { (mark, 0.5), (wait, 0.5) }) }, new[] { Certain(enemyId: 1, blast) }));
        Assert.Equal(new[] { 9 }, plain.Of(turn: 1, enemyId: 1, move: "BLAST")!.Lands);
        Assert.Null(plain.Of(turn: 1, enemyId: 1, move: "BLAST")!.Uncertain);
    }

    [Fact]
    public void AnEnemyPastItsForecastMakesNoMoveTheProjectionCounts()
    {
        // The second enemy has no move given that turn (past its first random pick): what it would do isn't certain, so it isn't counted, and the
        // first enemy's later turn is known.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 5), Attacker(id: 1, hp: 60, hit: 3));
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }, new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }));
        Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Lands);
        Assert.Null(projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Unknown);
    }

    [Fact]
    public void AMoveStepLeftOutThatTheProjectionFollowsLeavesTheLaterTurnsUnknown()
    {
        // Decision #603: a step of the move on screen that can't be built, whose power the projection follows (SimAdapter.LeftOutFollowed; the Test
        // Subject's Nemesis on its second respawn was one until decision #607 built it). The enemy turn it's in is known (reviewed: it changes no later
        // hit then); what follows isn't.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 5));
        state.Enemies[0].Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveLeftOutAction("TestSubject's RespawnMove leaves out its NemesisPower") };
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }, new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }));
        var hits = projection.Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(hits.Lands);
        Assert.Contains("NemesisPower", hits.Unknown, StringComparison.Ordinal);
        // Outside a projection there's no later turn: the turn's own simulation is as before, its hit known.
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(after.Unmodelled);
        Assert.Null(after.UnmodelledAtTheirTurnEnd);
        Assert.Equal(75, after.You.Hp);
    }

    [Fact]
    public void AMoveStepLeftOutInAProjectedTurnLeavesOnlyTheTurnsAfterItUnknown()
    {
        // The step in the first forecast turn's move: that turn's hits are known, the next turn's aren't.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 5));
        var respawn = new ProjectedMove("RESPAWN_MOVE") { Actions = new SimAction[] { new MoveLeftOutAction("TestSubject's RespawnMove leaves out its NemesisPower") } };
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, respawn) }, new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }));
        Assert.Null(projection.Of(turn: 0, enemyId: 0, move: "RESPAWN_MOVE")!.Unknown);
        Assert.Contains("NemesisPower", projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBattlewornDummysTimeLimitIsFollowedIntoTheLaterTurns()
    {
        // BattlewornDummyTimeLimitPower.AfterSideTurnEnd, read from its code (decision #623; before, a turn's-end gap that left the later turns
        // unknown, decision #303): as its owner's side ends, a Decrement while it's above 1, else CreatureCmd.Escape of its owner (its encounter's
        // RanOutOfTime only the event reads). At 2 it ticks to 1 as this turn ends, so the next turn's attack lands, and it escapes as that turn ends.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 5));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.BattlewornDummyTimeLimit, amount: 2);
        var jab = Attack("JAB", damage: 5);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, jab) }, new[] { Certain(enemyId: 0, jab) }));
        var next = projection.Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(next.Unknown == null, next.Unknown);
        Assert.Equal(new[] { 5 }, next.Lands);
        var gone = projection.Of(turn: 1, enemyId: 0, move: "JAB");
        Assert.True(gone == null || gone.Lands is not { Count: > 0 }, "the dummy escaped as the turn before ended");
    }

    [Theory]
    [InlineData(1, 10, 10)]
    [InlineData(2, 7, 10)]
    [InlineData(3, 7, 7)]
    public void ShrinkTicksDownAtItsOwnersTurnEndAndTheLaterAttacksFollowIt(int shrink, int nextHit, int hitAfterThat)
    {
        // ShrinkPower is read from its code (decision #566): AfterSideTurnEnd takes one off as its owner's side ends, and ModifyDamageMultiplicative
        // takes 30% off its owner's powered attacks while any is left. This turn's attack is the board's (7); each later turn has one less Shrink.
        var state = Fight(Attacker(id: 0, hp: 60, hit: 7));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Shrink, amount: shrink);
        var claw = Attack("CLAW", damage: 10);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, claw) }, new[] { Certain(enemyId: 0, claw) }));
        var next = projection.Of(turn: 0, enemyId: 0, move: "CLAW")!;
        var afterThat = projection.Of(turn: 1, enemyId: 0, move: "CLAW")!;
        Assert.True(next.Unknown == null && afterThat.Unknown == null, next.Unknown + afterThat.Unknown);
        Assert.Equal(new[] { nextHit }, next.Lands);
        Assert.Equal(new[] { hitAfterThat }, afterThat.Lands);
    }

    [Fact]
    public void DoomAtTheEnemiesTurnEndIsFollowedButKillsNoOneInAProjection()
    {
        // DoomPower.BeforeSideTurnEnd is read (decision #310), so the turn after it is projected; a projection works out no one's death (decision
        // #308), so the enemy its Doom would kill (3 HP under 5 Doom) still shows its next attack.
        var state = Fight(Attacker(id: 0, hp: 3, hit: 5));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Doom, amount: 5);
        var hits = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) })).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 5 }, hits.Lands);
    }

    [Fact]
    public void NoOnesHpOrDeathIsWorkedOut()
    {
        // Poison 20 on it with 10 HP would kill it as the enemies' turn starts; a projection doesn't work out whether an enemy lives (decision #308),
        // so its later moves show their hits. Nor yours: with 3 HP under its 50 a turn, every turn is still projected.
        var state = Fight(Attacker(id: 0, hp: 10, hit: 50));
        state.You.Hp = 3;
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Poison, amount: 20);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 50)) }, new[] { Certain(enemyId: 0, Attack("JAB", damage: 50)) }));
        Assert.Equal(new[] { 50 }, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Equal(new[] { 50 }, projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Lands);
    }

    // ------------------------------------------------------------------ the moves, rolled on the projected state (decision #309)

    /// <summary>
    /// A sleeper (decision #309): its move rules as the game builds them (WakeTabParityTests.SleeperRules: its sleeping move, then a branch on its
    /// power), its sleeping move on screen, and its moves read: sleeping does nothing, its first attack hits for 10.
    /// </summary>
    private static (SimState State, Dictionary<int, ProjectedRules> Rules) Sleeper(PowerId power, int stacks)
    {
        var rules = power == PowerId.Asleep
            ? WakeTabParityTests.SleeperRules("SLEEP_MOVE", "SLEEP_BRANCH", power, "SLASH_MOVE", new[] { ("SLASH_MOVE", "DISEMBOWEL_MOVE"), ("DISEMBOWEL_MOVE", "SLASH_MOVE") }, new HashSet<string> { "SLASH_MOVE" })
            : WakeTabParityTests.SleeperRules("SNORE_MOVE", "SNORE_NEXT", power, "ROLL_OUT_MOVE", new[] { ("ROLL_OUT_MOVE", "ROLL_OUT_MOVE") }, new HashSet<string> { "ROLL_OUT_MOVE" });
        var sleep = rules.Current;
        var moves = new Dictionary<string, ProjectedMove>
        {
            [sleep] = new(sleep) { Actions = Array.Empty<SimAction>() },
            ["SLASH_MOVE"] = Attack("SLASH_MOVE", damage: 10), ["DISEMBOWEL_MOVE"] = Attack("DISEMBOWEL_MOVE", damage: 4, hits: 2), ["ROLL_OUT_MOVE"] = Attack("ROLL_OUT_MOVE", damage: 10),
        };
        var state = Fight(new SimEnemy { Id = 0, Name = "E0", Hp = 60, Powers = PowerSet.Empty.With(power, stacks) });
        state.TurnNumber = state.RoundNumber = 2;
        var followUp = ((MoveNodeMove)rules.Graph.Nodes[sleep]).FollowUp;
        return (state, new Dictionary<int, ProjectedRules> { [0] = new(rules.Graph, sleep, followUp, rules.Log, moves) });
    }

    private static string Moves(Projection projection) =>
        string.Join(" | ", projection.ForecastOf(enemyId: 0)!.Select(turn => string.Join(", ", turn.Moves.Select(move => move.Chance < 1 ? $"{move.Move} {move.Chance:0.##}" : move.Move))));

    [Fact]
    public void ASleeperWakesAfterItsLastStack()
    {
        // SlumberPower.AfterSideTurnEnd: its stack down by one as the enemies' turn ends, gone at 0 (and WakeUpMove). Its move rules ask
        // HasPower<SlumberPower> as your next turn starts: on the projected state its last stack is gone, so it rolls ROLL_OUT_MOVE, where the game's
        // lambda as it answers now (it has Slumber) would keep it snoring.
        var (state, rules) = Sleeper(PowerId.Slumber, stacks: 1);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.Equal("ROLL_OUT_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE", Moves(projection));
        Assert.Equal(new[] { 10 }, projection.Of(turn: 0, enemyId: 0, move: "ROLL_OUT_MOVE")!.Lands);
        // Three stacks: two more turns asleep, then it wakes.
        (state, rules) = Sleeper(PowerId.Slumber, stacks: 3);
        Assert.Equal("SNORE_MOVE | SNORE_MOVE | ROLL_OUT_MOVE", Moves(SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules)));
    }

    [Fact]
    public void ASleepersStackARandomHitAtYourTurnsEndMayTakeLeavesItsNextMoveToTheRoll()
    {
        // #541 (mod 2.0.1): Slumbering Beetle with 2 Slumber and 4 block beside a Bowlbug; your 11 block sets off Parrying Shield as your turn ends,
        // 6 to a random enemy. On the beetle (2 through its block) it takes a stack (SlumberPower.AfterDamageReceived), the enemies' turn end takes
        // the last (AfterSideTurnEnd) and it rolls ROLL_OUT_MOVE; on the Bowlbug it snores on. The game rolled ROLL_OUT_MOVE where 2.0.1 projected
        // SNORE_MOVE alone: the phase ended on Slumber as it was (2) in every branch. Its stacks a roll left apart, its roll asks them: its forecast
        // ends there, never a certainty either way (decision #643).
        var (state, rules) = Sleeper(PowerId.Slumber, stacks: 2);
        state.Enemies[0].Block = 4;
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "Bowlbug", Hp = 28 });
        state.You.Block = 11;
        state.WithRelic(Who.You, RelicId.ParryingShield, "Block", value: 10);
        state.WithRelic(Who.You, RelicId.ParryingShield, "Damage", value: 6);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.Equal("", Moves(projection));
        Assert.Contains(0, projection.UnknownRolls);
        // Without the shield's hit nothing is left apart: one more turn asleep, then it wakes.
        (state, rules) = Sleeper(PowerId.Slumber, stacks: 2);
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "Bowlbug", Hp = 28 });
        projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.Equal("SNORE_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE", Moves(projection));
        Assert.Empty(projection.UnknownRolls);
    }

    /// <summary>
    /// Rules that roll from a conditional branch after the move on screen (WAIT): BIG where <paramref name="condition"/> holds, else SMALL, then back to
    /// it; the game's lambda answered true when the rules were read. Its move on screen leaves a step out the projection follows (decision #603), so the
    /// enemy turn before its first roll is unknown.
    /// </summary>
    private static (SimEnemy Enemy, ProjectedRules Rules) RollingPastAnUnknownTurn(int enemyId, SimCondition condition)
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["WAIT"] = new MoveNodeMove("WAIT", FollowUp: "CHECK"),
            ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("BIG", (bool?)true), ("SMALL", (bool?)false) }) { Conditions = new SimCondition?[] { condition, new NotCondition(condition) } },
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "CHECK"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "CHECK"),
        }, InitialId: "WAIT");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["WAIT"] = new("WAIT") { Actions = Array.Empty<SimAction>() },
            ["BIG"] = Attack("BIG", damage: 9),
            ["SMALL"] = Attack("SMALL", damage: 3),
        };
        var enemy = new SimEnemy
        {
            Id = enemyId, Name = $"E{enemyId}", Hp = 40,
            Move = new SimAction[] { new MoveLeftOutAction("a step its move leaves out") },
        };
        return (enemy, new ProjectedRules(graph, Current: "WAIT", CurrentFollowUp: "CHECK", Log: new[] { "WAIT" }, moves));
    }

    [Fact]
    public void ARollPastAnUnknownTurnThatCountsItsSideOrAPowerIsUnknown()
    {
        // #570 (mod 2.1.0): the projection was unknown past the enemy turn, so Fabricator's next roll took its side's count as the game's lambda answered it
        // before the turn (two alive: it can fabricate), where that turn's bots made four. Past a turn the simulator couldn't follow, a roll that asks its
        // side's living creatures, or a power of its own, may ask what that turn changed: its forecast ends before it (decision #644).
        foreach (var condition in new SimCondition[]
                 {
                     new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Less, Than: 4),
                     new CountCondition(SimCounted.MonsterPower, SimCompare.Greater, Than: 0) { Power = PowerId.Slumber },
                 })
        {
            var (enemy, rules) = RollingPastAnUnknownTurn(enemyId: 0, condition);
            var projection = SimEngine.Project(Fight(enemy, Attacker(id: 1, hp: 20, hit: 5)), Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = rules });
            Assert.Equal("", Moves(projection));
            Assert.Contains(0, projection.UnknownRolls);
            Assert.True(projection.FirstRollUnknown(enemyId: 0));
        }
    }

    [Fact]
    public void ARollPastAnUnknownTurnThatAsksNothingItCouldChangeStands()
    {
        // The same unknown enemy turn: a condition decided when the rules were read (KnownCondition: the slot it stands in) is the same on every turn, and a
        // fixed cycle asks nothing. Both forecasts stand, as the game's rules give them (decision #644).
        var (decided, rules) = RollingPastAnUnknownTurn(enemyId: 0, new KnownCondition(Holds: true));
        var cycle = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["CLAMP"] = new MoveNodeMove("CLAMP", FollowUp: "SCREECH"),
            ["SCREECH"] = new MoveNodeMove("SCREECH", FollowUp: "CLAMP"),
        }, InitialId: "CLAMP");
        var chomper = new ProjectedRules(cycle, Current: "CLAMP", CurrentFollowUp: "SCREECH", Log: new[] { "CLAMP" },
            new Dictionary<string, ProjectedMove> { ["CLAMP"] = Attack("CLAMP", damage: 8, hits: 2), ["SCREECH"] = new("SCREECH") { Actions = Array.Empty<SimAction>() } });
        var projection = SimEngine.Project(Fight(decided, Attacker(id: 1, hp: 20, hit: 5)), Array.Empty<IReadOnlyList<ProjectedChoice>>(),
            new Dictionary<int, ProjectedRules> { [0] = rules, [1] = chomper });
        Assert.Equal("BIG | BIG | BIG", Moves(projection));
        Assert.Equal("SCREECH | CLAMP | SCREECH", string.Join(" | ", projection.ForecastOf(enemyId: 1)!.Select(turn => turn.Moves.Single().Move)));
        Assert.Empty(projection.UnknownRolls);
        // Its hits past the unknown turn stay unknown, as before.
        Assert.NotNull(projection.Of(turn: 0, enemyId: 0, move: "BIG")!.Unknown);
    }

    [Fact]
    public void AForecastThatEndsAtALaterRollGaveItsFirst()
    {
        // The intent check holds the game's roll to the first projected roll (decision #644): an enemy whose forecast ends at a later roll gave that one.
        var (enemy, rules) = RollingPastAnUnknownTurn(enemyId: 0, new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Less, Than: 4));
        enemy.Move = Array.Empty<SimAction>();
        var leftOut = rules.Moves["BIG"] with { Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveLeftOutAction("a step its move leaves out") } };
        rules = rules with { Moves = new Dictionary<string, ProjectedMove>(rules.Moves) { ["BIG"] = leftOut } };
        var projection = SimEngine.Project(Fight(enemy, Attacker(id: 1, hp: 20, hit: 5)), Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = rules });
        Assert.Equal("BIG", Moves(projection));
        Assert.Contains(0, projection.UnknownRolls);
        Assert.False(projection.FirstRollUnknown(enemyId: 0));
    }

    // ------------------------------------------------------------------ what the Intent Forecast shows (decision #645)

    /// <summary>A cycle of BIG (9) and SMALL (3), its rules read, with <paramref name="current"/> on screen whose follow-up is <paramref name="followUp"/>.</summary>
    private static ProjectedRules Cycle(string current, string followUp)
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "SMALL"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "BIG"),
        }, InitialId: "BIG");
        var moves = new Dictionary<string, ProjectedMove> { ["BIG"] = Attack("BIG", damage: 9), ["SMALL"] = Attack("SMALL", damage: 3) };
        return new ProjectedRules(graph, current, followUp, Log: new[] { current }, moves);
    }

    [Fact]
    public void AStunnedEnemysForecastIsTheMoveItsStunNamesThenItsRules()
    {
        // Stunned now: the intent on screen is the game's own (CreatureCmd.Stun's STUNNED move, outside its rules), and its follow-up the move the stun
        // names (decision #571). Its stunned turn makes nothing; the projection rolls on from the named move, and that's what the forecast shows (decision
        // #645: Projection.Shown, the projection's rolls alone).
        var enemy = new SimEnemy { Id = 0, Name = "E0", Hp = 40, Stunned = true, MoveIsStunned = true, Move = Array.Empty<SimAction>() };
        var projection = SimEngine.Project(Fight(enemy), Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = Cycle("STUNNED", followUp: "SMALL") });
        Assert.Equal("SMALL | BIG | SMALL", Moves(projection));
        Assert.Equal("SMALL | BIG | SMALL", string.Join(" | ", projection.Shown(enemyId: 0).Select(turn => turn.Moves.Single().Move)));
        Assert.Equal(new[] { 3 }, projection.Of(turn: 0, enemyId: 0, move: "SMALL")!.Lands);
    }

    [Fact]
    public void AProjectionStoppedAtItsCapKeepsWhatLandedAndNamesItTheRest()
    {
        // The work cap stops the search part-way through the second forecast turn (the first cap that leaves that turn's row read): the first turn's
        // hits had landed, so they stay; the second's hadn't, so they're unknown, with why, and the projection says which cap it was.
        var turns = Turns(new[] { Certain(enemyId: 0, Attack("CLAW", damage: 6)) }, new[] { Certain(enemyId: 0, Attack("CLAW", damage: 6)) });
        var whole = SimEngine.Project(Fight(Attacker(id: 0, hp: 40, hit: 6)), turns);
        Assert.Null(whole.CapHit);
        Projection? capped = null;
        for (var cap = 0; cap <= whole.Steps && capped == null; cap++)
        {
            var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 40, hit: 6)), turns, rules: null, new SimWork { StepCap = cap });
            if (projection.CapHit != null && projection.Turns.Count == 2) capped = projection;
        }
        Assert.NotNull(capped);
        Assert.Equal("the work cap", capped!.CapHit);
        var landed = capped.Of(turn: 0, enemyId: 0, move: "CLAW")!;
        Assert.Equal(new[] { 6 }, landed.Lands);
        Assert.Null(landed.Unknown);
        var stopped = capped.Of(turn: 1, enemyId: 0, move: "CLAW")!;
        Assert.Null(stopped.Lands);
        Assert.Equal("the projection stopped at its cap", stopped.Unknown);
    }

    [Fact]
    public void MoreCreaturesThereByAChanceThanItFollowsKeepAnEarlierReason()
    {
        // Four creatures there by a chance are more than a projection follows (decision #601): the state is unknown, with why, unless it already was,
        // whose reason it keeps (the first thing it couldn't follow).
        SimState Board()
        {
            var state = Fight(Attacker(id: 0, hp: 40, hit: 6));
            for (var id = 1; id <= 4; id++) state.Enemies.Add(new SimEnemy { Id = id, Name = $"Bot{id}", Hp = 10, PresentChance = 0.5 });
            return state;
        }
        var turns = Turns(new[] { Certain(enemyId: 0, Attack("CLAW", damage: 6)) });
        Assert.Equal("a roll decides whether 4 creatures are in the fight", SimEngine.Project(Board(), turns).Of(turn: 0, enemyId: 0, move: "CLAW")!.Unknown);
        var unknownBefore = Board();
        unknownBefore.Unmodelled = "what your turn's end does isn't followed";
        Assert.Equal("what your turn's end does isn't followed", SimEngine.Project(unknownBefore, turns).Of(turn: 0, enemyId: 0, move: "CLAW")!.Unknown);
    }

    [Fact]
    public void AFirstRollTheProjectionCantMakeShowsNoTurn()
    {
        // Where the projection rolled none of an enemy's turns, its forecast ends before the first (decision #645): the Intent Forecast fell back to the
        // game's lambdas as they answered when the board was read, before your turn's end and the enemy turn change what they ask, a certainty the game
        // doesn't keep. A search stopped at its cap before the roll, rules whose roll can't be told, an enemy whose rules weren't read: no turn.
        var rules = new Dictionary<int, ProjectedRules> { [0] = Cycle("BIG", followUp: "SMALL") };
        var capped = SimEngine.Project(Fight(new SimEnemy { Id = 0, Name = "E0", Hp = 40, Move = Array.Empty<SimAction>() }), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules,
            new SimWork { CopyCap = 0 });
        Assert.NotNull(capped.CapHit);
        Assert.Empty(capped.ForecastOf(enemyId: 0)!);
        Assert.Empty(capped.Shown(enemyId: 0));

        // A random pick whose weight couldn't be read (its lambda threw, its code not read): the rules can't say.
        var unread = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["WAIT"] = new MoveNodeMove("WAIT", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BIG", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: float.NaN), new RandomBranch("SMALL", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1) }),
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "PICK"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "PICK"),
        }, InitialId: "WAIT");
        var cantSay = SimEngine.Project(Fight(new SimEnemy { Id = 0, Name = "E0", Hp = 40, Move = Array.Empty<SimAction>() }), Array.Empty<IReadOnlyList<ProjectedChoice>>(),
            new Dictionary<int, ProjectedRules> { [0] = Cycle("WAIT", followUp: "PICK") with { Graph = unread } });
        Assert.Empty(cantSay.ForecastOf(enemyId: 0)!);
        Assert.Empty(cantSay.Shown(enemyId: 0));

        // No rules read: its given turns are projected (their hits), but none is the projection's roll.
        var given = SimEngine.Project(Fight(Attacker(id: 0, hp: 40, hit: 6)), Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 6)) }));
        Assert.Equal(new[] { 6 }, given.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Null(given.ForecastOf(enemyId: 0));
        Assert.Empty(given.Shown(enemyId: 0));
    }

    [Fact]
    public void AStackARandomHitTakesOnlyFromAnotherEnemyLeavesASleepersRollCertain()
    {
        // The same random hit with the Bowlbug's HP and the beetle's block apart: the beetle's Slumber agrees in every branch where the hit can't get through
        // its block (6 into 10), so what the roll left apart (the Bowlbug's HP) is nothing its rules ask: its forecast stands.
        var (state, rules) = Sleeper(PowerId.Slumber, stacks: 2);
        state.Enemies[0].Block = 10;
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "Bowlbug", Hp = 28 });
        state.You.Block = 11;
        state.WithRelic(Who.You, RelicId.ParryingShield, "Block", value: 10);
        state.WithRelic(Who.You, RelicId.ParryingShield, "Damage", value: 6);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.Equal("SNORE_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE", Moves(projection));
        Assert.Empty(projection.UnknownRolls);
    }

    [Fact]
    public void LagavulinWakesAfterItsLastStack()
    {
        // AsleepPower.AfterSideTurnEnd: the same for Lagavulin Matriarch, whose SLEEP_BRANCH asks HasPower<AsleepPower>: two stacks sleep one more
        // turn, then it slashes and goes on through its cycle.
        var (state, rules) = Sleeper(PowerId.Asleep, stacks: 2);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.Equal("SLEEP_MOVE | SLASH_MOVE | DISEMBOWEL_MOVE", Moves(projection));
        Assert.Equal(new[] { 4, 4 }, projection.Of(turn: 2, enemyId: 0, move: "DISEMBOWEL_MOVE")!.Lands);
    }

    [Fact]
    public void ARolledRandomPickEndsTheForecast()
    {
        // After its move, a random pick between two attacks: that turn shows both with their chances and its hits on each, and nothing after it.
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["A"] = new MoveNodeMove("A", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("B", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("C", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1) }),
            ["B"] = new MoveNodeMove("B", FollowUp: "A"),
            ["C"] = new MoveNodeMove("C", FollowUp: "A"),
        }, InitialId: "A");
        var moves = new Dictionary<string, ProjectedMove> { ["A"] = Attack("A", damage: 3), ["B"] = Attack("B", damage: 5), ["C"] = Attack("C", damage: 8) };
        var state = Fight(Attacker(id: 0, hp: 60, hit: 3));
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = new(graph, "A", "PICK", new[] { "A" }, moves) });
        Assert.Equal("B 0.5, C 0.5", Moves(projection));
        Assert.Single(projection.Turns);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 0, move: "B")!.Lands);
        Assert.Equal(new[] { 8 }, projection.Of(turn: 0, enemyId: 0, move: "C")!.Lands);
    }

    [Fact]
    public void ADeadEnemyKeptInTheFightMakesItsMoveOnlyInTheEnemyTurnEndingYours()
    {
        // Dead and kept in the fight (decision #431), it makes its move read from the board (2 Strength to the attacker) in the enemy turn after this one;
        // it has no forecast after it (TheirTurnIsOver), so the attacker's 5 lands as 7 in every later turn, never 9.
        var dead = new SimEnemy
        {
            Id = 0, Name = "Kept", Monster = "Kept", Hp = 0, MaxHp = 40, StartedAlive = false, KeptDead = true,
            Move = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 1 }, Debuff: false) },
        };
        var projection = SimEngine.Project(Fight(dead, Attacker(id: 1, hp: 50, hit: 5)),
            Turns(new[] { Certain(enemyId: 1, Attack("JAB", damage: 5)) }, new[] { Certain(enemyId: 1, Attack("JAB", damage: 5)) }));
        Assert.Equal(new[] { 7 }, projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Lands);
        Assert.Equal(new[] { 7 }, projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Lands);
    }

    [Fact]
    public void RitualGivesItsStrengthAtEachProjectedEnemyTurnsEnd()
    {
        // Ritual 2 (RitualPower.AfterSideTurnEnd, its own side's): 2 more Strength as each enemy turn ends, the 5 landing as 7, then 9, then 11.
        var ritual = Attacker(id: 0, hp: 50, hit: 5);
        ritual.Powers = PowerSet.Empty.With(PowerId.Ritual, amount: 2);
        var jab = Certain(enemyId: 0, Attack("JAB", damage: 5));
        var projection = SimEngine.Project(Fight(ritual), Turns(new[] { jab }, new[] { jab }, new[] { jab }));
        Assert.Equal(new[] { 7, 9, 11 }, Enumerable.Range(0, 3).Select(turn => projection.Of(turn, enemyId: 0, move: "JAB")!.Lands![0]));
    }

    [Fact]
    public void ABoardEnemyOfAMonsterThatCanJoinTakesItsForecastMoves()
    {
        // A Zapbot on the board when another can join (its rules read for that, decision #378): the board's takes its forecast's moves, never a
        // joining one's new machine.
        var zapbot = Attacker(id: 0, hp: 18, hit: 3);
        zapbot.Monster = "Zapbot";
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = ProjectedRules.Joining(new MoveGraph(new Dictionary<string, MoveNode> { ["ZAP"] = new MoveNodeMove("ZAP", FollowUp: "ZAP") }, InitialId: "ZAP"),
                new Dictionary<string, ProjectedMove> { ["ZAP"] = Attack("ZAP", damage: 14) }),
        };
        var projection = SimEngine.Project(Fight(zapbot), Turns(new[] { Certain(enemyId: 0, Attack("POKE", damage: 3)) }), rules: null, joining);
        Assert.Equal(new[] { 3 }, projection.Of(turn: 0, enemyId: 0, move: "POKE")!.Lands);
        Assert.Null(projection.ForecastOf(enemyId: 0));
    }

    [Fact]
    public void APowerWhoseCodeIsntReadMakesTheProjectionUnknown()
    {
        var state = Fight(Attacker(id: 0, hp: 50, hit: 5));
        state.You.Powers = state.You.Powers.With(new PowerId(ReadModelsFile.Unreadable.Name), amount: 1);
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }));
        Assert.Equal(ReadModelsFile.Unreadable.Unread, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
    }

    [Fact]
    public void AnUnknownTurnSaysWhyItsTurnIsUnknownBeforeWhyItsEndIs()
    {
        var state = Fight(Attacker(id: 0, hp: 50, hit: 5));
        (state.Unmodelled, state.UnmodelledAtTheirTurnEnd) = ("unknown in the turn", "unknown at their turn's end");
        var projection = SimEngine.Project(state, Turns(new[] { Certain(enemyId: 0, Attack("JAB", damage: 5)) }));
        Assert.Equal("unknown in the turn", projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
    }

    [Fact]
    public void HitsAfterAMoveThatIsntFollowedAreUnknown()
    {
        // The first enemy's ODD isn't read from its code (not only attacks): the second's Jab after it lands on a branch past what's followed.
        var odd = new ProjectedMove("ODD");
        var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 50, hit: 5), Attacker(id: 1, hp: 50, hit: 5)),
            Turns(new[] { Certain(enemyId: 0, odd), Certain(enemyId: 1, Attack("JAB", damage: 5)) }));
        // With what it was, so the audits count it by its reason.
        var unknown = projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Unknown!;
        Assert.StartsWith("what comes before its hits isn't followed: ", unknown, StringComparison.Ordinal);
        Assert.Contains("ODD", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void AMoveWhoseCodeLandsFewerHitsThanItsIntentCountsOnlyWhatsCertain()
    {
        // Its intent reads two hits of 6, its code attacks once: not every hit lands, so only what's certain counts, its intent as your turn starts.
        var twice = Attack("TWICE", damage: 6, hits: 2) with { Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) } };
        var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 50, hit: 6)), Turns(new[] { Certain(enemyId: 0, twice) }));
        var hits = projection.Of(turn: 0, enemyId: 0, move: "TWICE")!;
        Assert.Equal("not every hit lands in every outcome: only what's certain counts", hits.Uncertain);
        Assert.Equal(new[] { 6, 6 }, hits.Lands);
    }

    [Fact]
    public void ARollBeforeAMovesHitsSaysSoBeforeHowManyLand()
    {
        // The first enemy shouts (2 Strength to the second) or rests, half each; the second's TWICE, one hit of its two in its code, after it: its hits
        // differ by the roll, and that's the reason given, though not every hit lands either.
        var shout = new ProjectedMove("SHOUT") { Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 1 }, Debuff: false) } };
        var rest = new ProjectedMove("REST") { Actions = Array.Empty<SimAction>() };
        var twice = Attack("TWICE", damage: 6, hits: 2) with { Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) } };
        var projection = SimEngine.Project(Fight(Attacker(id: 0, hp: 50, hit: 5), Attacker(id: 1, hp: 50, hit: 6)),
            Turns(new[] { new ProjectedChoice(EnemyId: 0, new[] { (shout, 0.5), (rest, 0.5) }), Certain(enemyId: 1, twice) }));
        Assert.Equal("a roll before its hits changes them: only what's certain counts", projection.Of(turn: 0, enemyId: 1, move: "TWICE")!.Uncertain);
    }

    [Fact]
    public void AnEnemysPowerAtItsSidesTurnStartActsInEachProjectedTurn()
    {
        // Demon Form 2 on the enemy (DemonFormPower.AfterSideTurnStart, its own side's): 2 more Strength as each enemy turn starts, its 5 landing as 9 in
        // your next turn's enemy turn (the one ending yours now gave 2 already), then 11.
        var demon = Attacker(id: 0, hp: 50, hit: 5);
        demon.Powers = PowerSet.Empty.With(PowerId.DemonForm, amount: 2);
        var jab = Certain(enemyId: 0, Attack("JAB", damage: 5));
        var projection = SimEngine.Project(Fight(demon), Turns(new[] { jab }, new[] { jab }));
        Assert.Equal(new[] { 9, 11 }, Enumerable.Range(0, 2).Select(turn => projection.Of(turn, enemyId: 0, move: "JAB")!.Lands![0]));
    }
}
