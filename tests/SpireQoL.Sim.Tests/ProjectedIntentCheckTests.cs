using SpireQoL.Diagnostics;
using Xunit;
using Point = SpireQoL.Diagnostics.ProjectedIntentCheck.TurnPoint;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// When the intent check holds the projection's numbers to the game's intent (decision #869). #642: the Torch Head Amalgam's TACKLE_3_MOVE (16, its
/// Strength 4, on the Fool's Vulnerable) was projected at 30 and read at 22: the game rolls the move as BeforeSideTurnStart ends, with Conductor's
/// Baton's power (0.75 on powered attacks on you) still on until AfterSideTurnStart removes it, and the check read the intent there. The projection
/// reads it once your turn's start is over, as you see it on your turn.
/// </summary>
public class ProjectedIntentCheckTests
{
    private static ProjectedMove Tackle(int damage) => new("TACKLE_3_MOVE")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    [Fact]
    public void TheProjectionReadsTheIntentOnceYourTurnsStartIsOver()
    {
        // #642's board as the turn before ended: you Vulnerable and under Conductor's Baton's power, the Amalgam at Strength 4 with its tackle of 16 next.
        // ConductorsBatonPower.AfterSideTurnStart removes it as your turn starts, so the intent your turn shows is (16 + 4) × 1.5 = 30.
        var state = new SimState();
        state.You.Hp = 84;
        state.You.Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 95).With(PowerId.ConductorsBaton, amount: 1);
        var amalgam = new SimEnemy { Id = 0, Name = "TorchHeadAmalgam", Hp = 200, Intent = new List<IntentHit>(), IntendsToAttack = false };
        amalgam.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 4);
        state.Enemies.Add(amalgam);
        var hits = SimEngine.Project(state, new[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (Tackle(damage: 16), 1.0) }) } })
            .Of(turn: 0, enemyId: 0, move: "TACKLE_3_MOVE")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 30 }, hits.AtYourTurnStart);
    }

    [Fact]
    public void TheMoveIsHeldAtTheRollAndItsIntentOnceThePlayBegins()
    {
        // CombatManager.StartTurn: phase None through BeforeSideTurnStart, Start as each enemy's PrepareForNextTurn rolls (the move held there), the
        // block clear, the hand's draw and AfterSideTurnStart still to run; AutoPrePlay, then Play: the intent held to the projection's numbers there.
        Assert.False(ProjectedIntentCheck.MoveRolled(Point.NotRolled));
        Assert.True(ProjectedIntentCheck.MoveRolled(Point.Starting));
        Assert.False(ProjectedIntentCheck.IntentDue(Point.NotRolled));
        Assert.False(ProjectedIntentCheck.IntentDue(Point.Starting));
        Assert.False(ProjectedIntentCheck.IntentDue(Point.AutoPlaying));
        Assert.True(ProjectedIntentCheck.IntentDue(Point.Playing));
        Assert.True(ProjectedIntentCheck.IntentDue(Point.Ending));
    }

    [Fact]
    public void AnExtraTurnRollsNoMoveToHold()
    {
        // #650 (decision #888): the Terror Eel about to Crash (18 and its Vigor 6) as turn 3 ended, projected to Thrash after it; turn 4 began with the
        // Crash still its move and the Vigor still on it, since the enemies had no turn. An extra turn stays in its round (SwitchSides).
        Assert.False(ProjectedIntentCheck.EnemiesTurnCame(roundAtTurnEnd: 3, roundNow: 3));
        Assert.True(ProjectedIntentCheck.EnemiesTurnCame(roundAtTurnEnd: 3, roundNow: 4));
    }

    [Fact]
    public void WhatTheProjectionDoesntFollowBetweenTheRollAndThePlayIsNotChecked()
    {
        Assert.Equal(ProjectedIntentCheck.Hold.Compare, ProjectedIntentCheck.Held(enemyDiedSinceRoll: false, sameMove: true, cardPlayedSinceRoll: false));
        // A turn start's auto-play (History Course, Whispering Earring) or a drawn card played: one of your plays.
        Assert.Equal(ProjectedIntentCheck.Hold.CardPlayed, ProjectedIntentCheck.Held(enemyDiedSinceRoll: false, sameMove: true, cardPlayedSinceRoll: true));
        // A move set as your turn started (the Queen's Enrage once the Amalgam dies).
        Assert.Equal(ProjectedIntentCheck.Hold.MoveChanged, ProjectedIntentCheck.Held(enemyDiedSinceRoll: false, sameMove: false, cardPlayedSinceRoll: true));
        // A death: a projection works out none (decision #308), and it can set a move.
        Assert.Equal(ProjectedIntentCheck.Hold.EnemyDied, ProjectedIntentCheck.Held(enemyDiedSinceRoll: true, sameMove: false, cardPlayedSinceRoll: true));
    }

    [Fact]
    public void AnEnemysDeathOnYourTurnLeavesOutOnlyTheHitsItChanges()
    {
        // Decision #907: a death on your turn left every held move unchecked, the survivors' whose hits it couldn't change too.
        static ProjectedIntentCheck.LandingHold Held(bool itsEnemyDied = false, bool sameIntent = true, bool anotherDied = true, bool landsAsItReads = true) =>
            ProjectedIntentCheck.AtTurnEnd(itsEnemyDied, sameIntent, anotherDied, landsAsItReads);
        Assert.Equal(ProjectedIntentCheck.LandingHold.Compare, Held());
        Assert.Equal(ProjectedIntentCheck.LandingHold.Compare, Held(anotherDied: false, landsAsItReads: false));
        Assert.Equal(ProjectedIntentCheck.LandingHold.ItsEnemyDied, Held(itsEnemyDied: true, sameIntent: false));
        // Its intent counted the dead one's aura, or a play of yours changed it.
        Assert.Equal(ProjectedIntentCheck.LandingHold.IntentChanged, Held(sameIntent: false));
        // An ally's Strength before its hits (Lands above what its intent read) that the ally may not have lived to give.
        Assert.Equal(ProjectedIntentCheck.LandingHold.AnotherDied, Held(landsAsItReads: false));
    }

    [Fact]
    public void TheEnemiesThatDiedAreHeldToTheOnesTheProjectionHadDying()
    {
        // Decision #909: every death left the turn's projection unchecked.
        static ProjectedIntentCheck.DeathHold Deaths(int[] projected, int[] died) => ProjectedIntentCheck.Deaths(projected.ToHashSet(), died.ToHashSet());
        Assert.Equal(ProjectedIntentCheck.DeathHold.AsProjected, Deaths(projected: [], died: []));
        Assert.Equal(ProjectedIntentCheck.DeathHold.AsProjected, Deaths(projected: [1, 2], died: [2, 1]));
        Assert.Equal(ProjectedIntentCheck.DeathHold.AnotherDied, Deaths(projected: [1], died: [1, 2]));
        Assert.Equal(ProjectedIntentCheck.DeathHold.AnotherDied, Deaths(projected: [], died: [2]));
        // One it had dying for certain lives: a mismatch, whoever else died.
        Assert.Equal(ProjectedIntentCheck.DeathHold.OneLived, Deaths(projected: [1], died: []));
        Assert.Equal(ProjectedIntentCheck.DeathHold.OneLived, Deaths(projected: [1], died: [2]));
    }
}
