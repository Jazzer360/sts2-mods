using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// SuckPower (decompile v0.114.0, Fossil Stalker's): AfterAttack of its owner's own powered attack on the other side gives it Strength of its amount for
/// each of the attack's hits whose results (over every player it hit) got HP through on anyone, a hit on a pet leaving out its owner's result. From the
/// owner's Fool run: Lash's two hits got through, Fossil Stalker gained 6 Strength, and its next Latch hit for 18 where 12 was projected.
/// </summary>
public class SuckTests
{
    private static SimState Stalker(int suck, params int[] hits)
    {
        var state = new SimState();
        state.You.Hp = 60;
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "FossilStalker", Hp = 50, Hits = hits.ToList(), Intent = hits.Select(hit => new IntentHit(Base: hit)).ToList(), IntendsToAttack = true,
            Powers = PowerSet.Empty.With(PowerId.Suck, suck),
        });
        return state;
    }

    private static SimState AfterTheTurn(SimState state) => Assert.Single(SimEngine.Run(state).Branches);

    [Fact]
    public void EachHitThatGetsThroughGivesItsAmountOfStrength()
    {
        var after = AfterTheTurn(Stalker(suck: 3, 3, 3));
        Assert.Equal(6, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
        // Nothing of the attack's kept past it (its results end with it).
        Assert.Null(after.AttackResults);
    }

    [Fact]
    public void AHitYourBlockTakesWholeGivesNone()
    {
        // Block 4: the first hit (3) is all blocked, the second gets 2 through.
        var state = Stalker(suck: 3, 3, 3);
        state.You.Block = 4;
        Assert.Equal(3, AfterTheTurn(state).Enemy(id: 0)!.Powers[PowerId.Strength]);
        state.You.Block = 6;
        Assert.False(AfterTheTurn(state).Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AHitCountsOnceWhoeverItGotThroughTo()
    {
        // The report's fight: both Fools hit twice. Your block takes the first hit; your teammate's doesn't: each hit got through on someone, 2 × 3.
        var state = Stalker(suck: 3, 3, 3);
        state.You.Block = 3;
        state.Teammates.Add(new SimPlayer { Hp = 40 });
        Assert.Equal(6, AfterTheTurn(state).Enemy(id: 0)!.Powers[PowerId.Strength]);
        // Every player's block takes every hit: none.
        state.Teammates[0].Block = 6;
        state.You.Block = 6;
        Assert.False(AfterTheTurn(state).Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void APetsResultStandsInForItsOwners()
    {
        // Die For You sends the HP past your block to Osty: the hit's result on him, its result on you left out (the code's RemoveAll of the pet's
        // owner). Block 3 takes the first hit whole, so none reaches him; the second's 3 does: one hit through.
        var state = Stalker(suck: 2, 3, 3);
        state.You.WithOsty(hp: 10);
        state.You.Block = 3;
        var after = AfterTheTurn(state);
        Assert.Equal(7, after.You.OstyHp);
        Assert.Equal(2, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
        // No block: both hits reach him.
        state.You.Block = 0;
        Assert.Equal(4, AfterTheTurn(state).Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void AHitThatKillsOstyCounts()
    {
        // Osty with 7 HP takes the first hit's 7 whole and dies (CreatureCmd.GetDamageResults: his unblocked redirect, and your result of 0 beside it,
        // taken out); the second hit's 2 is yours (a dead Osty takes nothing: Die For You). Both hits got HP through: 2 × 2. AfterDamageReceived isn't
        // told of a result that killed its receiver, but the attack's results hold it (the hand-written model counted one hit, 2: Cases/suck-parity.txt's
        // scenario 66).
        var state = Stalker(suck: 2, 7, 2);
        state.You.WithOsty(hp: 7);
        var after = AfterTheTurn(state);
        Assert.Equal(0, after.You.OstyHp);
        Assert.Equal(state.You.Hp - 2, after.You.Hp);
        Assert.Equal(4, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void KilledDuringItsOwnAttackItsSuckIsStillToldTheAttackOnBeta()
    {
        // Decision #605: your Thorns 2 kills the 2-HP Fossil Stalker before its first hit lands (ThornsPower.BeforeDamageReceived); the hit lands, and the
        // attack stops (AttackCommand.ExecuteInternal: the attacker dead) but still calls Hook.AfterAttack. Beta's CreatureCmd.Kill keeps a creature's
        // powers while its move runs (IsPerformingMove, or IsAttacking), so its Suck is told and gives it the 3 for the hit that got through. Main's
        // takes them at its death (MainRule.PowersGoAtDeath): none. A second enemy keeps the fight going.
        var state = Stalker(suck: 3, 3, 3);
        state.Enemies[0].Hp = 2;
        state.You.Thorns = 2;
        state.Enemies.Add(ScriptBuilder.Bystander(id: 1));
        var after = AfterTheTurn(state);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(state.You.Hp - 3, after.You.Hp); // its first hit landed, its second didn't come
        Assert.Equal(3, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
        state.MainRules = MainRule.PowersGoAtDeath;
        Assert.False(AfterTheTurn(state).Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AnAttackOnItsOwnerGivesNone()
    {
        // Its owner's own attack only (command.Attacker == base.Owner): your card's hits on it get HP through and give it nothing.
        var state = Stalker(suck: 3);
        var play = new SimPlay { Name = "Strike", IsAttack = true, Hits = 2, HitTarget = SimPlay.Target.Single, TargetId = 0,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[0] = 5;
        var after = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Equal(40, after.Enemy(id: 0)!.Hp);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }
}
