using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A dead enemy kept in the fight (decision #431): every enemy in the fight takes its turn (CombatManager.ExecuteEnemyTurn), a dead one its powers
/// keep there (Reattach's ShouldCreatureBeRemovedFromCombatAfterDeath) too, and a heal brings it back (Creature.HealInternal). Reattach, read from its
/// code: a segment killed while another lives switches to its dead move (SetMoveImmediate(DeadState), not forced) and stays; the last one killed
/// ends the fight. DoReattach heals only while another creature of its side holding Reattach lives (MonsterSideAlive with its power).
/// </summary>
public class KeptDeadTests
{
    private static SimState Fight()
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        return state;
    }

    private static SimEnemy Segment(int id, string monster, int hp, params int[] hits)
    {
        var segment = new SimEnemy { Id = id, Name = "Decimillipede", Monster = monster, Hp = hp, MaxHp = 46, Hits = hits.ToList(), IntendsToAttack = hits.Length > 0 };
        segment.Powers = segment.Powers.With(PowerId.Reattach, amount: 25);
        return segment;
    }

    private static SimPlay Strike(int target)
    {
        var strike = new SimPlay { Name = "Strike", TargetId = target };
        strike.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move) { Fixed = true }) { TargetId = target });
        return strike;
    }

    [Fact]
    public void AKeptDeadEnemyMakesItsMoveAndItsHealBringsItBack()
    {
        foreach (var kept in new[] { true, false })
        {
            var state = Fight();
            var dead = Segment(id: 0, "DecimillipedeSegmentFront", hp: 0);
            (dead.StartedAlive, dead.KeptDead) = (false, kept);
            dead.Move = new SimAction[] { new MoveHealAction(Amount: 25, To: new[] { 0 }) };
            state.Enemies.Add(dead);
            state.Enemies.Add(Segment(id: 1, "DecimillipedeSegmentBack", hp: 40, hits: 6));
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.Unmodelled);
            // Kept, it heals back to its Reattach amount; not kept (removed as it died), it makes no move.
            Assert.Equal(kept ? 25 : 0, branch.Enemy(0)!.Hp);
        }
    }

    [Fact]
    public void ATestSubjectPoisonKillsAsTheirTurnStartsRespawnsThatTurn()
    {
        // Decision #932: PoisonPower.AfterSideTurnStart kills it before any enemy moves, its AfterDeath sets its Respawn, and CombatManager.ExecuteEnemyTurn
        // has every creature in the fight take its turn: it comes back the same turn. It made no attack: dead before acting all the same.
        foreach (var poison in new[] { 3, 1 })
        {
            var state = Fight();
            var subject = new SimEnemy { Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 2, MaxHp = 100, Hits = { 20 }, IntendsToAttack = true, NextMoveId = "BITE_MOVE" };
            subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1).With(PowerId.Poison, poison);
            subject.SetMoves = new Dictionary<string, SimMove?>
            {
                ["DeadState"] = new SimMove(Array.Empty<int>(), new SimAction[] { new MoveHealAction(Amount: 90, To: new[] { 0 }) }) { Id = "RESPAWN_MOVE" },
            };
            state.Enemies.Add(subject);
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.Unmodelled);
            Assert.Equal(poison >= 2 ? 90 : 1, branch.Enemy(0)!.Hp);
            Assert.Equal(poison >= 2 ? 80 : 60, branch.You.Hp);
            Assert.Equal(poison >= 2, branch.Enemy(0)!.DiedBeforeActing);
        }
    }

    [Fact]
    public void ATestSubjectYourThornsKillDuringItsAttackEndsThatAttackAndRespawnsNextTurn()
    {
        // Decision #935: its AfterDeath sets its next move (AdaptablePower: DeadState) while its attack's code still runs, and Gremlin Horn draws inside that
        // same hit: the attack goes on from where it was, never the move that took its place.
        var state = Fight();
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 2);
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, amount: 0);
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Energy"] = 1;
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Cards"] = 1;
        state.You.HandCount = 1;
        var subject = new SimEnemy { Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 2, MaxHp = 100, Hits = { 20, 20 }, IntendsToAttack = true, NextMoveId = "BITE_MOVE" };
        subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1);
        subject.Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 2) };
        subject.SetMoves = new Dictionary<string, SimMove?>
        {
            ["DeadState"] = new SimMove(Array.Empty<int>(), new SimAction[] { new MoveHealAction(Amount: 90, To: new[] { 0 }) }) { Id = "RESPAWN_MOVE" },
        };
        state.Enemies.Add(subject);
        foreach (var branch in SimEngine.Run(state).Branches)
        {
            Assert.Equal((0, true), (branch.Enemy(0)!.Hp, branch.Enemy(0)!.KeptDead));
            Assert.Equal(60, branch.You.Hp);
        }
    }

    [Fact]
    public void WhatAPoisonDeathGivesAnotherIsntClearedWithItsBlock()
    {
        // Decision #934: CombatManager.StartTurn clears the enemies' block (Creature.AfterTurnStart) before Hook.AfterSideTurnStart, where poison kills the
        // Crusher and CrabRagePower.AfterDeath gives the Rocket 99 block: your Thorns meet it that turn. What was left of its own is gone.
        var state = Fight();
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 5);
        var crusher = new SimEnemy { Id = 0, Name = "Crusher", Monster = "Crusher", Hp = 3, MaxHp = 200 };
        crusher.Powers = crusher.Powers.With(PowerId.Poison, amount: 4);
        var rocket = new SimEnemy { Id = 1, Name = "Rocket", Monster = "Rocket", Hp = 50, MaxHp = 190, Block = 7, Hits = { 10 }, IntendsToAttack = true };
        rocket.Powers = rocket.Powers.With(PowerId.CrabRage, amount: 1);
        state.Vars[$"1:{PowerId.CrabRage}:StrengthPower"] = 6;
        state.Vars[$"1:{PowerId.CrabRage}:Block"] = 99;
        state.Enemies.Add(crusher);
        state.Enemies.Add(rocket);
        var ended = Assert.Single(SimEngine.Run(state, play: null, work: null, theirBlockAsItEnds: true).Branches);
        Assert.Null(ended.Unmodelled);
        Assert.Equal((50, 94), (ended.Enemy(1)!.Hp, ended.Enemy(1)!.Block));
        // The outcome shown has the block your turn left it.
        Assert.Equal(7, Assert.Single(SimEngine.Run(state).Branches).Enemy(1)!.Block);
    }

    [Fact]
    public void ItsSidesLivingCountIsOfThoseHoldingThePower()
    {
        // MonsterSideAlive with a power: Reattach's other segments, the side's living creatures but itself holding Reattach.
        var state = Fight();
        state.Enemies.Add(Segment(id: 0, "DecimillipedeSegmentFront", hp: 0));
        state.Enemies.Add(Segment(id: 1, "DecimillipedeSegmentBack", hp: 0));
        state.Enemies.Add(new SimEnemy { Id = 2, Name = "Other", Monster = "Byrdonis", Hp = 30 });
        var noOtherAlive = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Equal, Than: 0) { ExcludingItself = true, Power = PowerId.Reattach };
        Assert.True(SimEngine.Holds(state, noOtherAlive, 0));
        state.Enemies[1].Hp = 10;
        Assert.False(SimEngine.Holds(state, noOtherAlive, 0));
        Assert.True(SimEngine.Holds(state, noOtherAlive, 1));
    }

    [Fact]
    public void ASegmentKilledWhileAnotherLivesSwitchesToItsDeadMoveAndStays()
    {
        // Reattach's AfterDeath: its next move its DeadState (nothing), unforced on its move that can transition away; kept in the fight dead, its
        // Writhe gone from the enemy turn, the other segment's hit lands.
        var state = Fight();
        var front = Segment(id: 0, "DecimillipedeSegmentFront", hp: 1, hits: new[] { 5, 5 });
        front.CanTransitionAway = true;
        front.SetMoves = new Dictionary<string, SimMove?> { ["DeadState"] = new SimMove(Array.Empty<int>(), Array.Empty<SimAction>()) { Id = "DEAD_MOVE", CanTransitionAway = true } };
        state.Enemies.Add(front);
        state.Enemies.Add(Segment(id: 1, "DecimillipedeSegmentBack", hp: 40, hits: 6));
        var outcome = SimEngine.Run(state, Strike(target: 0));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var killed = branch.Enemy(0)!;
        Assert.False(killed.Alive);
        Assert.True(killed.KeptDead);
        Assert.Equal("DEAD_MOVE", killed.NextMoveId);
        Assert.Equal(6, outcome.TakenMax);
    }

    /// <summary>
    /// The Test Subject killed by a play (decision #563): Adaptable, read from its code, keeps it in the fight (ShouldCreatureBeRemovedFromCombatAfterDeath
    /// false for its owner) and its AfterDeath sets its next move to its Respawn (TestSubject.TriggerDeadState's SetMoveImmediate(DeadState, forced));
    /// dead and kept, its Adaptable stays on it and answers ShouldStopCombatFromEnding true, so the fight goes on and the rest of the play runs (2.0.1's
    /// reports: a kill of it with an attack that also gains block, draws or exhausts was predicted as a fight won, the rest of the play skipped).
    /// Its Respawn has no attack: it's dead before acting.
    /// </summary>
    [Fact]
    public void ATestSubjectKilledByAPlayWaitsToRespawnAndTheFightGoesOn()
    {
        foreach (var adaptable in new[] { true, false })
        {
            var state = Fight();
            var subject = new SimEnemy { Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 5, MaxHp = 100, Hits = new List<int> { 8 }, IntendsToAttack = true, NextMoveId = "BITE_MOVE" };
            if (adaptable) subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1);
            subject.SetMoves = new Dictionary<string, SimMove?> { ["DeadState"] = new SimMove(Array.Empty<int>(), Actions: null) { Id = "RESPAWN_MOVE" } };
            state.Enemies.Add(subject);
            var strike = Strike(target: 0);
            strike.Body.Add(new GainBlockAction(Times: 1, Base: 7, SimProps.Move) { Fixed = true });
            var outcome = SimEngine.Run(state, strike);
            var branch = Assert.Single(outcome.Branches);
            Assert.Null(branch.Unmodelled);
            var killed = branch.Enemy(0)!;
            Assert.False(killed.Alive);
            Assert.Equal(adaptable, killed.KeptDead);
            Assert.Equal(adaptable ? "RESPAWN_MOVE" : "BITE_MOVE", killed.NextMoveId);
            // Held open, the block after the kill comes; with nothing holding it, the fight ended at the kill.
            Assert.Equal(adaptable ? 7 : 0, branch.BlockAtEnemyTurn);
            Assert.Equal(!adaptable, SimEngine.FightOver(branch));
            Assert.True(outcome.DeadInAll(enemyId: 0));
            Assert.Equal(0, outcome.TakenMax);
        }
    }

    /// <summary>
    /// Hook.ShouldPowerBeRemovedOnDeath asks every listener the fight holds (CombatState.IterateHookListeners), a dead enemy kept there among them: a dead
    /// Illusion lying in the fight (a Parafright waiting to revive) answers for any creature that dies (IllusionPower.ShouldPowerBeRemovedOnDeath doesn't
    /// test whose power it is): a buff stays, a debuff that isn't temporary comes off. So a Test Subject killed beside it, kept in the fight by its
    /// Adaptable, keeps its Strength and loses its Weak; with no Illusion in the fight, both come off.
    /// </summary>
    [Fact]
    public void ADeadIllusionInTheFightKeepsTheBuffsOfAnotherKeptDead()
    {
        foreach (var illusion in new[] { true, false })
        {
            var state = Fight();
            var subject = new SimEnemy { Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 5, MaxHp = 100, NextMoveId = "BITE_MOVE" };
            subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1).With(PowerId.Strength, amount: 3).With(PowerId.Weak, amount: 2);
            subject.SetMoves = new Dictionary<string, SimMove?> { ["DeadState"] = new SimMove(Array.Empty<int>(), Actions: null) { Id = "RESPAWN_MOVE" } };
            state.Enemies.Add(subject);
            if (illusion)
                state.Enemies.Add(new SimEnemy
                {
                    Id = 1, Name = "Parafright", Monster = "Parafright", Hp = 0, MaxHp = 40, StartedAlive = false, KeptDead = true, NextMoveId = "REVIVE_MOVE",
                    Powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1),
                });
            var branch = Assert.Single(SimEngine.Run(state, Strike(target: 0)).Branches);
            Assert.Null(branch.Unmodelled);
            var killed = branch.Enemy(0)!;
            Assert.True(killed.KeptDead);
            Assert.True(killed.Powers.Has(PowerId.Adaptable));
            Assert.Equal(illusion ? 3 : 0, killed.Powers[PowerId.Strength]);
            Assert.False(killed.Powers.Has(PowerId.Weak));
        }
    }

    /// <summary>
    /// 2.0.1's issues #584 and #585 (Thrumming Hatchet's 16 killing a Test Subject at 16 HP, Afterimage 1 on you): the fight held open by its Adaptable
    /// goes on, so the play's AfterCardPlayed runs and Afterimage gives its 1 block; 2.0.1 predicted none (the fight ended at the kill: fixed by decision
    /// #563 in 2.1.0). With nothing holding the fight open, no hook after the play runs.
    /// </summary>
    [Fact]
    public void AfterimageGivesItsBlockAfterAPlayKillsATestSubjectThatWaitsToRespawn()
    {
        foreach (var adaptable in new[] { true, false })
        {
            var state = Fight();
            state.You.Powers = state.You.Powers.With(PowerId.Afterimage, amount: 1);
            var subject = new SimEnemy { Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 6, MaxHp = 111, Hits = new List<int> { 60 }, IntendsToAttack = true, NextMoveId = "BITE_MOVE" };
            if (adaptable) subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1);
            subject.SetMoves = new Dictionary<string, SimMove?> { ["DeadState"] = new SimMove(Array.Empty<int>(), Actions: null) { Id = "RESPAWN_MOVE" } };
            state.Enemies.Add(subject);
            var branch = Assert.Single(SimEngine.Run(state, Strike(target: 0)).Branches);
            Assert.Null(branch.Unmodelled);
            Assert.False(branch.Enemy(0)!.Alive);
            Assert.Equal(adaptable ? 1 : 0, branch.BlockAtEnemyTurn);
        }
    }

    /// <summary>
    /// The Test Subject killed by your Thorns in the middle of its Multi Claw (the owner's Fool run, 2026-12-08: 18 HP, eleven hits of 6, Thorns 3; a
    /// crash in two searches): its Adaptable keeps it in the fight and its death sets its next move to its Respawn, which has no hits. The game's
    /// attack stops at a dead attacker (AttackCommand's loop: Attacker.IsDead, break), so the hits after its sixth deal nothing; the simulator read
    /// the next hit's number off the Respawn's empty hits before asking whether it was alive.
    /// </summary>
    [Fact]
    public void ATestSubjectYourThornsKillMidAttackStopsAttackingAndWaitsToRespawn()
    {
        foreach (var intent in new[] { false, true })
        {
            var state = Fight();
            state.You.Thorns = 3;
            var subject = new SimEnemy
            {
                Id = 0, Name = "Test Subject", Monster = "TestSubject", Hp = 18, MaxHp = 212, Hits = Enumerable.Repeat(6, 11).ToList(), IntendsToAttack = true,
                NextMoveId = "MULTI_CLAW_MOVE",
                Intent = intent ? Enumerable.Repeat(new IntentHit(Base: 6), 11).ToList() : null,
            };
            subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1);
            subject.SetMoves = new Dictionary<string, SimMove?> { ["DeadState"] = new SimMove(Array.Empty<int>(), Actions: null) { Id = "RESPAWN_MOVE" } };
            state.Enemies.Add(subject);
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.Unmodelled);
            var killed = branch.Enemy(0)!;
            Assert.False(killed.Alive);
            Assert.True(killed.KeptDead);
            Assert.Equal("RESPAWN_MOVE", killed.NextMoveId);
            // Six hits of 6 landed, the sixth's Thorns killing it; the other five never came.
            Assert.Equal(80 - 36, branch.You.Hp);
        }
    }

    [Fact]
    public void TheLastSegmentKilledEndsTheFightWithNothingUnknown()
    {
        // Every other segment dead: Reattach keeps it in the fight but sets no move (AreAllOtherSegmentsDead and its owner dead), and the fight is over.
        var state = Fight();
        var back = Segment(id: 1, "DecimillipedeSegmentBack", hp: 0);
        (back.StartedAlive, back.KeptDead) = (false, true);
        state.Enemies.Add(Segment(id: 0, "DecimillipedeSegmentFront", hp: 1, hits: 5));
        state.Enemies.Add(back);
        var branch = Assert.Single(SimEngine.Run(state, Strike(target: 0)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(0)!.Alive);
        Assert.False(branch.Enemy(0)!.KeptDead);
    }
}
