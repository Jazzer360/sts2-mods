using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decimillipede's revival, on the game's own segments (decision #431): a segment killed while another lives stays in the fight dead (Reattach's
/// ShouldCreatureBeRemovedFromCombatAfterDeath), its AfterDeath switching its move to its dead one (SetMoveImmediate(DeadState): nothing), then its
/// Reattach (ReattachMove: ReattachPower.DoReattach, a heal of its Reattach amount while another segment lives), made as its turn comes in the
/// enemy turn though it's dead (CombatManager.ExecuteEnemyTurn: every enemy in the fight takes its turn), the heal bringing it back.
/// </summary>
[Collection(GameFightCollection.Name)]
public class DecimillipedeTests
{
    /// <summary>A segment of class T in the fight with its Reattach (its AfterAddedToRoom's, which a fight built here doesn't run), its next move <paramref name="moveId"/>.</summary>
    private static Creature Segment<T>(GameFight fight, string moveId, bool dead = false) where T : DecimillipedeSegment
    {
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        ModelDb.Power<ReattachPower>().ToMutable().ApplyInternal(creature, amount: 25m);
        var move = (MoveState)monster.MoveStateMachine!.States[moveId];
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, move);
        monster.MoveStateMachine.ForceCurrentState(move);
        monster.MoveStateMachine.StateLog.Add(move);
        if (dead) creature.SetCurrentHpInternal(0);
        return creature;
    }

    private static GameFight Sturdy()
    {
        var fight = new GameFight();
        fight.Me.Creature.SetMaxHpInternal(999);
        fight.Me.Creature.SetCurrentHpInternal(999);
        return fight;
    }

    [Fact]
    public void ADeadSegmentsReattachHealsItAsItsTurnComes()
    {
        // The front segment dead on the board, its next move its Reattach; the others alive: the enemy turn brings it back at its Reattach amount.
        var fight = Sturdy();
        var front = Segment<DecimillipedeSegmentFront>(fight, "REATTACH_MOVE", dead: true);
        Segment<DecimillipedeSegmentMiddle>(fight, "WRITHE_MOVE");
        Segment<DecimillipedeSegmentBack>(fight, "BULK_MOVE");
        Assert.True(front.IsDead);
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(25, branch.Enemy(ids[front])!.Hp);
    }

    /// <summary>Its Reattach's isReviving, which its AfterDeath sets and its ShouldAllowHitting reads (a fight built here runs no death).</summary>
    private static void SetReviving(Creature segment, bool reviving)
    {
        var power = segment.GetPower<ReattachPower>()!;
        var data = typeof(MegaCrit.Sts2.Core.Models.PowerModel).GetField("_internalData", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(power)!;
        data.GetType().GetField("isReviving")!.SetValue(data, reviving);
    }

    private const string IsReviving = "ReattachPower.Data.isReviving";

    [Fact]
    public void ADeadSegmentsReattachEndsItsRevivingAsItHeals()
    {
        // DoReattach, on another segment living: isReviving = false (its ShouldAllowHitting lets hits and powers through again), then the heal. The board's
        // move builds both on the live fight's test (decision #749); every other segment dead, neither (the fight's over).
        foreach (var othersAlive in new[] { true, false })
        {
            var fight = Sturdy();
            var front = Segment<DecimillipedeSegmentFront>(fight, "REATTACH_MOVE", dead: true);
            SetReviving(front, reviving: true);
            var back = Segment<DecimillipedeSegmentBack>(fight, othersAlive ? "BULK_MOVE" : "REATTACH_MOVE", dead: !othersAlive);
            if (!othersAlive) SetReviving(back, reviving: true);
            var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
            Assert.Equal(1, state.Enemies.Single(enemy => enemy.Id == ids[front]).Fields[IsReviving]);
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.Unmodelled);
            var reattached = branch.Enemy(ids[front])!;
            Assert.Equal(othersAlive ? 0 : 1, reattached.Fields[IsReviving]);
            Assert.Equal(othersAlive ? 25 : 0, reattached.Hp);
        }
    }

    [Fact]
    public void ASegmentWhoseOthersAreAllDeadDoesntReattach()
    {
        // DoReattach heals only while another segment lives (!AreAllOtherSegmentsDead()): the front and middle dead, the back killed by the play, the
        // fight is over and none comes back.
        var fight = Sturdy();
        var front = Segment<DecimillipedeSegmentFront>(fight, "REATTACH_MOVE", dead: true);
        var middle = Segment<DecimillipedeSegmentMiddle>(fight, "REATTACH_MOVE", dead: true);
        var back = Segment<DecimillipedeSegmentBack>(fight, "BULK_MOVE");
        back.SetCurrentHpInternal(1);
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var strike = new SimPlay { Name = "Strike", TargetId = ids[back] };
        strike.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move) { Fixed = true }) { TargetId = ids[back] });
        var branch = Assert.Single(SimEngine.Run(state, strike).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.All(new[] { front, middle, back }, segment => Assert.False(branch.Enemy(ids[segment])!.Alive));
    }

    [Fact]
    public void ASegmentAPlayKillsWhileAnotherLivesSwitchesToItsDeadMove()
    {
        // Reattach's AfterDeath: killed while another segment lives, it stays in the fight dead, its next move its dead one (DEAD_MOVE, nothing), so its
        // Writhe doesn't land in the enemy turn; the others' moves do.
        var fight = Sturdy();
        var front = Segment<DecimillipedeSegmentFront>(fight, "WRITHE_MOVE");
        Segment<DecimillipedeSegmentMiddle>(fight, "CONSTRICT_MOVE");
        front.SetCurrentHpInternal(1);
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var strike = new SimPlay { Name = "Strike", TargetId = ids[front] };
        strike.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move) { Fixed = true }) { TargetId = ids[front] });
        var outcome = SimEngine.Run(state, strike);
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var killed = branch.Enemy(ids[front])!;
        Assert.False(killed.Alive);
        Assert.Equal("DEAD_MOVE", killed.NextMoveId);
    }
}
