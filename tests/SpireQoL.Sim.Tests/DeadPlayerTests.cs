using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A dead player is out of the fight as CreatureCmd.Kill puts them out (both branches): after Hook.AfterDeath, their powers come off
/// (Creature.RemoveAllPowersAfterDeath), each told its AfterRemoved; their Osty is killed; their relics, potions, cards and the powers left stop
/// listening (Player.DeactivateHooks: CombatState.IterateHookListeners skips a player whose IsActiveForHooks is false). On beta, one killed during
/// their own attack (Creature.IsAttacking) keeps their powers and listens until the attack is over (AttackCommand.Execute takes them off then);
/// an attack stops hitting once its attacker is dead (AttackCommand's loop). A death held back (Fairy in a Bottle, Lizard Tail) is told with
/// wasRemovalPrevented true (CreatureCmd.Kill's other path) and puts no one out.
/// </summary>
public class DeadPlayerTests
{
    private static SimEnemy Attacker(int id, int hp, int hit, int teammates) => new()
    {
        Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true,
        TeammateHits = Enumerable.Range(0, teammates).Select(_ => new List<int> { hit }).ToList(),
    };

    private static SimState Board(int teammates, params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 40;
        state.You.MaxHp = 70;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0 });
        state.Enemies.AddRange(enemies);
        return state;
    }

    [Fact]
    public void YourThornsStopOnceYouDie()
    {
        // The first enemy's 10 kills you (5 HP; your Thorns hits it back first). The second enemy's hit reaches your living teammate only, and your
        // Thorns went with you: it keeps its 20 HP.
        var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 10, teammates: 1), Attacker(id: 2, hp: 20, hit: 3, teammates: 1));
        state.You.Hp = 5;
        state.You.Thorns = 6;
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.You.Died);
        Assert.Equal(44, after.Enemy(id: 1)!.Hp);
        Assert.Equal(20, after.Enemy(id: 2)!.Hp);
        Assert.False(after.You.Powers.Has(PowerId.Thorns));
    }

    private static SimEnemy TwoHits(int id, int hp, int hit, int teammates) => new()
    {
        Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit, hit }, Intent = new List<IntentHit> { new(Base: hit), new(Base: hit) }, IntendsToAttack = true,
        TeammateHits = Enumerable.Range(0, teammates).Select(_ => new List<int> { hit, hit }).ToList(),
    };

    [Fact]
    public void AnAttackAfterYourDeathHitsTheLivingOnly()
    {
        // AttackCommand's hits go to the living (GetPossibleTargets().Where(c => c.IsAlive)), and CreatureCmd.Damage skips a dead target. Its first
        // hit kills you (5 HP) and your teammate's 20 block takes both of theirs: only the first hit got HP through, so Suck (its AfterAttack: Strength
        // for each hit with unblocked damage) gives 1 Strength, not 2.
        var state = Board(teammates: 1, TwoHits(id: 1, hp: 50, hit: 10, teammates: 1));
        state.You.Hp = 5;
        state.Teammates[0].Block = 20;
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Suck, amount: 1);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.You.Died);
        Assert.Equal(1, after.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(40, after.Teammates[0].Hp);
    }

    [Fact]
    public void YourIncomingDamageStillCountsTheHitsAfterYourDeath()
    {
        // What Incoming Damage shows for you on a turn you die is as it was: every hit counted on you, through what you had (your block), though the
        // game no longer hits you once you're dead and a teammate lives.
        var state = Board(teammates: 1, TwoHits(id: 1, hp: 50, hit: 10, teammates: 1));
        state.You.Hp = 5;
        state.You.Block = 3;
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.You.Died);
        Assert.Equal(20, after.You.Incoming);
        Assert.Equal(17, after.You.Taken);
    }

    [Fact]
    public void TheLastPlayersDeathLosesTheFightAndPutsNoOneOut()
    {
        // With every player dead the fight is lost (CombatManager.LoseCombat): the simulation follows nothing of the game's past it, and counts what
        // would land on you after, through what you had (your Thorns still answers the second enemy's hit).
        var state = Board(teammates: 0, Attacker(id: 1, hp: 50, hit: 10, teammates: 0), Attacker(id: 2, hp: 20, hit: 3, teammates: 0));
        state.You.Hp = 5;
        state.You.Thorns = 6;
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.You.Died);
        Assert.Equal(13, after.You.Taken);
        Assert.Equal(14, after.Enemy(id: 2)!.Hp);
        Assert.True(after.You.Powers.Has(PowerId.Thorns));
    }

    [Fact]
    public void ACoveredTeammatesDeathTakesThemOffYourIntercept()
    {
        // You cover teammate 0. Their death takes their powers off, each told its AfterRemoved: Covered's takes them off your Intercept's list, and
        // your Intercept goes once it covers no one (InterceptPower.IsCovering).
        var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 4, teammates: 1));
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        SimEngine.KillPlayer(state, Who.Teammate(teammateIndex: 0), forced: true);
        Assert.Null(state.Unmodelled);
        Assert.Equal(0, state.Teammates[0].Powers.Count);
        Assert.Equal(0, SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoveredCount]);
        Assert.False(state.You.Powers.Has(PowerId.Intercept));
    }

    [Fact]
    public void ADeadPlayersRelicsAndPowersStopListening()
    {
        var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 4, teammates: 1));
        var teammate = Who.Teammate(teammateIndex: 0);
        state.Teammates[0].Relics = state.Teammates[0].Relics.With(RelicId.HandDrill, amount: 0);
        state.Teammates[0].Thorns = 3;
        Assert.Contains(SimEngine.ListenerOrder(state), listener => listener.Owner == teammate);
        SimEngine.KillPlayer(state, teammate, forced: true);
        Assert.DoesNotContain(SimEngine.ListenerOrder(state), listener => listener.Owner == teammate);
        Assert.DoesNotContain(SimEngine.Listeners(state), listener => listener.Owner == teammate);
    }

    [Fact]
    public void TheirOstyDiesWithThem()
    {
        // CreatureCmd.Kill of a player: if (player.IsOstyAlive) Kill(player.Osty, force).
        var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 4, teammates: 1));
        state.Teammates[0].OstyHp = 12;
        state.Teammates[0].OstyShields = true;
        state.Teammates[0].OstyPowers = state.Teammates[0].OstyPowers.With(PowerId.DieForYou, amount: 1);
        SimEngine.KillPlayer(state, Who.Teammate(teammateIndex: 0), forced: true);
        Assert.Equal(0, state.Teammates[0].OstyHp);
    }

    [Fact]
    public void OnBetaOneKilledDuringTheirOwnAttackKeepsTheirPowersToItsEnd()
    {
        // Beta's CreatureCmd.Kill leaves the powers and the hooks of a creature that IsAttacking; AttackCommand.Execute takes them off once the attack
        // is over. Main's Kill takes them as it dies (MainRule.PowersGoAtDeath).
        foreach (var main in new[] { false, true })
        {
            var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 4, teammates: 1));
            if (main) state.MainRules |= MainRule.PowersGoAtDeath;
            state.You.Thorns = 3;
            state.AttackingPlayer = Who.You;
            SimEngine.KillPlayer(state, Who.You, forced: true);
            Assert.Equal(!main, state.You.Powers.Has(PowerId.Thorns));
            Assert.Equal(!main, SimEngine.Listeners(state).Any(listener => listener.Owner == Who.You));
            SimEngine.AttackOver(state);
            Assert.False(state.You.Powers.Has(PowerId.Thorns));
            Assert.DoesNotContain(SimEngine.Listeners(state), listener => listener.Owner == Who.You);
        }
    }

    [Fact]
    public void AnAttackStopsHittingOnceItsAttackerIsDead()
    {
        // AttackCommand's loop: if (Attacker.IsDead) break. Your first hit meets the enemy's Thorns, which kills you: the second never lands.
        var state = Board(teammates: 0, Attacker(id: 0, hp: 50, hit: 4, teammates: 0));
        state.You.Hp = 3;
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Thorns, amount: 5);
        var strike = new SimPlay { Name = "Twin Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0, HitDamage = { [0] = 5 }, Hits = 2 };
        SimEngine.ApplyPlayTo(state, strike, out var after, out _);
        var branch = Assert.Single(after);
        Assert.True(branch.You.Died);
        Assert.Equal(45, branch.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ADeathHeldBackIsToldAsPrevented()
    {
        // CreatureCmd.Kill's other path: Hook.AfterDeath(wasRemovalPrevented: true), then AfterPreventingDeath. A power whose AfterDeath gains block only
        // when the removal was prevented hears it; the player stays in the fight with their powers.
        var model = new ReadModel(new ModelSpec("TestPreventedPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterDeath, new HookStep[] { new GainBlockStep(new HookConstant(5m), new HookConstant(0m)) { When = new HookFactValue(HookFact.RemovalPrevented) } }),
        }));
        var state = Board(teammates: 0, Attacker(id: 1, hp: 50, hit: 4, teammates: 0));
        model.AfterDeath(state, Who.You, Who.You, removalPrevented: false);
        Assert.Equal(0, state.You.Block);
        model.AfterDeath(state, Who.You, Who.You, removalPrevented: true);
        Assert.Equal(5, state.You.Block);

        var saved = Board(teammates: 0, Attacker(id: 1, hp: 50, hit: 10, teammates: 0));
        saved.You.Hp = 5;
        saved.You.Fairies = 1;
        saved.You.FairyHeal = 20;
        saved.You.Thorns = 2;
        var after = Assert.Single(SimEngine.Run(saved).Branches);
        Assert.False(after.You.Died);
        Assert.True(after.You.Powers.Has(PowerId.Thorns));
        Assert.Contains(SimEngine.Listeners(after), listener => listener.Owner == Who.You);
    }

    [Fact]
    public void ADeathHeldBackHealsOnlyOnceTheHitIsOver()
    {
        // CreatureCmd.Damage applies the result and tells its hooks (Hook.AfterCurrentHpChanged), then kills the dead (CreatureCmd.Kill): a death held
        // back is told to AfterDeath(wasRemovalPrevented: true), then Fairy in a Bottle heals (its AfterPreventingDeath). At 30 of 41 HP, Red Skull's
        // threshold 20.5: the hit takes you to 0, below it (its Strength, and it acts), then the heal of 25 takes you past it (the Strength goes).
        foreach (var teammates in new[] { 0, 1 })
        {
            var state = Board(teammates, Attacker(id: 1, hp: 50, hit: 40, teammates));
            state.You.Hp = 30;
            state.You.MaxHp = 41;
            state.You.Fairies = 1;
            state.You.FairyHeal = 25;
            state.You.Relics = state.You.Relics.With(RelicId.RedSkull, amount: 0);
            state.Vars[$"{Who.You}:{RelicId.RedSkull.Name}:HpThreshold"] = 50;
            state.Vars[$"{Who.You}:{RelicId.RedSkull.Name}:StrengthPower"] = 3;
            var outcome = SimEngine.Run(state);
            var after = Assert.Single(outcome.Branches);
            Assert.False(after.You.Died);
            Assert.Equal(25, after.You.Hp);
            Assert.True(outcome.ActedInAny(RelicId.RedSkull.Name, owner: Who.You));
            Assert.False(after.You.Powers.Has(PowerId.Strength));
        }
    }

    [Fact]
    public void OstysAttackStopsOnceHeIsDead()
    {
        // AttackCommand's loop: if (Attacker.IsDead) break, Osty the attacker (DamageCmd.Attack(...).FromOsty). His first hit meets the enemy's Thorns,
        // which kills him (3 HP): the second never lands.
        var state = Board(teammates: 0, Attacker(id: 0, hp: 50, hit: 4, teammates: 0));
        state.You.OstyHp = 3;
        state.You.OstyMaxHp = 3;
        state.You.OstyShields = true;
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Thorns, amount: 5);
        var poke = new SimPlay { Name = "Poke", IsAttack = true, ByOsty = true, HitTarget = SimPlay.Target.Single, TargetId = 0, HitDamage = { [0] = 5 }, Hits = 2 };
        SimEngine.ApplyPlayTo(state, poke, out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(0, branch.You.OstyHp);
        Assert.Equal(45, branch.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void YouDeadOnTheBoardAreOutOfTheFight()
    {
        // You died before this turn and your teammate plays on (2.0.1's reports #507, #514): the game put you out (Player.IsActiveForHooks false), and the
        // enemies hit only the living. Read so (SimPlayer.ReadOnTheBoard), the enemy's two hits reach your teammate alone: their 20 block takes both, so
        // Suck (Strength for each hit with HP through) gives none. Read alive at 0 HP, as before, a hit on you got HP through and gave it Strength.
        static SimState Read(bool outOfTheFight)
        {
            var state = Board(teammates: 1, TwoHits(id: 1, hp: 50, hit: 10, teammates: 1));
            state.You.Hp = 0;
            state.You.ReadOnTheBoard(activeForHooks: !outOfTheFight, alive: false);
            state.Teammates[0].Block = 20;
            state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Suck, amount: 1);
            return Assert.Single(SimEngine.Run(state).Branches);
        }
        var after = Read(outOfTheFight: true);
        Assert.True(after.You.Died);
        Assert.False(after.Enemy(id: 1)!.Powers.Has(PowerId.Strength));
        Assert.Equal(40, after.Teammates[0].Hp);
        Assert.Equal(0, after.Teammates[0].Taken);
        Assert.True(Read(outOfTheFight: false).Enemy(id: 1)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void ATeammateDeadOnTheBoardTakesNoHits()
    {
        // A teammate dead before this turn, you alive: their Incoming Damage is nothing (the game hits only the living), and the forecast audit holds their
        // HP lost to 0, where it counted the hits as landing on them at 0 HP.
        var state = Board(teammates: 1, Attacker(id: 1, hp: 50, hit: 10, teammates: 1));
        state.Teammates[0].Hp = 0;
        state.Teammates[0].ReadOnTheBoard(activeForHooks: false, alive: false);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(0, after.Teammates[0].Taken);
        Assert.Equal(0, after.Teammates[0].Incoming);
        Assert.Equal(10, after.You.Taken);
        Assert.False(after.You.Died);
    }

    [Fact]
    public void APlayerIsReadOutOfTheFightOnlyOnceTheGamePutThemOut()
    {
        // CreatureCmd.Kill: HP 0 first, then Hook.ShouldDie; only a death nothing holds back reaches DeactivateHooks. Through the frames at 0 HP before
        // Lizard Tail's or Fairy in a Bottle's heal the player's hooks are on: they're read alive, their death not yet decided.
        var holdingBack = new SimPlayer { Hp = 0 };
        holdingBack.ReadOnTheBoard(activeForHooks: true, alive: false);
        Assert.False(holdingBack.Died);
        Assert.False(holdingBack.HooksDeactivated);
        var dead = new SimPlayer { Hp = 0 };
        dead.ReadOnTheBoard(activeForHooks: false, alive: false);
        Assert.True(dead.Died);
        Assert.True(dead.DeathTold);
        Assert.True(dead.HooksDeactivated);
        var living = new SimPlayer { Hp = 30 };
        living.ReadOnTheBoard(activeForHooks: true, alive: true);
        Assert.False(living.Died);
        Assert.False(living.HooksDeactivated);
    }
}
