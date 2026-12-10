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
}
