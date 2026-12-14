using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's stun of the enemy it's played at (CreatureCmd.Stun(cardPlay.Target): Whistle, decision #299): Creature.StunInternal makes its next move
/// the stunned move, so it doesn't act this enemy turn; on one that's dead (StunInternal's IsDead test), nothing. StunInternal sets that move with an
/// unforced MonsterModel.SetMoveImmediate, which changes nothing while the enemy's next move can't transition away (decision #829:
/// MoveState.CanTransitionAway, false for a move it must make once first and hasn't, the Waterfall Giant's About to Blow).
/// </summary>
public class CardStunTests
{
    private static SimPlay Whistle(int damage) => new()
    {
        Name = "Whistle", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0,
        Body = { ScriptBuilder.Attack(baseDamage: damage, mode: SimPlay.Target.Single), new StunTargetAction() },
    };

    /// <summary>Two attacking enemies whose next moves can transition away, as the adapter reads them (SimEnemy.CanTransitionAway).</summary>
    private static SimState Fight(bool? canTransitionAway = true) => new()
    {
        Enemies =
        {
            new SimEnemy { Id = 0, Name = "E0", Hp = 30, Hits = new() { 8 }, IntendsToAttack = true, CanTransitionAway = canTransitionAway },
            new SimEnemy { Id = 1, Name = "E1", Hp = 30, Hits = new() { 5 }, IntendsToAttack = true, CanTransitionAway = true },
        },
    };

    [Fact]
    public void TheEnemyItsPlayedAtDoesntAct()
    {
        var outcome = SimEngine.Run(Fight(), Whistle(damage: 3));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.True(branch.Enemy(id: 0)!.Stunned);
        Assert.False(branch.Enemy(id: 1)!.Stunned);
        Assert.Equal(5, outcome.TakenMax); // only the other enemy's hit
    }

    [Fact]
    public void ADeadEnemyIsntStunned()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(), Whistle(damage: 40)).Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.False(branch.Enemy(id: 0)!.Stunned);
    }

    [Fact]
    public void AnEnemyWhoseNextMoveCantTransitionAwayIsntStunned()
    {
        // Its next move must be made once first (MoveState.MustPerformOnceBeforeTransitioning, not yet made): the stun's SetMoveImmediate changes
        // nothing, so it makes that move, its hit landing with the other's. Certain: no unknown branch.
        var outcome = SimEngine.Run(Fight(canTransitionAway: false), Whistle(damage: 3));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(id: 0)!.Stunned);
        Assert.Equal(13, outcome.TakenMax);
    }

    [Fact]
    public void ANextMoveNotKnownToTransitionAwayMakesTheStunUnknown()
    {
        // Not read (a state written without it): the stun is followed, the branch unknown with why, never exact.
        var branch = Assert.Single(SimEngine.Run(Fight(canTransitionAway: null), Whistle(damage: 3)).Branches);
        Assert.Equal(SimEngine.StunNotKnown("E0"), branch.Unmodelled);
        Assert.True(branch.Enemy(id: 0)!.Stunned);
    }

    [Fact]
    public void AStunnedMoveNotYetMadeCantTransitionAway()
    {
        // Creature.StunInternal's STUNNED move is one it must make once first: until its turn, another stun or an unforced switch changes nothing.
        var branch = Assert.Single(SimEngine.Run(Fight(), new SimPlay
        {
            Name = "Whistle", TargetId = 0, Body = { new StunTargetAction() },
        }).Branches);
        // Its stunned move made in the enemy turn, it can transition away again.
        Assert.True(branch.Enemy(id: 0)!.Stunned);
        Assert.True(branch.Enemy(id: 0)!.StunMade);
        Assert.True(branch.Enemy(id: 0)!.CanTransitionAway);
        var stunned = Fight();
        SimEngine.Stun(stunned.Enemies[0]);
        Assert.False(stunned.Enemies[0].CanTransitionAway);
    }

    [Fact]
    public void AStunnedEnemysNextMoveIsTheStunnedOne()
    {
        // Creature.StunInternal's move is "STUNNED" on both branches (StunnedMoveTests), whatever its code: a teammate's rules that ask its side's next
        // moves (Queen's: SimCounted.SideNextMove) are answered, where the id was left unread (decision #832). Its own move named before is no longer.
        var callIt = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "CALL", ExcludingItself = true };
        var fight = Fight();
        fight.Enemies[0].NextMoveId = "CALL";
        fight.Enemies[1].NextMoveId = "STRIKE";
        Assert.True(SimEngine.Holds(fight, callIt, monster: 1));
        var branch = Assert.Single(SimEngine.Run(fight, Whistle(damage: 3)).Branches);
        Assert.Equal(SimEngine.StunnedMoveId, branch.Enemy(id: 0)!.NextMoveId);
        Assert.False(SimEngine.Holds(branch, callIt, monster: 1));
        // A stun that doesn't take (its next move must be made first) leaves its next move as it was.
        var held = Fight(canTransitionAway: false);
        held.Enemies[0].NextMoveId = "CALL";
        Assert.Equal("CALL", Assert.Single(SimEngine.Run(held, Whistle(damage: 3)).Branches).Enemy(id: 0)!.NextMoveId);
    }
}
