using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Attacks Osty makes for your cards (DamageCmd.Attack(...).FromOsty: Bone Shards, Poke, Squeeze...): enemy Thorns hits the
/// dealer, Osty, not you; your Envenom (EnvenomPower.AfterDamageGiven: you as the dealer) doesn't apply; the enemy reacts
/// as to any card hit (Curl Up, Slippery).
/// </summary>
public class SimOstyAttackTests
{
    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hits.ToList() };

    private static SimPlay Poke(int target, int damage, bool byOsty) => new()
    {
        Name = "Poke", HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1, HitDamage = { [target] = damage }, ByOsty = byOsty,
    };

    [Fact]
    public void ThornsHitsOstyNotYou()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.Enemies[0].Thorns = 3;
        state.You.WithOsty(hp: 10);
        SimEngine.ApplyPlayTo(state, Poke(target: 1, damage: 6, byOsty: true), out var branches, out _);
        Assert.All(branches, branch =>
        {
            Assert.Equal(24, branch.Enemy(id: 1)!.Hp);
            Assert.Equal(7, branch.You.OstyHp);
            Assert.Equal(0, branch.Taken);
        });
        // Your own attack takes the Thorns yourself.
        SimEngine.ApplyPlayTo(state, Poke(target: 1, damage: 6, byOsty: false), out var mine, out _);
        Assert.All(mine, branch => Assert.Equal(3, branch.Taken));
    }

    [Fact]
    public void ThornsOnOstyMeetsYourBlockFirst()
    {
        // CreatureCmd.GetDamageResults (v0.114.0; main's Damage the same): a pet's damage is blocked by its owner's block
        // (target.PetOwner?.Creature ?? target), the blockRedirect result. Thorns 3 on Osty's hit with your 2 block: your block goes, Osty loses 1.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.Enemies[0].Thorns = 3;
        state.You.WithOsty(hp: 10);
        state.You.Block = 2;
        SimEngine.ApplyPlayTo(state, Poke(target: 1, damage: 6, byOsty: true), out var branches, out _);
        Assert.All(branches, branch =>
        {
            Assert.Equal(9, branch.You.OstyHp);
            Assert.Equal(0, branch.You.Block);
            Assert.Equal(0, branch.Taken);
        });
    }

    [Fact]
    public void OstysTakenHitIsToldToTheDamageHooksAndTheLog()
    {
        // CreatureCmd.Damage's results loop: Osty's result (the unblocked redirect) is in the fight's log (DamageReceivedEntry: its receiver Osty)
        // and told to AfterDamageGiven and AfterDamageReceived. The player's own entry is there too, with nothing lost.
        var ostys = new HistoryQuery(HistoryKind.DamageReceived, HistoryScope.ThisTurn, HistoryWhose.OwnersOsty);
        var yours = new HistoryQuery(HistoryKind.DamageReceived, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.Unblocked };
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 30, Hits = { 4 } } }, History = new[] { ostys, yours } };
        state.You.WithOsty(hp: 10);
        var branch = SimEngine.Run(state).Worst;
        Assert.Equal(4, branch.OstyTaken);
        Assert.Equal(1, branch.You.Turn[ostys.Key]);
        Assert.Equal(0, branch.You.Turn[yours.Key]);
    }

    [Fact]
    public void APowerOnOstyLandsOnHim()
    {
        // A hook told of Osty's result may act on its hit target (MonarchsGazePower.AfterDamageGiven: PowerCmd.Apply on him): it lands in his own
        // powers, never yours.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.You.WithOsty(hp: 5);
        Assert.True(SimEngine.ApplyPower(state, applier: 1, target: Who.YourOsty, PowerId.Weak, amount: 1, debuff: true));
        Assert.Equal(1, state.You.OstyPowers[PowerId.Weak]);
        Assert.False(state.You.Powers.Has(PowerId.Weak));
        Assert.Null(state.Unmodelled);
    }

    [Fact]
    public void ADeadOstyReceivesNoPower()
    {
        // Creature.CanReceivePowers: Die For You's ShouldAllowHitting (read from its code) says no for a dead creature, his own Osty included.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.You.WithOsty(hp: 0);
        Assert.False(SimEngine.ApplyPower(state, applier: 1, target: Who.YourOsty, PowerId.Weak, amount: 1, debuff: true));
        Assert.False(state.You.OstyPowers.Has(PowerId.Weak));
    }

    [Fact]
    public void OstysOwnStrengthIsInHisHits()
    {
        // His powers are listeners at his place: StrengthPower.ModifyDamageAdditive adds his own Strength to the hits he deals (dealer == base.Owner),
        // where the adapter's captured terms leave out a modelled class.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.You.WithOsty(hp: 5);
        state.You.OstyPowers = state.You.OstyPowers.With(PowerId.Strength, 3);
        var poke = new SimPlay { Name = "Poke", TargetId = 1, HandCard = 0, HandDelta = 0 };
        poke.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6m, SimProps.Move)) { ByOsty = true });
        SimEngine.ApplyPlayTo(state, poke, out var branches, out _);
        Assert.All(branches, branch => Assert.Equal(21, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void OstysPowersComeOffAtHisDeathButDieForYou()
    {
        // Creature.RemoveAllPowersAfterDeath keeps what stays on him (DieForYouPower.ShouldPowerBeRemovedAfterOwnerDeath: false), and Die For You keeps
        // him in the fight (ShouldCreatureBeRemovedFromCombatAfterDeath: false for its owner): a later summon revives him.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = { 9 } } } };
        state.You.WithOsty(hp: 4);
        state.You.OstyPowers = state.You.OstyPowers.With(PowerId.Strength, 2);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(0, branch.You.OstyHp);
        Assert.True(branch.You.OstyShields);
        Assert.True(branch.You.OstyPowers.Has(PowerId.DieForYou));
        Assert.False(branch.You.OstyPowers.Has(PowerId.Strength));
    }

    [Fact]
    public void YourEnvenomDoesntApply()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.You.Envenom = 2;
        SimEngine.ApplyPlayTo(state, Poke(target: 1, damage: 6, byOsty: true), out var branches, out _);
        Assert.All(branches, branch => Assert.Equal(0, SimEngine.PoisonPreview(branch, creature: 1)));
    }

    [Fact]
    public void SlipperyReactsToOstysHit()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        state.Enemies[0].Slippery = 1;
        Assert.True(SimEngine.Run(state, Poke(target: 1, damage: 6, byOsty: true)).ActedInAny(PowerId.Slippery.Name, owner: 1));
    }

    [Fact]
    public void NecroMasteryHitsEveryEnemyThroughBlockWhenOstyDies()
    {
        // Bone Shards kills Osty at 4 HP with Necro Mastery 2: 8 unblockable damage to every enemy.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30), Enemy(id: 2, hp: 5) } };
        state.Enemies[0].Block = 20;
        state.You.WithOsty(hp: 4);
        state.You.Powers = state.You.Powers.With(PowerId.NecroMastery, amount: 2);
        var play = new SimPlay { Name = "BoneShards", KillsOsty = true };
        SimEngine.ApplyPlayTo(state, play, out var branches, out _);
        Assert.All(branches, branch =>
        {
            Assert.Equal(22, branch.Enemy(id: 1)!.Hp);
            Assert.Equal(20, branch.Enemy(id: 1)!.Block);
            Assert.False(branch.Enemy(id: 2)!.Alive);
        });
    }

    [Fact]
    public void SicEmSummonsWhenOstyDamagesItsEnemyNotWhenYouDo()
    {
        // SicEmPower.AfterDamageGiven (a dev-mode report: High Five's Osty hit on a Thieving Hopper with Sic 'Em 4 summoned 4).
        // Read from its code: dealer.Monster is Osty, its pet owner your applier (its Data, as the adapter reads it), target == base.Owner:
        // OstyCmd.Summon(dealer.PetOwner, base.Amount), so Osty has the 4 HP more by the enemy turn.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30), Enemy(id: 2, hp: 30) } };
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.SicEm, amount: 4, data: DataCreature.Of(Who.You));
        state.You.WithOsty(hp: 5);
        SimEngine.ApplyPlayTo(state, Poke(target: 1, damage: 6, byOsty: true), out var summoned, out _);
        Assert.All(summoned, branch => Assert.Equal(9, branch.You.OstyHp));
        var byOsty = SimEngine.Run(state, Poke(target: 1, damage: 6, byOsty: true));
        Assert.All(byOsty.Branches, branch => { Assert.Equal(1, branch.Fired["SicEmPower"]); Assert.Equal(4, branch.Fired.DataOf("SicEmPower")); });
        // Your own hit on it, and Osty's on another enemy: nothing.
        Assert.All(SimEngine.Run(state, Poke(target: 1, damage: 6, byOsty: false)).Branches, branch => Assert.False(branch.Fired.Has("SicEmPower")));
        Assert.All(SimEngine.Run(state, Poke(target: 2, damage: 6, byOsty: true)).Branches, branch => Assert.False(branch.Fired.Has("SicEmPower")));
    }

    [Fact]
    public void SicEmSummonsOnTheHitThatKillsItsEnemy()
    {
        // A dev review's report (2026-12-05, e7db81): Rattle+ with Sic 'Em 3 on the Flail Knight at 24, the Spectral Knight beside it, Osty 10/12.
        // Osty's two hits: 13, then 11 kills it, and the game summoned 3 after each (#216, #218). CreatureCmd.Damage tells AfterDamageGiven before
        // the death's removal of the dead enemy's powers (Creature.RemoveAllPowersAfterDeath), so the killing hit's summon comes too: 6 in all.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 24), Enemy(id: 2, hp: 88) } };
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.SicEm, amount: 3, data: DataCreature.Of(Who.You));
        state.You.WithOsty(hp: 10);
        state.You.OstyMaxHp = 12;
        var rattle = new SimPlay { Name = "Rattle", HitTarget = SimPlay.Target.Single, TargetId = 1, Hits = 2, HitDamage = { [1] = 13 }, ByOsty = true };
        SimEngine.ApplyPlayTo(state, rattle, out var branches, out _);
        Assert.All(branches, branch =>
        {
            Assert.False(branch.Enemy(id: 1)!.Alive);
            Assert.Equal(16, branch.You.OstyHp);
            Assert.Equal(18, branch.You.OstyMaxHp);
        });
        Assert.All(SimEngine.Run(state, rattle).Branches, branch =>
        {
            Assert.Equal(2, branch.Fired["SicEmPower"]);
            Assert.Equal(6, branch.Fired.DataOf("SicEmPower"));
        });
    }

    [Fact]
    public void NecroMasterysHitsInTheEnemyTurnAreNotYourEndOfTurns()
    {
        // A dev-mode report (the Knowledge Demon): its 9 hit Osty in its turn, and Necro Mastery hit it back for 9. That hit through its
        // block is its turn's, not your end of turn's: the outcome audit counts your end of turn's (UnblockedAtTurnEnd), the wake
        // rules every hit (UnblockedInstances).
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 100, hits: 9) } };
        state.You.WithOsty(hp: 20);
        state.You.Powers = state.You.Powers.With(PowerId.NecroMastery, amount: 1);
        var outcome = SimEngine.Run(state);
        Assert.Equal(0, outcome.UnblockedAtTurnEndMax(enemyId: 1));
        Assert.Equal(1, outcome.UnblockedMin(enemyId: 1));
        Assert.Equal(100, outcome.HpAtTurnEndMin(enemyId: 1));
    }

    [Fact]
    public void APowerOnOstyThatKeepsANumberOfItsOwnIsUnknown()
    {
        // VigorPower.BeforeAttack keeps the attack it boosts (commandToModify) when its owner attacks: on Osty, his attack. The simulator keeps no such
        // number for a pet (SimEngine.FieldsOf), so the play is unknown, never one that drops it (TRACKER §22 "Pets, the rest"). On you, it's followed.
        Assert.IsType<ReadModel>(SimModels.Get(PowerId.Vigor.Name));
        var onOsty = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        onOsty.You.WithOsty(hp: 10);
        onOsty.You.OstyPowers = onOsty.You.OstyPowers.With(PowerId.Vigor, 3);
        SimEngine.ApplyPlayTo(onOsty, Poke(target: 1, damage: 6, byOsty: true), out var ostys, out _);
        Assert.Contains(ostys, branch => branch.Unmodelled?.Contains("on a pet keeps a number of its own", StringComparison.Ordinal) == true);
        var onYou = new SimState { Enemies = { Enemy(id: 1, hp: 30) } };
        onYou.You.Powers = onYou.You.Powers.With(PowerId.Vigor, 3);
        SimEngine.ApplyPlayTo(onYou, Poke(target: 1, damage: 6, byOsty: false), out var yours, out _);
        Assert.All(yours, branch => Assert.Null(branch.Unmodelled));
    }
}
