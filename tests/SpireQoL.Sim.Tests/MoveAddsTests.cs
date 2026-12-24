using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What an enemy's move adds to the fight, read from code (decision #376): Fogmog's Illusion move (CreatureCmd.Add&lt;EyeWithTeeth&gt;), The Obscura's
/// (CreatureCmd.Add&lt;Parafright&gt;). The creature joins as the step runs, with the HP it starts with and its AfterAddedToRoom's powers (Illusion, and
/// the Minion Illusion's AfterApplied gives it); the enemies that act were listed as the turn started (CombatManager.ExecuteEnemyTurn's
/// Enemies.ToList()), so it makes no move this turn, and it's in the fight for the rest of the turn (Hook.AfterCreatureAddedToCombat, the turn's end).
/// </summary>
public class MoveAddsTests
{
    private static SimSpawn Eye(params int[] hp) => new("Eye with Teeth", hp)
    {
        Monster = "EyeWithTeeth", Powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1), UniqueFromEarlier = true,
    };

    private static SimEnemy Fogmog(SimSpawn spawn) => new() { Id = 0, Name = "Fogmog", Monster = "Fogmog", Hp = 70, Move = new SimAction[] { new MoveSpawnAction(spawn) } };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies.AddRange(enemies);
        return state;
    }

    [Fact]
    public void TheCreatureAMoveAddsJoinsWithItsPowers()
    {
        var biter = new SimEnemy { Id = 1, Name = "Biter", Hp = 30, Hits = new() { 5 } };
        var outcome = SimEngine.Run(Fight(Fogmog(Eye(6)), biter));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var eye = branch.Enemy(id: 2)!;
        Assert.Equal(("Eye with Teeth", "EyeWithTeeth", 6, 0), (eye.Name, eye.Monster, eye.Hp, eye.AddedBy!.Value));
        Assert.Equal(1, eye.Powers[PowerId.Illusion]);
        Assert.Equal(1, eye.Powers[PowerId.Minion]);
        // The enemy after Fogmog still makes its move; the eye, listed after the turn started, makes none.
        Assert.Equal(5, outcome.TakenMax);
    }

    [Fact]
    public void PhilosophersStoneGivesTheCreatureAMoveAddsStrength()
    {
        // Hook.AfterCreatureAddedToCombat as it joins, in the enemy turn: Philosopher's Stone (read from its code) gives it Strength.
        Assert.IsType<ReadModel>(SimModels.Get(RelicId.PhilosophersStone.Name));
        var fogmog = Fogmog(Eye(6));
        fogmog.Powers = fogmog.Powers.With(PowerId.Strength, amount: 1); // the board's enemies have it already, as the adapter reads them
        var state = Fight(fogmog);
        state.You.Relics = state.You.Relics.With(RelicId.PhilosophersStone, 0);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void FurCoatsOneHpOnACreatureWhoseHpIsARollIsKnownItsMaxHpNot()
    {
        // Decision #594: Fur Coat's CreatureCmd.SetCurrentHp(creature, 1) on an eye joining with its HP a roll (decision #593): 1 is no more than any max
        // HP it could have, so its HP is known from there; its max HP is still a roll (not known), so damage to it is followed and a heal isn't.
        var state = DeathAddsTests.WithFurCoat(Fight(Fogmog(Eye(6, 7, 8))), marked: 1);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        var eye = branch.Enemy(id: 1)!;
        Assert.Equal((1, null, false), (eye.Hp, eye.MaxHp, eye.HpRolled));
    }

    [Fact]
    public void AnHpItCouldStartWithAmongSeveralJoinsAsARoll()
    {
        // The enemy turn runs on one state: a roll of its HP isn't branched on there (decision #593). It joins with its HP a roll, and the turn stays known
        // while nothing reads or changes that HP: the enemy after it still hits you as it would.
        var biter = new SimEnemy { Id = 1, Name = "Biter", Hp = 30, Hits = new() { 5 } };
        var outcome = SimEngine.Run(Fight(Fogmog(Eye(5, 6)), biter));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var eye = branch.Enemy(id: 2)!;
        Assert.True(eye.HpRolled);
        Assert.Equal(1, eye.Powers[PowerId.Minion]);
        Assert.Equal(5, outcome.TakenMax);
    }

    [Fact]
    public void DamageToACreatureWhoseHpIsARollIsUnknown()
    {
        // A hit on it (here a play's, on a creature that joined with its HP a roll): what it leaves isn't known (decision #593). A hit on another enemy, or
        // the enemies' hits on you, stay exact.
        var rolled = new SimEnemy { Id = 0, Name = "Rat", Hp = 20, MaxHp = 20, HpRolled = true };
        var other = new SimEnemy { Id = 1, Name = "Biter", Hp = 30, Hits = new() { 5 } };
        SimPlay Strike(int target)
        {
            var play = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1,
                Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
            play.HitDamage[target] = 6;
            return play;
        }
        var onIt = Assert.Single(SimEngine.Run(Fight(rolled, other), Strike(target: 0)).Branches);
        Assert.Contains("is a roll, and damage reaches it", onIt.Unmodelled);
        var beside = SimEngine.Run(Fight(rolled, other), Strike(target: 1));
        var branch = Assert.Single(beside.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(24, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(5, beside.TakenMax);
    }

    /// <summary>The rules of a monster that joins (decision #378): BITE (4 damage) first, then REST, then BITE again, read as ProjectedRules.Joining.</summary>
    private static Dictionary<string, ProjectedRules> BiteThenRest()
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "REST"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "BITE"),
        }, InitialId: "BITE");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["BITE"] = new("BITE") { Intent = new List<IntentHit> { new(Base: 4) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true },
            ["REST"] = new("REST") { Actions = Array.Empty<SimAction>() },
        };
        return new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, moves) };
    }

    private static string Moves(Projection projection, int enemyId) =>
        string.Join(" | ", projection.ForecastOf(enemyId)!.Select(turn => string.Join(", ", turn.Moves.Select(move => move.Chance < 1 ? $"{move.Move} {move.Chance:0.##}" : move.Move))));

    [Fact]
    public void TheCreatureAMoveAddsRollsItsMovesInTheProjection()
    {
        // It joins in the enemy turn (no roll then: CreatureCmd.Add rolls only on the players' side), so its first move is rolled as your next turn
        // starts, from its new machine's initial state (MonsterMoveStateMachine.RollMove keeps a move it starts on), then its rules go on from there.
        var projection = SimEngine.Project(Fight(Fogmog(Eye(6))), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining: BiteThenRest());
        Assert.Equal("BITE | REST | BITE", Moves(projection, enemyId: 1));
        Assert.Equal(new[] { 4 }, projection.Of(turn: 0, enemyId: 1, move: "BITE")!.AtYourTurnStart);
        Assert.Equal(new[] { 4 }, projection.Of(turn: 2, enemyId: 1, move: "BITE")!.AtYourTurnStart);
    }

    /// <summary>
    /// A fight whose Fogmog's death has queued its Eye with Teeth (Infested's add, waiting for the hit to be over: PendingSpawn), so the Eye joins in the
    /// projection's first step on your side of the turn. No state the game gives the projection holds one (it follows no deaths, and no game code adds a
    /// creature on the players' side but a death), so this start is how its roll as it joins is reached.
    /// </summary>
    private static SimState EyeJoiningOnYourSide(string? boardNextMove = null)
    {
        var eye = Eye(6) with { Source = PowerId.Infested, NextMoveId = boardNextMove };
        var fogmog = new SimEnemy { Id = 0, Name = "Fogmog", Monster = "Fogmog", Hp = 70, Spawns = new List<SimSpawn> { eye } };
        var state = Fight(fogmog);
        state.Pending = state.Pending.Add(new PendingSpawn(Dead: 0, PowerId.Infested, Ordinal: 0));
        return state;
    }

    [Fact]
    public void ACreatureJoiningOnYourSideRollsItsFirstMoveAsItJoins()
    {
        // CombatManager.AfterCreatureAdded rolls a creature added on the players' side as it joins: its first move (BITE) is the one it makes in the enemy
        // turn that follows (not counted), so your next turn's is its second (REST). Unreachable from the game today (see EyeJoiningOnYourSide): the
        // projection keeps following the game's code for a players'-side add should one come.
        var projection = SimEngine.Project(EyeJoiningOnYourSide(), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining: BiteThenRest());
        Assert.Equal("REST | BITE | REST", Moves(projection, enemyId: 1));
    }

    [Fact]
    public void ACreatureJoiningOnYourSideCountsItsFirstMoveAmongItsMovesSoFar()
    {
        // BITE as it joins, then a pick of BITE (which can't repeat) or REST: its moves so far hold BITE, so the pick can only be REST, certain.
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CannotRepeat, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1) }),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "BITE");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves) };
        var projection = SimEngine.Project(EyeJoiningOnYourSide(), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        // Then after REST, the pick is open again.
        Assert.Equal("REST | BITE 0.5, REST 0.5", Moves(projection, enemyId: 1));
    }

    [Fact]
    public void ACreatureJoiningOnYourSideWithARandomFirstMoveHasNoForecast()
    {
        // Its first move a random pick, rolled as it joins: what it makes isn't known, so nothing after it is either. Its next move is none (not one
        // the board's copy named).
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 3) }),
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "PICK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves) };
        var projection = SimEngine.Project(EyeJoiningOnYourSide(), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        Assert.Equal("", Moves(projection, enemyId: 1));
    }

    /// <summary>The Fogmog's rules: WAIT, then BIG while another creature on its side is to make BITE next (SimCounted.SideNextMove), else SMALL.</summary>
    private static Dictionary<int, ProjectedRules> WatchingForBites()
    {
        var biting = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "BITE", ExcludingItself = true };
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["WAIT"] = new MoveNodeMove("WAIT", FollowUp: "CHECK"),
            ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("BIG", (bool?)null), ("SMALL", (bool?)null) }) { Conditions = new SimCondition?[] { biting, new NotCondition(biting) } },
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "CHECK"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "CHECK"),
        }, InitialId: "WAIT");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["WAIT"] = new("WAIT") { Actions = Array.Empty<SimAction>() },
            ["BIG"] = new("BIG") { Actions = Array.Empty<SimAction>() },
            ["SMALL"] = new("SMALL") { Actions = Array.Empty<SimAction>() },
        };
        return new Dictionary<int, ProjectedRules> { [0] = new ProjectedRules(graph, Current: "WAIT", CurrentFollowUp: null, Log: new[] { "WAIT" }, moves) };
    }

    [Fact]
    public void ACreatureJoiningOnYourSideHasTheMoveItRolledAsItJoinsAsItsNextMove()
    {
        // As your next turn starts the Fogmog rolls before the Eye (a smaller id): what it reads of the Eye's next move is the BITE it rolled as it joined.
        var projection = SimEngine.Project(EyeJoiningOnYourSide(), Array.Empty<IReadOnlyList<ProjectedChoice>>(), WatchingForBites(), BiteThenRest());
        Assert.StartsWith("BIG", Moves(projection, enemyId: 0));
    }

    [Fact]
    public void ACreatureJoiningOnYourSideWithARandomFirstMoveHasNoNextMoveKnown()
    {
        // Its first move a random pick as it joins: its next move is none known, not the one read with the creature its death adds (BITE), so what the
        // Fogmog reads of it isn't known and its forecast ends.
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 3) }),
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "PICK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves) };
        var projection = SimEngine.Project(EyeJoiningOnYourSide(boardNextMove: "BITE"), Array.Empty<IReadOnlyList<ProjectedChoice>>(), WatchingForBites(), joining);
        Assert.DoesNotContain("BIG", Moves(projection, enemyId: 0));
    }

    [Fact]
    public void ACreatureJoiningOnYourSideWhereWhatCameBeforeIsntFollowedRollsNoMoveThatAsksTheBoard()
    {
        // Its first move a check of its side (fewer than five living: BITE, else REST), then REST for good. Followed: BITE as it joins, REST after. On a
        // branch past what the simulator follows the check isn't known (decision #644), so its forecast ends there, though every move after it is REST.
        var fewer = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Less, Than: 5);
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("BITE", (bool?)null), ("REST", (bool?)null) }) { Conditions = new SimCondition?[] { fewer, new NotCondition(fewer) } },
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "REST"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "REST"),
        }, InitialId: "CHECK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves) };
        var followed = SimEngine.Project(EyeJoiningOnYourSide(), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        Assert.StartsWith("REST", Moves(followed, enemyId: 1));
        var start = EyeJoiningOnYourSide();
        start.Unmodelled = "what came before isn't followed";
        var notFollowed = SimEngine.Project(start, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        Assert.Equal("", Moves(notFollowed, enemyId: 1));
        // Or past what's followed at their turn's end.
        start = EyeJoiningOnYourSide();
        start.UnmodelledAtTheirTurnEnd = "what their turn's end does isn't followed";
        Assert.Equal("", Moves(SimEngine.Project(start, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining), enemyId: 1));
    }

    [Fact]
    public void ACreatureWhoseRulesArentReadMakesNoMoveCounted()
    {
        // Its monster's rules not read: it makes no move the projection counts, as before.
        var projection = SimEngine.Project(Fight(Fogmog(Eye(6))), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining: null);
        Assert.Null(projection.ForecastOf(enemyId: 1));
        Assert.Empty(projection.Turns);
    }

    [Fact]
    public void AJoiningCreaturesRandomFirstMoveEndsItsForecast()
    {
        // Its initial state a random pick: that turn shows both moves with their chances, and nothing after it (the first random pick ends it).
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 3) }),
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "PICK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves) };
        var projection = SimEngine.Project(Fight(Fogmog(Eye(6))), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        Assert.Equal("REST 0.75, BITE 0.25", Moves(projection, enemyId: 1));
        Assert.Single(projection.Turns);
    }

    private static SimSpawn Bot(string monster) => new(monster, new[] { 18, 19 }) { Monster = monster, UniqueFromEarlier = true };

    /// <summary>A Fabricator whose move adds a bot it picks at random from Zapbot and Stabbot, other than the one it made last (decision #379).</summary>
    private static SimEnemy Fabricator(string? lastNow) => new()
    {
        Id = 0, Name = "Fabricator", Monster = "Fabricator", Hp = 150,
        Move = new SimAction[] { new MovePickSpawnAction(new[] { Bot("Zapbot"), Bot("Stabbot") }, Field: "_lastSpawned", lastNow) { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) } },
    };

    [Fact]
    public void ABotOtherThanTheLastItMadeJoinsWithItsMinion()
    {
        // SpawnBot: NextItem of the set less _lastSpawned (a Zapbot, read on the board): the Stabbot, certainly; Minion lands on it as it joins (its
        // summoner the applier), and the projection's later turns go on with it (its HP among several isn't followed there).
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: "Zapbot")), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining: StabbotRules());
        Assert.Equal("STAB", Moves(projection, enemyId: 1).Split(" | ")[0]);
        Assert.Null(projection.Of(turn: 0, enemyId: 1, move: "STAB")!.Unknown);
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true,
    };

    [Fact]
    public void ARandomBotIsABranchEachAndTheProjectionGoesOnWithWhatTheyShare()
    {
        // No bot made yet: Zapbot or Stabbot, half each (never rolled). The phase ends on what the branches share (decision #598): one creature whose class
        // is a roll, with the Minion both have, making each candidate's move (decision #599: here both Stab), so the turns after it are followed for the
        // enemies on the board, where every one of them was unknown.
        var biter = new SimEnemy { Id = 1, Name = "Biter", Monster = "Biter", Hp = 30, Hits = new() { 5 }, Intent = new List<IntentHit> { new(Base: 5) }, IntendsToAttack = true };
        var turn = new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), biter), new IReadOnlyList<ProjectedChoice>[] { turn, turn }, rules: null, joining: StabbotRules());
        for (var later = 0; later < 2; later++)
        {
            var hits = projection.Of(turn: later, enemyId: 1, move: "JAB")!;
            Assert.True(hits.Unknown == null, hits.Unknown);
            Assert.Equal(new[] { 5 }, hits.Lands);
        }
        Assert.Null(projection.ForecastOf(enemyId: 2));
    }

    /// <summary>One move a joining monster makes every turn (decision #378's rules), its steps as given.</summary>
    private static ProjectedRules EveryTurn(string move, IReadOnlyList<IntentHit>? hits, params SimAction[] actions) => ProjectedRules.Joining(
        new MoveGraph(new Dictionary<string, MoveNode> { [move] = new MoveNodeMove(move, FollowUp: move) }, InitialId: move),
        new Dictionary<string, ProjectedMove> { [move] = new(move) { Intent = hits, Actions = actions, OnlyAttacks = hits != null && actions.All(action => action is MoveAttackAction) } });

    /// <summary>Fabricator's aggro bots as they join (decision #599): Zapbot's Zap (14) and Stabbot's Stab (11, then Frail 1 on you), every turn.</summary>
    private static Dictionary<string, ProjectedRules> AggroBotRules() => new(StringComparer.Ordinal)
    {
        ["Zapbot"] = EveryTurn("ZAP", new List<IntentHit> { new(Base: 14) }, new MoveAttackAction(FirstHit: 0, Hits: 1)),
        ["Stabbot"] = EveryTurn("STAB", new List<IntentHit> { new(Base: 11) }, new MoveAttackAction(FirstHit: 0, Hits: 1),
            new MovePowerAction(PowerId.Frail, Amount: 1, To: new[] { Who.You }, Debuff: true)),
    };

    private static SimEnemy Biter() => new() { Id = 1, Name = "Biter", Monster = "Biter", Hp = 30, Hits = new() { 5 }, Intent = new List<IntentHit> { new(Base: 5) }, IntendsToAttack = true };

    private static IReadOnlyList<ProjectedChoice>[] BiterJabs(int turns) =>
        Enumerable.Repeat((IReadOnlyList<ProjectedChoice>)new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) }, turns).ToArray();

    [Fact]
    public void ABotWhoseClassIsARollMakesEachCandidatesMoveWithItsChance()
    {
        // Decision #599: after Fabricate the bot is Zapbot or Stabbot, half each (decision #598). Its move on each projected turn is each candidate's own,
        // from that monster's rules, a branch each with its chance: Zap lands 14, Stab 11, each followed (its Frail on you only where Stabbot made it, so
        // it isn't counted: only what's certain). Before: it made no move counted, silently. The board's enemy's hits stay exact.
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining: AggroBotRules());
        for (var turn = 0; turn < 2; turn++)
        {
            Assert.Equal(new[] { 14 }, projection.Of(turn, enemyId: 2, move: "Zapbot:ZAP")!.Lands);
            Assert.Equal(new[] { 11 }, projection.Of(turn, enemyId: 2, move: "Stabbot:STAB")!.Lands);
            var jab = projection.Of(turn, enemyId: 1, move: "JAB")!;
            Assert.Equal((null, null), (jab.Unknown, jab.Uncertain));
            Assert.Equal(new[] { 5 }, jab.Lands);
        }
        Assert.Null(projection.ForecastOf(enemyId: 2)); // its moves aren't forecast: no row of its own
    }

    [Fact]
    public void ACandidatesDebuffEveryCandidateMakesIsFollowed()
    {
        // A made-up set whose every candidate's move puts Vulnerable 2 on you: the bot's move is a roll, what it does isn't (decision #599), so the Biter's
        // next Jab lands as Vulnerable has it (5 × 1.5), certain. Before: the bot's move wasn't counted, and the Jab read 5, silently.
        var vulnerable = new MovePowerAction(PowerId.Vulnerable, Amount: 2, To: new[] { Who.You }, Debuff: true);
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = EveryTurn("HEX", hits: null, vulnerable),
            ["Stabbot"] = EveryTurn("JINX", hits: null, vulnerable),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining);
        var first = projection.Of(turn: 0, enemyId: 1, move: "JAB")!;
        Assert.Equal(new[] { 5 }, first.Lands); // the Biter acts before the bot
        var next = projection.Of(turn: 1, enemyId: 1, move: "JAB")!;
        Assert.Equal((null, null), (next.Unknown, next.Uncertain));
        Assert.Equal(new[] { 7 }, next.Lands);
    }

    [Fact]
    public void ACandidatesDebuffOnlySomeCandidatesMakeCountsOnlyWhatsCertain()
    {
        // Only Zapbot's move puts Vulnerable on you: half the time. The Biter's next Jab counts only what's certain (5), and says a roll changed it, as
        // every other roll in a projection does (decision #308).
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = EveryTurn("HEX", hits: null, new MovePowerAction(PowerId.Vulnerable, Amount: 2, To: new[] { Who.You }, Debuff: true)),
            ["Stabbot"] = EveryTurn("REST", hits: null),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining);
        var next = projection.Of(turn: 1, enemyId: 1, move: "JAB")!;
        Assert.Null(next.Unknown);
        Assert.Equal(new[] { 5 }, next.Lands);
        Assert.Contains("a roll changes what Biter's hits count", next.Uncertain);
    }

    [Fact]
    public void ACandidateWhoseMovesArentReadMakesTheTurnUnknown()
    {
        // Stabbot's rules not read: what the bot does half the time isn't known, so the turn is unknown with why, never left out.
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["Zapbot"] = AggroBotRules()["Zapbot"] };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining);
        Assert.Contains("a Stabbot's move then isn't read", projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Unknown);
    }

    [Fact]
    public void ACandidatesRandomPickIsABranchEachThenItsTurnsAreUnknown()
    {
        // A candidate whose next move is a random pick: each of its moves with its share of the candidate's chance; past it, what it does isn't known, so
        // the turn after is unknown with why.
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["PICK"] = new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 3) }),
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "PICK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = AggroBotRules()["Zapbot"],
            ["Stabbot"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining);
        Assert.Equal(new[] { 4 }, projection.Of(turn: 0, enemyId: 2, move: "Stabbot:BITE")!.Lands);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Lands);
        Assert.Contains("a Stabbot's move then comes after its first random pick", projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Unknown);
    }

    [Fact]
    public void AStepOnItselfInAJoiningCreaturesMoveLandsOnIt()
    {
        // A monster's moves read before it joins name it Who.Itself (decision #599: its id isn't given yet): FLEX puts 3 Strength on itself, so its next
        // BITE lands 7. Before: the step was left out, silently (its id unknown), and the BITE read 4.
        var flex = ProjectedRules.Joining(
            new MoveGraph(new Dictionary<string, MoveNode> { ["FLEX"] = new MoveNodeMove("FLEX", FollowUp: "BITE"), ["BITE"] = new MoveNodeMove("BITE", FollowUp: "BITE") }, InitialId: "FLEX"),
            new Dictionary<string, ProjectedMove>
            {
                ["FLEX"] = new("FLEX") { Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 3, To: new[] { Who.Itself }, Debuff: false) } },
                ["BITE"] = BiteThenRest()["EyeWithTeeth"].Moves["BITE"],
            });
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["EyeWithTeeth"] = flex };
        var projection = SimEngine.Project(Fight(Fogmog(Eye(6))), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules: null, joining);
        Assert.Equal("FLEX | BITE | BITE", Moves(projection, enemyId: 1));
        Assert.Equal(new[] { 7 }, projection.Of(turn: 1, enemyId: 1, move: "BITE")!.Lands);
    }

    [Fact]
    public void ABotWhoseClassIsARollJoinsAsWhatTheBranchesShare()
    {
        // The state the projection's phase ends on (Certain): its powers those both bots have (Minion; Zapbot's own High Voltage isn't), its HP a roll,
        // named as each branch names it.
        var zapbot = Bot("Zapbot") with { Powers = PowerSet.Empty.With(PowerId.HighVoltage, amount: 2) };
        var fabricator = Fabricator(lastNow: null);
        fabricator.Move = new SimAction[] { new MovePickSpawnAction(new[] { zapbot, Bot("Stabbot") }, Field: "_lastSpawned", LastNow: null) { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) } };
        var start = Fight(fabricator);
        var shared = SimEngine.Certain(start, SimEngine.Run(start).Branches.ToList());
        Assert.Null(shared.Unmodelled);
        var bot = shared.Enemy(id: 1)!;
        Assert.Equal(("", true, true), (bot.Monster, bot.ClassRolled, bot.HpRolled));
        Assert.Contains(bot.Name, new[] { "Zapbot or Stabbot", "Stabbot or Zapbot" });
        Assert.Equal("MinionPower 1", bot.Powers.ToString());
        // Each candidate's chance is its branch's share as the phase left them, read before the first branch's weight becomes the whole (decision #601).
        // Before: the first's was read as the whole, its bot two thirds.
        Assert.Equal(new[] { 0.5, 0.5 }, bot.ClassCandidates!.Select(candidate => candidate.Chance));
    }

    /// <summary>A board's Summoner (no rules read) whose move on the next turn is TWO (a Guardbot, then a Zapbot) or ONE (a Guardbot), half each, as Fabricate against Fabricating Strike.</summary>
    private static ProjectedChoice TwoOrOne(int summoner) => new(summoner, new[]
    {
        (new ProjectedMove("TWO") { Actions = new SimAction[] { new MoveSpawnAction(Bot("Guardbot")), new MoveSpawnAction(Bot("Zapbot")) } }, 0.5),
        (new ProjectedMove("ONE") { Actions = new SimAction[] { new MoveSpawnAction(Bot("Guardbot")) } }, 0.5),
    });

    private static SimEnemy Summoner() => new() { Id = 0, Name = "Summoner", Monster = "Summoner", Hp = 150 };

    [Fact]
    public void ACreatureSomeBranchesJoinedIsThereByTheirChanceWhicheverBranchComesFirst()
    {
        // Decision #601: the branches' phase ends on what they share (Certain); a creature only one of them has is one creature there by that branch's chance,
        // whose class is a roll among theirs, put in its place where the first branch lacks it. Before: "a roll decides which enemies are in the fight".
        var start = Fight(Summoner());
        var with = start.Clone();
        with.Weight = 0.25;
        with.Enemies.Add(new SimEnemy { Id = 1, Name = "Zapbot", Monster = "Zapbot", Hp = 18, MaxHp = 18, AddedBy = 0, Powers = PowerSet.Empty.With(PowerId.Minion, amount: 1) });
        var without = start.Clone();
        without.Weight = 0.75;
        foreach (var order in new[] { new List<SimState> { with.Clone(), without.Clone() }, new List<SimState> { without.Clone(), with.Clone() } })
        {
            var shared = SimEngine.Certain(start, order);
            Assert.Null(shared.Unmodelled);
            Assert.Equal(new[] { 0, 1 }, shared.Enemies.Select(enemy => enemy.Id));
            var bot = shared.Enemy(id: 1)!;
            Assert.Equal((0.25, true, "Zapbot", 1.0), (bot.PresentChance, bot.ClassRolled, bot.Name, shared.Weight));
            Assert.Equal(new[] { ("Zapbot", 1.0) }, bot.ClassCandidates);
            Assert.Equal("MinionPower 1", bot.Powers.ToString());
        }
    }

    /// <summary>A Guardbot the Summoner added, there by <paramref name="chance"/> (decision #601: SimEnemy.PresentChance).</summary>
    private static SimEnemy MaybeGuardbot(int id, double chance) => new()
    {
        Id = id, Name = "Guardbot", Monster = "Guardbot", Hp = 18, MaxHp = 18, AddedBy = 0, PresentChance = chance,
    };

    [Fact]
    public void ACreatureJoiningWhereOneIsThereByAChanceTakesTheSameIdWithItAndWithout()
    {
        // The Guardbot (id 1) is there half the time. The Summoner adds a Zapbot: id 2 whether the Guardbot is there or not (its id stays taken in the
        // branch without it: SimState.EnemyIdsFrom), so it's one creature there in every branch, its Zaps counted.
        var start = Fight(Summoner(), MaybeGuardbot(id: 1, chance: 0.5));
        var adds = new ProjectedChoice(EnemyId: 0, new[] { (new ProjectedMove("ADD") { Actions = new SimAction[] { new MoveSpawnAction(Bot("Zapbot")) } }, 1.0) });
        var projection = SimEngine.Project(start, new IReadOnlyList<ProjectedChoice>[] { new[] { adds } }, rules: null, AggroBotRules());
        Assert.Equal(new[] { 14 }, projection.Of(turn: 1, enemyId: 2, move: "ZAP")!.Lands);
    }

    [Fact]
    public void ACreatureThereByAChanceTakesItsGivenMoveInTheBranchesWithIt()
    {
        // The Guardbot (id 2) is there half the time, its moves given by the forecast (no rules read: decision #827's GiveMoves). Each turn's moves are
        // worked out with it and without it (WhetherPresent), and its given move is its next one only where it's there (Rolled passes over a branch
        // without it); the Biter's Jabs stay exact.
        var guard = new ProjectedMove("GUARD") { Actions = Array.Empty<SimAction>() };
        var turns = Enumerable.Range(0, 2).Select(_ => (IReadOnlyList<ProjectedChoice>)new[]
        {
            new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }), new ProjectedChoice(EnemyId: 2, new[] { (guard, 1.0) }),
        }).ToArray();
        var guardbot = MaybeGuardbot(id: 2, chance: 0.5);
        guardbot.AddedBy = null;
        var projection = SimEngine.Project(Fight(Summoner(), Biter(), guardbot), turns, rules: null, joining: null);
        for (var turn = 0; turn < 2; turn++)
        {
            var jab = projection.Of(turn, enemyId: 1, move: "JAB")!;
            Assert.Equal((null, null), (jab.Unknown, jab.Uncertain));
            Assert.Equal(new[] { 5 }, jab.Lands);
            Assert.Null(projection.Of(turn, enemyId: 2, move: "GUARD")!.Unknown);
        }
    }

    [Fact]
    public void EveryBranchWithACreatureThereByAChanceHasItsGivenMoveAsItsNext()
    {
        // Two Guardbots there half the time each (ids 2 and 3), each given Guard: the branches are both, the first alone, the second alone, none. A
        // rolled picker after them takes B while no teammate's next move is Roar, else A: Guard for each one there, so it takes B in every branch. Had
        // the branch without the second (the first alone) stopped the ones after it getting their given moves, the second alone would have a next move
        // no one could tell, and the picker's roll there would be unknown.
        var onRoar = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "ROAR_MOVE", ExcludingItself = true };
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["A"] = new MoveNodeMove("A", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeConditional("PICK", new List<(string, bool?)> { ("B", null), ("A", null) }) { Conditions = new SimCondition?[] { new NotCondition(onRoar), new KnownCondition(Holds: true) } },
            ["B"] = new MoveNodeMove("B", FollowUp: "A"),
        }, InitialId: "A");
        var moves = new[] { "A", "B" }.ToDictionary(move => move, move => new ProjectedMove(move) { Actions = Array.Empty<SimAction>() });
        const int picker = 4;
        var rules = new Dictionary<int, ProjectedRules> { [picker] = new(graph, "A", "PICK", new[] { "A" }, moves) };
        var (first, second) = (MaybeGuardbot(id: 2, chance: 0.5), MaybeGuardbot(id: 3, chance: 0.5));
        (first.AddedBy, second.AddedBy) = (null, null);
        var pickerEnemy = new SimEnemy { Id = picker, Name = "Picker", Monster = "Picker", Hp = 20, NextMoveId = "A" };
        var guard = new ProjectedMove("GUARD") { Actions = Array.Empty<SimAction>() };
        var turns = new IReadOnlyList<ProjectedChoice>[]
        {
            new[] { new ProjectedChoice(EnemyId: 2, new[] { (guard, 1.0) }), new ProjectedChoice(EnemyId: 3, new[] { (guard, 1.0) }) },
        };
        var projection = SimEngine.Project(Fight(first, second, pickerEnemy), turns, rules, joining: null);
        var forecast = projection.ForecastOf(picker)!;
        Assert.NotEmpty(forecast); // its roll known
        Assert.Equal("B", Assert.Single(forecast[0].Moves).Move);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void AtMostThreeCreaturesThereByAChanceAreFollowed(int count, bool unknown)
    {
        // Each doubles the phase's branches (WhetherPresent): three are followed, a fourth makes what follows unknown, with why.
        var start = Fight(new[] { Summoner(), Biter() }.Concat(Enumerable.Range(2, count).Select(id => MaybeGuardbot(id, chance: 0.5))).ToArray());
        var projection = SimEngine.Project(start, BiterJabs(turns: 1), rules: null, joining: null);
        var jab = projection.Of(turn: 0, enemyId: 1, move: "JAB")!;
        if (unknown) Assert.Equal($"a roll decides whether {count} creatures are in the fight", jab.Unknown);
        else
        {
            Assert.Null(jab.Unknown);
            Assert.Equal(new[] { 5 }, jab.Lands);
        }
    }

    [Fact]
    public void EveryCreatureThereByAChanceIsThereOrNotInItsOwnBranches()
    {
        // Two Guardbots there half the time each: the Summoner, the Counter and none, one or both of them. Fewer than 3 on its side holds only where both
        // are gone, so the Counter's roll is known neither way (decision #601), never SMALL as if one of them were always there.
        var counter = new SimEnemy { Id = 1, Name = "Counter", Monster = "Counter", Hp = 40 };
        var start = Fight(Summoner(), counter, MaybeGuardbot(id: 2, chance: 0.5), MaybeGuardbot(id: 3, chance: 0.5));
        var projection = SimEngine.Project(start, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [1] = Counting(than: 3) });
        Assert.Equal("", Moves(projection, enemyId: 1));
    }

    [Fact]
    public void ACreatureSomeBranchesHaveIsPutBeforeEveryCreatureOfAGreaterId()
    {
        // The creature the first branch lacks goes in id order (AddInIdOrder): one of a smaller id than every creature there goes first, where it would
        // stand had it joined there; one of a greater id than all goes last.
        var summoner = Summoner();
        summoner.Id = 2;
        var start = Fight(summoner);
        foreach (var (joined, order) in new[] { (1, new[] { 1, 2 }), (3, new[] { 2, 3 }) })
        {
            var with = start.Clone();
            with.Weight = 0.5;
            with.Enemies.Insert(joined < 2 ? 0 : 1, new SimEnemy { Id = joined, Name = "Zapbot", Monster = "Zapbot", Hp = 18, MaxHp = 18, AddedBy = 2 });
            var without = start.Clone();
            without.Weight = 0.5;
            Assert.Equal(order, SimEngine.Certain(start, new List<SimState> { without, with }).Enemies.Select(enemy => enemy.Id));
        }
    }

    [Fact]
    public void ACreatureThereByAChanceLeavesTheBoardsLaterTurnsFollowed()
    {
        // The Summoner's TWO or ONE: the Zapbot joins in half the branches. The projection goes on with it there by that chance (decision #601), each later
        // phase worked out with it and without it: the Biter's Jabs stay exact. Before: every turn after was unknown ("a roll decides which enemies are in the fight").
        var turns = new IReadOnlyList<ProjectedChoice>[]
        {
            new[] { TwoOrOne(summoner: 0), new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
            new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
            new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
        };
        var projection = SimEngine.Project(Fight(Summoner(), Biter()), turns, rules: null, joining: AggroBotRules());
        for (var turn = 1; turn < 3; turn++)
        {
            var jab = projection.Of(turn, enemyId: 1, move: "JAB")!;
            Assert.Equal((null, null), (jab.Unknown, jab.Uncertain));
            Assert.Equal(new[] { 5 }, jab.Lands);
        }
        // The Zapbot, there half the time, Zaps where it is: its own hits (no row of its own on screen).
        Assert.Equal(new[] { 14 }, projection.Of(turn: 1, enemyId: 3, move: "Zapbot:ZAP")!.Lands);
    }

    [Fact]
    public void WhatACreatureThereByAChanceDoesCountsOnlyWhatsCertain()
    {
        // The Zapbot, there half the time, puts Vulnerable on you each turn: the Biter's next Jab counts only what's certain (5), with why, never 7. The
        // Guardbot, there in every branch, makes its move as ever.
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = EveryTurn("HEX", hits: null, new MovePowerAction(PowerId.Vulnerable, Amount: 2, To: new[] { Who.You }, Debuff: true)),
            ["Guardbot"] = EveryTurn("GUARD", hits: null),
        };
        var turns = new IReadOnlyList<ProjectedChoice>[]
        {
            new[] { TwoOrOne(summoner: 0), new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
            new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
            new[] { new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 5), 1.0) }) },
        };
        var projection = SimEngine.Project(Fight(Summoner(), Biter()), turns, rules: null, joining);
        Assert.NotNull(projection.Of(turn: 1, enemyId: 2, move: "GUARD"));
        var jab = projection.Of(turn: 2, enemyId: 1, move: "JAB")!;
        Assert.Null(jab.Unknown);
        Assert.Equal(new[] { 5 }, jab.Lands);
        Assert.Contains("a roll changes what Biter's hits count", jab.Uncertain);
    }

    /// <summary>A board enemy whose rules count its side's living creatures: BIG while fewer than <paramref name="than"/>, else SMALL (Fabricator's room to fabricate).</summary>
    private static ProjectedRules Counting(int than)
    {
        var fewer = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Less, Than: than);
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["WAIT"] = new MoveNodeMove("WAIT", FollowUp: "CHECK"),
            ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("BIG", (bool?)null), ("SMALL", (bool?)null) }) { Conditions = new SimCondition?[] { fewer, new NotCondition(fewer) } },
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "CHECK"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "CHECK"),
        }, InitialId: "WAIT");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["WAIT"] = new("WAIT") { Actions = Array.Empty<SimAction>() },
            ["BIG"] = Jab(damage: 9) with { Id = "BIG" },
            ["SMALL"] = Jab(damage: 3) with { Id = "SMALL" },
        };
        return new ProjectedRules(graph, Current: "WAIT", CurrentFollowUp: null, Log: new[] { "WAIT" }, moves);
    }

    [Fact]
    public void ACountACreatureThereByAChanceChangesIsFollowedOnlyWhereBothWaysAgree()
    {
        // The Counter's rules count its side's living creatures (decision #601: asked with the Zapbot there and without it). The Summoner, the Counter and the
        // Summoner's adds: 4 after TWO, 3 after ONE. Fewer than 3 is false both ways: SMALL, followed. Fewer than 4 holds only without the Zapbot: the
        // Counter's forecast ends there, never a certainty either way.
        var counter = new SimEnemy { Id = 1, Name = "Counter", Monster = "Counter", Hp = 40 };
        var turns = new IReadOnlyList<ProjectedChoice>[] { new[] { TwoOrOne(summoner: 0) } };
        var agreed = SimEngine.Project(Fight(Summoner(), counter), turns, new Dictionary<int, ProjectedRules> { [1] = Counting(than: 3) }, AggroBotRules());
        Assert.Equal("BIG | SMALL | SMALL", Moves(agreed, enemyId: 1));
        Assert.Equal(new[] { 3 }, agreed.Of(turn: 2, enemyId: 1, move: "SMALL")!.Lands);
        var split = SimEngine.Project(Fight(Summoner(), counter.Clone()), turns, new Dictionary<int, ProjectedRules> { [1] = Counting(than: 4) }, AggroBotRules());
        Assert.Equal("BIG", Moves(split, enemyId: 1));
    }

    [Fact]
    public void ANumberSetOnEveryMonsterOfAClassIsUnknownWithACreatureWhoseClassIsARoll()
    {
        // Call for Backup's count on every rat (decision #416), set in a projection: a creature whose class a roll decided may be a rat, so what follows is
        // unknown, with why.
        var caller = new SimEnemy { Id = 0, Name = "Rat", Monster = "Rat", Hp = 20, Move = new SimAction[] { new MoveCounterOfEachAction("Rat", "Monster.Rat.Calls", MostPlus: 1) } };
        var rolled = new SimEnemy { Id = 1, Name = "Zapbot or Stabbot", Monster = "", ClassRolled = true, HpRolled = true, Hp = 18, MaxHp = 18, AddedBy = 0 };
        var state = Fight(caller, rolled);
        state.Forecasting = true;
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Contains("whether Zapbot or Stabbot is one a roll decided", branch.Unmodelled);
    }

    [Fact]
    public void AfterAPlayTheRandomBotIsABranchEachJoiningWithItsHpARoll()
    {
        // Decision #593: after a play too, a branch per bot before the enemy turn (each its share of the chance, never rolled), the bot joining with its
        // Minion and its HP a roll (an HP among several, never a branch each).
        var known = Assert.Single(SimEngine.Run(Fight(Fabricator(lastNow: "Zapbot"))).Branches);
        Assert.Null(known.Unmodelled);
        Assert.Equal(("Stabbot", true, 1), (known.Enemy(id: 1)!.Monster, known.Enemy(id: 1)!.HpRolled, known.Enemy(id: 1)!.Powers[PowerId.Minion]));
        var branches = SimEngine.Run(Fight(Fabricator(lastNow: null))).Branches;
        Assert.Equal(2, branches.Count);
        Assert.All(branches, branch => Assert.Equal((0.5, true), (branch.Weight, branch.Enemy(id: 1)!.HpRolled)));
        Assert.Equal(new[] { "Stabbot", "Zapbot" }, branches.Select(branch => branch.Enemy(id: 1)!.Monster).OrderBy(monster => monster, StringComparer.Ordinal));
    }

    [Fact]
    public void TwoPicksInAMoveStayFourBranchesWhenTheBotsLookAlike()
    {
        // Fabricate's two picks (a defence bot, then an aggro bot): the field holds only the second, so the branches that differ by the first are told apart
        // by its monster alone (the branch key, decision #593), never merged as one bot with the other's chance.
        var fabricator = new SimEnemy
        {
            Id = 0, Name = "Fabricator", Monster = "Fabricator", Hp = 150,
            Move = new SimAction[]
            {
                new MovePickSpawnAction(new[] { Bot("Guardbot"), Bot("Noisebot") }, Field: "_lastSpawned", LastNow: null),
                new MovePickSpawnAction(new[] { Bot("Zapbot"), Bot("Stabbot") }, Field: "_lastSpawned", LastNow: null),
            },
        };
        var branches = SimEngine.Run(Fight(fabricator)).Branches;
        Assert.Equal(4, branches.Count);
        Assert.All(branches, branch => Assert.Equal(0.25, branch.Weight));
        Assert.Equal(4, branches.Select(branch => branch.Enemy(id: 1)!.Monster + "," + branch.Enemy(id: 2)!.Monster).Distinct().Count());
    }

    [Fact]
    public void FabricateFillingItsSideRollsDisintegrateNext()
    {
        // #570 (mod 2.0.1): Fabricator and a Zapbot, Fabricate on screen (a defence bot, then an aggro bot, each a pick). Its rules ask CanFabricate (its side's
        // living creatures, itself included, fewer than 4) after each move: with both bots in, four, so Disintegrate, which the game rolled where 2.0.1
        // projected Fabricate or Fabricating Strike. Each bot is a roll of its class, but in every branch, so the count is certain.
        var fabricator = new SimEnemy
        {
            Id = 0, Name = "Fabricator", Monster = "Fabricator", Hp = 106,
            Move = new SimAction[]
            {
                new MovePickSpawnAction(new[] { Bot("Guardbot"), Bot("Noisebot") }, Field: "_lastSpawned", LastNow: "Zapbot") { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) },
                new MovePickSpawnAction(new[] { Bot("Zapbot"), Bot("Stabbot") }, Field: "_lastSpawned", LastNow: "Zapbot") { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) },
            },
        };
        var zapbot = new SimEnemy { Id = 1, Name = "Zapbot", Monster = "Zapbot", Hp = 20, Powers = PowerSet.Empty.With(PowerId.Minion, amount: 1) };
        var canFabricate = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Less, Than: 4);
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["FABRICATE_MOVE"] = new MoveNodeMove("FABRICATE_MOVE", FollowUp: "fabricateBranch"),
            ["FABRICATING_STRIKE_MOVE"] = new MoveNodeMove("FABRICATING_STRIKE_MOVE", FollowUp: "fabricateBranch"),
            ["DISINTEGRATE_MOVE"] = new MoveNodeMove("DISINTEGRATE_MOVE", FollowUp: "fabricateBranch"),
            ["RAND"] = new MoveNodeRandom("RAND", new[]
            {
                new RandomBranch("FABRICATE_MOVE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1),
                new RandomBranch("FABRICATING_STRIKE_MOVE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1),
            }),
            // As the game's lambda answers it on the board (two alive: it can fabricate), which the projection mustn't use.
            ["fabricateBranch"] = new MoveNodeConditional("fabricateBranch", new[] { ("RAND", (bool?)true), ("DISINTEGRATE_MOVE", (bool?)false) })
            {
                Conditions = new SimCondition?[] { canFabricate, new NotCondition(canFabricate) },
            },
        }, InitialId: "fabricateBranch");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["FABRICATE_MOVE"] = new("FABRICATE_MOVE") { Actions = fabricator.Move },
            ["FABRICATING_STRIKE_MOVE"] = Jab(damage: 18) with { Id = "FABRICATING_STRIKE_MOVE" },
            ["DISINTEGRATE_MOVE"] = Jab(damage: 13) with { Id = "DISINTEGRATE_MOVE" },
        };
        var rules = new Dictionary<int, ProjectedRules>
        {
            [0] = new(graph, Current: "FABRICATE_MOVE", CurrentFollowUp: "fabricateBranch", Log: new[] { "FABRICATING_STRIKE_MOVE", "FABRICATE_MOVE" }, moves),
        };
        var projection = SimEngine.Project(Fight(fabricator, zapbot), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules, AggroBotRules());
        // The defence bot's rules aren't given, so the turn after Disintegrate isn't followed (a roll decided which monster it is): the roll after it
        // asks the side's count, which that turn may have changed, so the forecast ends there (decision #644), where it showed Fabricate or Fabricating
        // Strike as the board stood before the bots.
        Assert.Equal("DISINTEGRATE_MOVE", Moves(projection, enemyId: 0));
        Assert.Contains(0, projection.UnknownRolls);
        Assert.False(projection.FirstRollUnknown(enemyId: 0));
    }

    /// <summary>Stabbot's rules as it joins: STAB (6 damage) every turn.</summary>
    private static Dictionary<string, ProjectedRules> StabbotRules()
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode> { ["STAB"] = new MoveNodeMove("STAB", FollowUp: "STAB") }, InitialId: "STAB");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["STAB"] = new("STAB") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true },
        };
        return new Dictionary<string, ProjectedRules>(StringComparer.Ordinal) { ["Stabbot"] = ProjectedRules.Joining(graph, moves), ["Zapbot"] = ProjectedRules.Joining(graph, moves) };
    }

    [Fact]
    public void ADeadSummonerAddsNothing()
    {
        // Killed before the enemy turn: it makes no move, so nothing joins.
        var fogmog = Fogmog(Eye(6));
        fogmog.Hp = 0;
        var branch = Assert.Single(SimEngine.Run(Fight(fogmog)).Branches);
        Assert.Single(branch.Enemies);
    }

    /// <summary>A Fogmog adding its eye in <paramref name="slot"/>, among two enemies standing in slots, of an encounter of <paramref name="slots"/>.</summary>
    private static SimState SlottedFight(SimSpawnSlot slot, int slots, SimCondition? when = null, int[]? hp = null)
    {
        var fogmog = Fogmog(Eye(6) with { Slot = slot });
        var joins = new MoveSpawnAction(Eye(hp ?? new[] { 6 }) with { Slot = slot });
        fogmog.Move = new SimAction[] { when == null ? joins : new WhenAction(when, new SimAction[] { joins }) };
        fogmog.InSlot = true;
        var state = Fight(fogmog, new SimEnemy { Id = 1, Name = "Other", Hp = 30, InSlot = true });
        state.EncounterSlots = slots;
        return state;
    }

    private static readonly SimCondition ASlotIsFree = new NotCondition(new CountCondition(SimCounted.FreeSlots, SimCompare.Equal, Than: 0));

    [Theory]
    [InlineData(SimSpawnSlot.Named, 3, true)]
    [InlineData(SimSpawnSlot.Free, 3, true)]
    [InlineData(SimSpawnSlot.Free, 2, false)]
    [InlineData(SimSpawnSlot.Outside, 3, false)]
    public void ACreatureJoiningInASlotItsCodeNamesKeepsTheFreeSlotsKnown(SimSpawnSlot slot, int slots, bool inSlot)
    {
        // Decision #416: the slot CreatureCmd.Add puts it in, read from its code: one the encounter lists, the encounter's next free one while one is
        // free, or none of them. The free slots stay known after it joins.
        var branch = Assert.Single(SimEngine.Run(SlottedFight(slot, slots)).Branches);
        Assert.Equal(slots, branch.EncounterSlots);
        Assert.Equal(inSlot, branch.Enemy(id: 2)!.InSlot);
    }

    [Fact]
    public void ACreatureJoiningInASlotNotReadForgetsTheFreeSlots()
    {
        var branch = Assert.Single(SimEngine.Run(SlottedFight(SimSpawnSlot.Unread, slots: 3)).Branches);
        Assert.Null(branch.EncounterSlots);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(2, 2)]
    public void AnAddOnAFreeSlotJoinsOnlyWhileOneIsFree(int slots, int enemies)
    {
        // Call for Backup's test (decision #416), asked as the step runs: with every slot taken, nothing joins.
        var branch = Assert.Single(SimEngine.Run(SlottedFight(SimSpawnSlot.Free, slots, ASlotIsFree)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(enemies, branch.Enemies.Count);
    }

    [Fact]
    public void EachRoundOfACounterLoopAddsWhileASlotIsFree()
    {
        // Ovicopter's three eggs, Living Fog's bombs (decision #592): each round's add on its own free-slot test as it runs. Two enemies in an encounter of
        // four slots: the first two rounds add, the third finds every slot taken.
        var state = SlottedFight(SimSpawnSlot.Free, slots: 4);
        var add = new WhenAction(ASlotIsFree, new SimAction[] { new MoveSpawnAction(Eye(6) with { Slot = SimSpawnSlot.Free }) });
        state.Enemies[0].Move = new SimAction[] { add, add, add };
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(4, branch.Enemies.Count);
        Assert.All(branch.Enemies, enemy => Assert.True(enemy.InSlot));
    }

    /// <summary>
    /// An Ovicopter's rules: Lay Eggs every turn, an egg on each of three rounds that finds a slot free (its counter loop, decision #592), nothing on screen
    /// this turn.
    /// </summary>
    private static Dictionary<int, ProjectedRules> LayingEveryTurn()
    {
        var add = new WhenAction(ASlotIsFree, new SimAction[] { new MoveSpawnAction(Eye(6) with { Slot = SimSpawnSlot.Free }) });
        var graph = new MoveGraph(new Dictionary<string, MoveNode> { ["LAY"] = new MoveNodeMove("LAY", FollowUp: "LAY") }, InitialId: "LAY");
        var moves = new Dictionary<string, ProjectedMove> { ["LAY"] = new("LAY") { Actions = new SimAction[] { add, add, add } } };
        return new Dictionary<int, ProjectedRules> { [0] = new(graph, Current: "LAY", CurrentFollowUp: "LAY", Log: new[] { "LAY" }, moves) };
    }

    [Theory]
    [InlineData(4, 2, 0)]
    [InlineData(6, 3, 1)]
    [InlineData(2, 0, 0)]
    public void ALaterMoveCountsTheCreaturesItAddsOnTheBoardOfItsTurn(int slots, int first, int second)
    {
        // Decision #846: what settles a later Lay Eggs' Minion (on each egg it lays) is whether an egg joins then, on the slots free in that turn: two
        // enemies in an encounter of four leave two for the next turn's eggs and none for the one after; of six, three then one; of two, none.
        var state = SlottedFight(SimSpawnSlot.Free, slots);
        state.Enemies[0].Move = Array.Empty<SimAction>();
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), LayingEveryTurn());
        Assert.Equal(first, projection.Of(turn: 0, enemyId: 0, move: "LAY")!.CreaturesAdded);
        Assert.Equal(second, projection.Of(turn: 1, enemyId: 0, move: "LAY")!.CreaturesAdded);
    }

    [Fact]
    public void ALaterMovesCreaturesAreUnknownWhereItsTestIsntFollowed()
    {
        // An add whose slot isn't read forgets the free slots (decision #416), so the next round's test of one can't be told: how many join isn't known.
        var state = SlottedFight(SimSpawnSlot.Free, slots: 4);
        state.Enemies[0].Move = Array.Empty<SimAction>();
        var rules = LayingEveryTurn();
        var unread = new MoveSpawnAction(Eye(6) with { Slot = SimSpawnSlot.Unread });
        var laying = rules[0].Moves["LAY"];
        rules[0] = rules[0] with { Moves = new Dictionary<string, ProjectedMove> { ["LAY"] = laying with { Actions = laying.Actions!.Prepend(unread).ToArray() } } };
        Assert.Null(SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules).Of(turn: 0, enemyId: 0, move: "LAY")!.CreaturesAdded);
    }

    /// <summary>
    /// The creatures each later Lay Eggs adds (the next turn's, the one after's) on a board of four slots, the layer and an egg holding two, the egg at
    /// <paramref name="hp"/> with <paramref name="power"/> at <paramref name="amount"/> (none at 0).
    /// </summary>
    private static (int? First, int? Second) EggsLaid(int hp, PowerId power, int amount)
    {
        var state = SlottedFight(SimSpawnSlot.Free, slots: 4);
        state.Enemies[0].Move = Array.Empty<SimAction>();
        var egg = state.Enemies[1];
        egg.Hp = hp;
        if (amount > 0) egg.Powers = egg.Powers.With(power, amount);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), LayingEveryTurn());
        return (projection.Of(turn: 0, enemyId: 0, move: "LAY")!.CreaturesAdded, projection.Of(turn: 1, enemyId: 0, move: "LAY")!.CreaturesAdded);
    }

    [Fact]
    public void ABoardNoLossReachesStaysExact()
    {
        // Decision #848: with no HP loss on the way, the eggs are counted as the projection lays them: two, then none.
        Assert.Equal((2, 0), EggsLaid(hp: 6, PowerId.Poison, amount: 0));
    }

    [Fact]
    public void APoisonedEggThatALaterTickCouldKillLeavesTheEggsUnknown()
    {
        // Decision #848: 6 HP under Poison 4 ticks to 2 as the enemy turn ending yours starts (followed: decision #571), then Poison 3 at the next turn's
        // start, which the projection doesn't follow: it dies there and frees its slot, so that Lay Eggs lays three, not the two the projection counts.
        Assert.Equal((null, null), EggsLaid(hp: 6, PowerId.Poison, amount: 4));
    }

    [Fact]
    public void APoisonedEggNoTickCanKillStaysExact()
    {
        // 30 HP under Poison 3: 27 after the tick the projection follows, then 2 and 1 it doesn't, which can't take 27: it stands, and the count is exact.
        Assert.Equal((2, 0), EggsLaid(hp: 30, PowerId.Poison, amount: 3));
    }

    [Fact]
    public void ADoomedEggFreesItsSlotForAnother()
    {
        // Doom 10 on 6 HP kills it as the enemy turn ending yours ends (DoomPower.BeforeSideTurnEnd), in every outcome: the projection follows it (decision
        // #909; unknown before, decision #848), so three eggs are laid, then none. Doom under its HP kills nothing.
        Assert.Equal((3, 0), EggsLaid(hp: 6, PowerId.Doom, amount: 10));
        Assert.Equal((2, 0), EggsLaid(hp: 6, PowerId.Doom, amount: 3));
    }

    /// <summary>
    /// The creatures each Lay Eggs of the forecast adds on the board of EggsLaid, the egg at <paramref name="hp"/> with Poison and Doom at their amounts
    /// (none at 0).
    /// </summary>
    private static (int? First, int? Second, int? Third) EggsLaidUnderPoisonAndDoom(int hp, int poison, int doom)
    {
        var state = SlottedFight(SimSpawnSlot.Free, slots: 4);
        state.Enemies[0].Move = Array.Empty<SimAction>();
        var egg = state.Enemies[1];
        egg.Hp = hp;
        if (poison > 0) egg.Powers = egg.Powers.With(PowerId.Poison, poison);
        if (doom > 0) egg.Powers = egg.Powers.With(PowerId.Doom, doom);
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), LayingEveryTurn());
        return (projection.Of(turn: 0, enemyId: 0, move: "LAY")!.CreaturesAdded, projection.Of(turn: 1, enemyId: 0, move: "LAY")!.CreaturesAdded,
            projection.Of(turn: 2, enemyId: 0, move: "LAY")!.CreaturesAdded);
    }

    [Fact]
    public void DoomAndAPoisonTickNotFollowedTogetherMayKillWhereNeitherAloneCould()
    {
        // 10 HP under Poison 2 and Doom 7: the tick the projection follows takes it to 8, which Doom 7 doesn't kill as that turn ends; the next tick (1)
        // isn't followed (decision #571), and at 7 Doom kills it as the second enemy turn ends (DoomPower.IsOwnerDoomed: HP at most its amount). Doom's
        // test is asked at its HP less the losses not followed too (decision #851), so the eggs of that turn and the next are unknown, as any death in a
        // turn leaves them (decision #848), and the first stays exact.
        Assert.Equal((2, null, null), EggsLaidUnderPoisonAndDoom(hp: 10, poison: 2, doom: 7));
        // Neither alone can: Poison 2 takes 3 of 10, Doom 7 never reaches 10; nor can Doom 6 with both ticks (7 left).
        Assert.Equal((2, 0, 0), EggsLaidUnderPoisonAndDoom(hp: 10, poison: 2, doom: 0));
        Assert.Equal((2, 0, 0), EggsLaidUnderPoisonAndDoom(hp: 10, poison: 0, doom: 7));
        Assert.Equal((2, 0, 0), EggsLaidUnderPoisonAndDoom(hp: 10, poison: 2, doom: 6));
    }

    /// <summary>
    /// A kill power shaped as Doom's (a KillEachStep over the side ending, decision #310) whose test is its own question, which its code wasn't read for: a
    /// test power with no ModelSpec.Tests, asked of each creature of the side as the enemies' turn ends.
    /// </summary>
    private static readonly PowerId UnreadKiller = PowerId.Of("TestUnreadKillerPower");

    private static ReadModel UnreadKillerModel() => new(new ModelSpec(UnreadKiller.Name, ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new KillEachStep(HookItems.SideEnding)
            {
                Where = new HookFactValue(HookFact.CreaturePowerTest) { Of = $"{UnreadKiller.Name}.IsOwnerFinished", Creature = new HookCreature(HookWho.Each) },
            },
        }),
    }));

    /// <summary>Its holder (E0, 20 HP) and an enemy without it (E1, 20 HP), the enemies' turn ending.</summary>
    private static SimState UnreadKillerBoard(bool forecasting, string? unknownBefore = null)
    {
        var state = new SimState { Forecasting = forecasting, SideEnding = TurnSide.Enemies, Unmodelled = unknownBefore };
        state.You.Hp = 50;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 20, Powers = PowerSet.Empty.With(UnreadKiller, amount: 5) });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 20 });
        return state;
    }

    [Fact]
    public void AKillPowerWhoseTestIsntReadMarksInAProjectionOnlyTheCreaturesItMayKill()
    {
        // Decision #849: in a projection, a creature a kill power's test isn't known for is one it may kill, kept as a loss not followed (decision #848),
        // and the projection stays known, as it was before decision #848 asked the test there. A creature without the power answers no without the
        // question and isn't marked.
        var projected = Assert.Single(UnreadKillerModel().BeforeSideTurnEnd(UnreadKillerBoard(forecasting: true), owner: 0));
        Assert.Null(projected.Unmodelled);
        Assert.True(projected.Enemy(id: 0)!.MayHaveDiedUnfollowed);
        Assert.Equal(0, projected.Enemy(id: 1)!.HpLossNotFollowed);
        // A reason the projection already had stays the one it shows.
        var unknownBefore = Assert.Single(UnreadKillerModel().BeforeSideTurnEnd(UnreadKillerBoard(forecasting: true, unknownBefore: "earlier"), owner: 0));
        Assert.Equal("earlier", unknownBefore.Unmodelled);
        Assert.True(unknownBefore.Enemy(id: 0)!.MayHaveDiedUnfollowed);
        // Outside a projection the kill is followed, and a test that isn't read makes it unknown, as before.
        var run = Assert.Single(UnreadKillerModel().BeforeSideTurnEnd(UnreadKillerBoard(forecasting: false), owner: 0));
        Assert.Contains("IsOwnerFinished", run.Unmodelled, StringComparison.Ordinal);
        Assert.True(run.Enemy(id: 0)!.Alive);
    }

    [Fact]
    public void ADeathInTheFirstEnemyTurnFreesItsSlot()
    {
        // Poison 5 on 3 HP kills the egg at the tick the projection follows HP through (decision #571), a certain death it follows too (decision #909;
        // unknown before, decision #848): its free slot takes a third egg.
        Assert.Equal((3, 0), EggsLaid(hp: 3, PowerId.Poison, amount: 5));
    }

    [Fact]
    public void ADeathInOnlySomeOutcomesLeavesTheEggsUnknown()
    {
        // Decision #848: a Lightning orb's 6 at the egg or its layer as your turn ends kills the egg in half the outcomes: its slot is free in those alone.
        var state = SlottedFight(SimSpawnSlot.Free, slots: 4);
        state.Enemies[0].Move = Array.Empty<SimAction>();
        state.Enemies[1].Hp = 6;
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 6, Evoke = 8 } };
        state.You.OrbCapacity = 3;
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), LayingEveryTurn());
        Assert.Null(projection.Of(turn: 0, enemyId: 0, move: "LAY")!.CreaturesAdded);
        Assert.Empty(projection.Deaths);
    }

    [Fact]
    public void ABranchsLossNotFollowedSurvivesItsMergeAndThePhaseEnd()
    {
        // Decision #848: a branch merged into another, and a phase's branches made one (SimEngine.Certain), keep the most HP any of them lost that the one
        // kept doesn't hold: a branch's own loss not followed, and what its HP lacks of the HP put back.
        var kept = SlottedFight(SimSpawnSlot.Free, slots: 4);
        kept.Forecasting = true;
        var merged = kept.Clone();
        merged.MutableEnemy(id: 1)!.HpLossNotFollowed = 40;
        kept.MergeResults(merged);
        Assert.True(kept.Enemy(id: 1)!.MayHaveDiedUnfollowed);
        var before = SlottedFight(SimSpawnSlot.Free, slots: 4);
        var hurt = before.Clone();
        hurt.MutableEnemy(id: 1)!.Hp = 5;
        hurt.MutableEnemy(id: 1)!.HpLossNotFollowed = 4;
        var certain = SimEngine.Certain(before, new List<SimState> { before.Clone(), hurt });
        Assert.Equal((30, 29), (certain.Enemy(id: 1)!.Hp, certain.Enemy(id: 1)!.HpLossNotFollowed));
    }

    [Fact]
    public void LossesNotFollowedAddUpInABranchAndTheMostOneBranchLostSurvivesAMerge()
    {
        // Decision #851: on one creature, losses from separate sources the projection didn't follow add up (a tick of 12, then HP set 10 lower: 22 of
        // its 30 is short of it, a third loss of 8 reaches it). Branches merged keep the most one of them lost (22 against 15), never their sum (37).
        var kept = SlottedFight(SimSpawnSlot.Free, slots: 4);
        kept.Forecasting = true;
        var merged = kept.Clone();
        kept.LosesUnfollowed(enemyId: 1, loss: 12);
        kept.LosesUnfollowed(enemyId: 1, loss: 10);
        Assert.Equal(22, kept.Enemy(id: 1)!.HpLossNotFollowed);
        Assert.False(kept.Enemy(id: 1)!.MayHaveDiedUnfollowed);
        merged.LosesUnfollowed(enemyId: 1, loss: 15);
        var other = kept.Clone();
        kept.MergeResults(merged);
        Assert.Equal(22, kept.Enemy(id: 1)!.HpLossNotFollowed);
        merged.MergeResults(other);
        Assert.Equal(22, merged.Enemy(id: 1)!.HpLossNotFollowed);
        kept.LosesUnfollowed(enemyId: 1, loss: 8);
        Assert.True(kept.Enemy(id: 1)!.MayHaveDiedUnfollowed);
    }

    [Fact]
    public void ACreatureWithAnHpAmongSeveralJoinsAfterAPlayOnItsFreeSlotTest()
    {
        // Two-Tailed Rat's rat (decision #416), after a play (decision #593): its free-slot test asked as the step runs, then it joins in its slot with its
        // HP a roll; with every slot taken, nothing joins.
        var branch = Assert.Single(SimEngine.Run(SlottedFight(SimSpawnSlot.Free, slots: 3, ASlotIsFree, hp: new[] { 5, 6, 7 })).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(3, branch.Enemies.Count);
        Assert.True(branch.Enemy(id: 2)!.HpRolled && branch.Enemy(id: 2)!.InSlot);
        Assert.Equal(2, Assert.Single(SimEngine.Run(SlottedFight(SimSpawnSlot.Free, slots: 2, ASlotIsFree, hp: new[] { 5, 6, 7 })).Branches).Enemies.Count);
    }

    [Fact]
    public void AJoiningCreatureStartsWithTheNumbersItsRulesAskAndItsNextMove()
    {
        var spawn = Eye(6) with { Fields = NamedCounts.Empty.With("Monster.EyeWithTeeth.Wait", amount: 2), NextMoveId = "UNSET_MOVE" };
        var fogmog = Fogmog(spawn);
        var eye = Assert.Single(SimEngine.Run(Fight(fogmog)).Branches).Enemy(id: 1)!;
        Assert.Equal(2, eye.Fields["Monster.EyeWithTeeth.Wait"]);
        Assert.Equal("UNSET_MOVE", eye.NextMoveId);
    }

    /// <summary>An eye of a range of 5 to 7 (SimSpawn.RangeHp, decision #597), the board leaving <paramref name="free"/> free.</summary>
    private static SimSpawn EyeOfRange(params int[] free) => Eye(free) with { RangeHp = new[] { 5, 6, 7 } };

    private static SimEnemy BoardEye(int id, int maxHp) => new() { Id = id, Name = "Eye with Teeth", Monster = "EyeWithTeeth", Hp = maxHp, MaxHp = maxHp };

    private static SimEnemy FogmogAdding(SimSpawn spawn, int adds) =>
        new() { Id = 0, Name = "Fogmog", Monster = "Fogmog", Hp = 70, MaxHp = 70, Move = Enumerable.Range(0, adds).Select(_ => (SimAction)new MoveSpawnAction(spawn)).ToArray() };

    [Fact]
    public void ASecondOfAMonsterInATurnWhereOneHpWasFreeJoinsWithItsHpARoll()
    {
        // Decision #597: the board's eyes have 5 and 7, so 6 is the one value free. The first eye takes it, exactly; the second finds none free and rolls
        // over the whole range (Creature.SetUniqueMonsterHpValue: Rng.NextInt), so its HP is a roll, where it was 6 again.
        var branch = Assert.Single(SimEngine.Run(Fight(FogmogAdding(EyeOfRange(6), adds: 2), BoardEye(id: 1, maxHp: 5), BoardEye(id: 2, maxHp: 7))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal((6, 6, false), (branch.Enemy(id: 3)!.Hp, branch.Enemy(id: 3)!.MaxHp, branch.Enemy(id: 3)!.HpRolled));
        Assert.True(branch.Enemy(id: 4)!.HpRolled);
        // A third: the second's max HP a roll, which values are free isn't known: a roll too.
        var third = Assert.Single(SimEngine.Run(Fight(FogmogAdding(EyeOfRange(6), adds: 3), BoardEye(id: 1, maxHp: 5), BoardEye(id: 2, maxHp: 7))).Branches);
        Assert.True(third.Enemy(id: 5)!.HpRolled);
    }

    [Fact]
    public void AMonsterOfASingleHpJoinsWithItEveryTime()
    {
        // Living Fog's Gas Bombs (7 HP, one value): the second finds 7 taken and rolls over the whole range, which is 7 again: exact each time.
        var bomb = new SimSpawn("Gas Bomb", new[] { 7 }) { Monster = "GasBomb", UniqueFromEarlier = true, RangeHp = new[] { 7 } };
        var branch = Assert.Single(SimEngine.Run(Fight(FogmogAdding(bomb, adds: 2))).Branches);
        Assert.All(branch.Enemies.Skip(1), joined => Assert.Equal((7, false), (joined.Hp, joined.HpRolled)));
    }

    [Fact]
    public void AnEnemysDeathBeforeTheAddFreesItsHp()
    {
        // The eye at 5 killed by a play is out of the fight (CombatManager removes the dead), so 5 is free again as the move adds: 5 or 6, a roll.
        var play = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, Hits = 1,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[1] = 6;
        SimState Board() => Fight(FogmogAdding(EyeOfRange(6), adds: 1), BoardEye(id: 1, maxHp: 5), BoardEye(id: 2, maxHp: 7));
        var killed = Assert.Single(SimEngine.Run(Board(), play).Branches);
        Assert.False(killed.Enemy(id: 1)!.Alive);
        Assert.True(killed.Enemy(id: 3)!.HpRolled);
        var untouched = Assert.Single(SimEngine.Run(Board()).Branches);
        Assert.Equal((6, false), (untouched.Enemy(id: 3)!.Hp, untouched.Enemy(id: 3)!.HpRolled));
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(30, 2)]
    public void ABotJoinsOnlyWhileTheFabricatorLivesThroughItsOwnStrike(int hp, int enemies)
    {
        // Fabricating Strike: its attack, then SpawnBot, which on v0.115.0 adds no bot once the Fabricator is dead (!base.Creature.IsDead, decision #760):
        // your Thorns (3) kills a 3-HP one on its own hit, so no bot joins; a 30-HP one lives and makes one, Zapbot or Stabbot.
        var fabricator = new SimEnemy
        {
            Id = 0, Name = "Fabricator", Monster = "Fabricator", Hp = hp, Hits = new() { 5 }, Intent = new List<IntentHit> { new(Base: 5) }, IntendsToAttack = true,
            Move = new SimAction[]
            {
                new MoveAttackAction(FirstHit: 0, Hits: 1),
                new WhenAction(new NotCondition(new CountCondition(SimCounted.MonsterAlive, SimCompare.Equal, Than: 0)), new SimAction[]
                {
                    new MovePickSpawnAction(new[] { Bot("Zapbot"), Bot("Stabbot") }, Field: "_lastSpawned", LastNow: null) { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) },
                }),
            },
        };
        var state = Fight(fabricator);
        state.You.Thorns = 3;
        var branches = SimEngine.Run(state).Branches;
        Assert.All(branches, branch => Assert.Equal((enemies, (string?)null), (branch.Enemies.Count, branch.Unmodelled)));
        Assert.Equal(1.0, branches.Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ABotWhoseClassIsARollMakesNoCandidatesMoveWhileStunnedOrGone()
    {
        // Each candidate's move stuns it (no move named: CreatureCmd.Stun's STUNNED move, the state log's last after it), so the turn after it makes its
        // stunned move, none of its candidates': no move of its that turn, then its candidates' again. Each candidate's move taking it out of the fight: none
        // after. The Biter's hits stay exact.
        var stuns = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = EveryTurn("ZAP", new List<IntentHit> { new(Base: 14) }, new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveStunAction()),
            ["Stabbot"] = EveryTurn("STAB", new List<IntentHit> { new(Base: 11) }, new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveStunAction()),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 3), rules: null, stuns);
        Assert.Equal(new[] { 14 }, projection.Of(turn: 0, enemyId: 2, move: "Zapbot:ZAP")!.Lands);
        Assert.Null(projection.Of(turn: 1, enemyId: 2, move: "Zapbot:ZAP"));
        Assert.Equal(new[] { 11 }, projection.Of(turn: 2, enemyId: 2, move: "Stabbot:STAB")!.Lands);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Lands);
        var flees = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = EveryTurn("FLEE", hits: null, new MoveEscapeAction(To: new[] { 2 })),
            ["Stabbot"] = EveryTurn("FLEE", hits: null, new MoveEscapeAction(To: new[] { 2 })),
        };
        projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, flees);
        Assert.NotNull(projection.Of(turn: 0, enemyId: 2, move: "Zapbot:FLEE"));
        Assert.Null(projection.Of(turn: 1, enemyId: 2, move: "Zapbot:FLEE"));
        Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Lands);
    }

    [Fact]
    public void ACandidateWhoseWeightsAskTheStateMakesTheTurnUnknown()
    {
        // A candidate's random pick weighted by what its lambdas ask of the state (IntentForecast.AsksTheState) can't be asked of a creature that's none of
        // its candidates for certain: the turn is unknown, with why.
        var counted = new CountCondition(SimCounted.MonsterHp, SimCompare.Greater, Than: 10);
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["PICK"] = new MoveNodeRandom("PICK", new[]
            {
                new RandomBranch("BITE", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1) { Ways = new (SimCondition, double)[] { (counted, 1), (new NotCondition(counted), 0) } },
                new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1),
            }),
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "PICK");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = AggroBotRules()["Zapbot"],
            ["Stabbot"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining);
        Assert.Contains("a Stabbot's move then can't be told", projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Unknown);
    }

    [Fact]
    public void TheFirstCandidateWhoseMoveCantBeToldSaysWhy()
    {
        // Neither candidate's rules read: the turn is unknown with the first one's reason.
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 2), rules: null, joining: new Dictionary<string, ProjectedRules>(StringComparer.Ordinal));
        var unknown = projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Unknown;
        Assert.NotNull(unknown);
        var first = Shared(Fabricator(lastNow: null)).ClassCandidates![0].Monster;
        Assert.Contains($"a {first}'s move then isn't read", unknown);
    }

    /// <summary>The bot a Fabricator's move adds, as the branches share it (Certain): its candidates in their order.</summary>
    private static SimEnemy Shared(SimEnemy fabricator)
    {
        var start = Fight(fabricator);
        return SimEngine.Certain(start, SimEngine.Run(start).Branches.ToList()).Enemy(id: 1)!;
    }

    [Fact]
    public void ACandidatesCertainMovesGoOnFromTheLastAndCountAmongItsMovesSoFar()
    {
        // Stabbot's Bite can't follow itself (MoveRepeat.CannotRepeat at its pick): its first move Bite (its initial state), then its pick can only be Rest,
        // certain, its chance the candidate's; then a pick of both. Zapbot's Zap every turn.
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["BITE"] = new MoveNodeMove("BITE", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeRandom("PICK", new[]
            {
                new RandomBranch("BITE", MoveRepeat.CannotRepeat, MaxTimes: 0, Cooldown: 0, Weight: 1),
                new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1),
            }),
            ["REST"] = new MoveNodeMove("REST", FollowUp: "PICK"),
        }, InitialId: "BITE");
        var joining = new Dictionary<string, ProjectedRules>(StringComparer.Ordinal)
        {
            ["Zapbot"] = AggroBotRules()["Zapbot"],
            ["Stabbot"] = ProjectedRules.Joining(graph, BiteThenRest()["EyeWithTeeth"].Moves),
        };
        var projection = SimEngine.Project(Fight(Fabricator(lastNow: null), Biter()), BiterJabs(turns: 3), rules: null, joining);
        Assert.Equal(new[] { 4 }, projection.Of(turn: 0, enemyId: 2, move: "Stabbot:BITE")!.Lands);
        Assert.NotNull(projection.Of(turn: 1, enemyId: 2, move: "Stabbot:REST"));
        Assert.Null(projection.Of(turn: 1, enemyId: 2, move: "Stabbot:BITE"));
        Assert.Equal(new[] { 14 }, projection.Of(turn: 1, enemyId: 2, move: "Zapbot:ZAP")!.Lands);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Lands);
    }

    [Fact]
    public void ABotWhoseClassIsARollHasNoNextMoveKnownOnceItRolls()
    {
        // Both bots join with BITE as their next move, so the watcher, rolling before the bot, reads it: BIG. The bot's move then is each candidate's, so
        // its next move after that isn't one known: what the watcher reads of it the turn after isn't known, and its forecast ends there.
        var bites = new SimSpawn[] { Bot("Zapbot") with { NextMoveId = "BITE" }, Bot("Stabbot") with { NextMoveId = "BITE" } };
        var fabricator = Fabricator(lastNow: null);
        fabricator.Move = new SimAction[] { new MovePickSpawnAction(bites, Field: "_lastSpawned", LastNow: null) };
        fabricator.NextMoveId = "FABRICATE_MOVE";
        var watcher = new SimEnemy { Id = 1, Name = "Watcher", Monster = "Watcher", Hp = 40, NextMoveId = "WAIT" };
        var projection = SimEngine.Project(Fight(fabricator, watcher), Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [1] = WatchingForBites()[0] }, AggroBotRules());
        Assert.Equal("BIG", Moves(projection, enemyId: 1));
    }
}
