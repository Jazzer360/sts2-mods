using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A dead Illusion (Parafright, Eye with Teeth) lies in the fight until its Revive move: IllusionPower.AfterDeath sets that move (a heal back to its max HP,
/// no attack), ShouldCreatureBeRemovedFromCombatAfterDeath keeps it in the fight, and Hook.ShouldPowerBeRemovedOnDeath, asked of every listener in the fight
/// as Creature.RemoveAllPowersAfterDeath takes its powers, keeps what IllusionPower answers false for: every buff (Illusion itself, Minion, Strength) and
/// every debuff that is an ITemporaryPower (a Strength Down that gives back its Strength); any other debuff (Weak, Vulnerable, Poison) comes off. The game has
/// done that by the time a board is read, so the dead Illusion the adapter reads (SimEnemy.KeptDead, its move the heal) carries what its death left it:
/// its revive heals it, and its move after reads those powers (round 182, round 180's TRACKER item).
/// </summary>
public class IllusionReviveTests
{
    private const int MaxHp = 40;

    private static SimEnemy DeadParafright(PowerSet powers) => new()
    {
        Id = 0, Name = "Parafright", Monster = "Parafright", Hp = 0, MaxHp = MaxHp, StartedAlive = false, KeptDead = true, NextMoveId = "REVIVE_MOVE",
        Powers = powers, Move = new SimAction[] { new MoveHealAction(MaxHp, new[] { 0 }) },
    };

    private static readonly ProjectedMove Slam = new("SLAM_MOVE")
    {
        Intent = new[] { new IntentHit(Base: 10) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true,
    };

    private static Projection Project(PowerSet powers)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        state.Enemies.Add(DeadParafright(powers));
        // The Obscura, which summoned it, alive: with no main enemy left the fight would be over (the Parafright is a Minion).
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "The Obscura", Monster = "TheObscura", Hp = 120, MaxHp = 120 });
        // The enemy turn ending yours now makes the revive (its move on the board); its next turn (the projection's first), its follow-up, Slam.
        var turns = new IReadOnlyList<ProjectedChoice>[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (Slam, 1.0) }) } };
        return SimEngine.Project(state, turns);
    }

    [Fact]
    public void ARevivedIllusionHitsWithTheBuffsItsDeathLeftIt()
    {
        // Strength is a buff: IllusionPower keeps it through the death, so the Slam after the revive carries it.
        var projection = Project(PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1).With(PowerId.Strength, amount: 2));
        var slam = projection.Of(turn: 0, enemyId: 0, move: "SLAM_MOVE");
        Assert.NotNull(slam);
        Assert.Null(slam!.Unknown);
        Assert.Equal(new[] { 12 }, slam.Lands);
    }

    [Fact]
    public void ARevivedIllusionsWeakCameOffAsItDied()
    {
        // Weak is a debuff and no ITemporaryPower: it came off at the death, so the board after it has none and the Slam lands whole. Were it still
        // there (a board read before the death's removal, which the game never shows at your turn), it would cut the hit to 7.
        var withoutWeak = Project(PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1));
        Assert.Equal(new[] { 10 }, withoutWeak.Of(turn: 0, enemyId: 0, move: "SLAM_MOVE")!.Lands);
        var withWeak = Project(PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1).With(PowerId.Weak, amount: 2));
        Assert.Equal(new[] { 7 }, withWeak.Of(turn: 0, enemyId: 0, move: "SLAM_MOVE")!.Lands);
    }

    /// <summary>
    /// A living Parafright with the move its AfterDeath would set, as the adapter reads it (SetMoveStep.Made, decision #712): the revive move its Illusion
    /// makes, ReviveMove's steps (isReviving false, a heal of what it lacks of its max HP).
    /// </summary>
    private static SimEnemy LivingParafright(int hp, PowerSet powers) => new()
    {
        Id = 0, Name = "Parafright", Monster = "Parafright", Hp = hp, MaxHp = MaxHp, Hits = new() { 9 }, IntendsToAttack = true, NextMoveId = "SLAM_MOVE",
        CanTransitionAway = true, Powers = powers,
        SetMoves = new Dictionary<string, SimMove?>
        {
            ["REVIVE_MOVE"] = new SimMove(Array.Empty<int>(), new SimAction[]
            {
                new MovePowerFieldAction(PowerId.Illusion, "IllusionPower.Data.isReviving", Value: 0), new MoveHealAction(Amount: 0, To: new[] { 0 }) { ToMax = true },
            }) { Id = "REVIVE_MOVE" },
        },
    };

    private static SimPlay Strike(int damage)
    {
        var strike = new SimPlay { Name = "Strike", TargetId = 0 };
        strike.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move) { Fixed = true }) { TargetId = 0 });
        return strike;
    }

    private static SimState Board(SimEnemy parafright)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        state.Enemies.Add(parafright);
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "The Obscura", Monster = "TheObscura", Hp = 120, MaxHp = 120 });
        return state;
    }

    [Fact]
    public void AnIllusionKilledInAPlayRevivesToFullInTheEnemyTurn()
    {
        // IllusionPower.AfterDeath (read from its code) sets the revive move and ShouldCreatureBeRemovedFromCombatAfterDeath keeps it in the fight: it makes
        // that move as its turn comes, so it's back at 40, not out of the fight, and its Slam never lands. The Strike's overkill (5 HP, 11 dealt) is no
        // debt: a dead creature's HP stops at 0 (Creature.LoseHpInternal), and the heal is what it lacks from there.
        var powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1).With(PowerId.Strength, amount: 2).With(PowerId.Weak, amount: 2);
        var outcome = SimEngine.Run(Board(LivingParafright(hp: 5, powers)), Strike(damage: 11));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var revived = branch.Enemy(0)!;
        Assert.True(revived.Alive);
        Assert.Equal(MaxHp, revived.Hp);
        Assert.Equal("REVIVE_MOVE", revived.NextMoveId);
        Assert.Equal(0, outcome.TakenMax);
        // Its death kept its buffs (Illusion, Minion, Strength) and took its Weak (a debuff, no ITemporaryPower): none ticked down to 1.
        Assert.Equal(2, revived.Powers[PowerId.Strength]);
        Assert.True(revived.Powers.Has(PowerId.Illusion));
        Assert.True(revived.Powers.Has(PowerId.Minion));
        Assert.False(revived.Powers.Has(PowerId.Weak));
    }

    [Fact]
    public void AnIllusionNotKilledMakesItsOwnMove()
    {
        var powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1);
        var outcome = SimEngine.Run(Board(LivingParafright(hp: 20, powers)), Strike(damage: 11));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(9, branch.Enemy(0)!.Hp);
        Assert.Equal(9, outcome.TakenMax);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATeammateDyingBesideAnIllusionKeepsWhatItKeeps(bool illusion)
    {
        // Hook.ShouldPowerBeRemovedOnDeath is asked of every listener in the fight for each power of any creature dying, not only its own owner's:
        // beside a Parafright's Illusion a teammate's death keeps their buffs (Strength, Thorns) and their temporary debuffs (Piercing Wail, an
        // ITemporaryPower), and their Weak comes off; with no Illusion everything comes off. What stays goes on listening (CombatState.IterateHookListeners
        // asks every creature's powers; only a player's relics and cards are behind IsActiveForHooks).
        var state = Board(LivingParafright(hp: 20, illusion ? PowerSet.Empty.With(PowerId.Illusion, amount: 1) : PowerSet.Empty));
        state.Teammates.Add(new SimPlayer { Hp = 10, MaxHp = 60, HandCount = 0, Relics = RelicSet.Empty.With(RelicId.Kunai, amount: 0) });
        var teammate = Who.Teammate(teammateIndex: 0);
        state.Teammates[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: 3).With(PowerId.Thorns, amount: 2).With(PowerId.Weak, amount: 1)
            .With(PowerId.PiercingWail, amount: 4);
        SimEngine.KillPlayer(state, teammate, forced: true);
        Assert.Null(state.Unmodelled);
        var kept = state.Teammates[0].Powers;
        Assert.Equal(illusion ? 3 : 0, kept[PowerId.Strength]);
        Assert.Equal(illusion ? 2 : 0, kept[PowerId.Thorns]);
        Assert.Equal(illusion ? 4 : 0, kept[PowerId.PiercingWail]);
        Assert.False(kept.Has(PowerId.Weak));
        var listening = SimEngine.ListenerOrder(state).Where(listener => listener.Owner == teammate).Select(listener => listener.Name).ToList();
        Assert.Equal(illusion, listening.Contains("ThornsPower"));
        Assert.DoesNotContain("Kunai", listening);
    }
}
