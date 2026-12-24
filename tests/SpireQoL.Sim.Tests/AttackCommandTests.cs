using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The attack command an attack's hits are part of (decision #768: AttackAction.Command), as the game's code runs it on both branches. Only
/// AttackCommand.Execute and an attack context (AttackContext.CreateAsync, then its disposal) run Hook.BeforeAttack and Hook.AfterAttack; only Execute
/// sets its attacker attacking (Creature.IsAttacking) and logs the attack (CombatHistory.CreatureAttacked). CreatureCmd.Damage runs none of them: an
/// attack card's damage outside a context is its hits alone.
/// </summary>
public class AttackCommandTests
{
    private static readonly HistoryQuery YourAttacks = new(HistoryKind.CreatureAttacked, HistoryScope.ThisTurn, HistoryWhose.Owner);

    private static SimState Board(int vigor = 5)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100), Enemy(id: 1, hp: 100) }, History = new[] { YourAttacks } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        if (vigor > 0) state.You.Powers = state.You.Powers.With(PowerId.Vigor, amount: vigor);
        return state;
    }

    private static SimState After(SimState state, int target, AttackAction attack) =>
        Assert.Single(ScriptBuilder.After(state, Play(Card("Slash"), target, plays: 1, attack)));

    [Fact]
    public void ItsOwnAttackSpendsVigorAndIsLogged()
    {
        // VigorPower.BeforeAttack keeps its owner's powered attack from a card, ModifyDamageAdditive adds its amount to that attack's hits, and AfterAttack
        // takes the amount back. Execute logs the attack before AfterAttack.
        var after = After(Board(), target: 0, Attack(baseDamage: 10));
        Assert.Equal(85, after.Enemies[0].Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        Assert.Equal(1, after.You.Turn[YourAttacks.Key]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AnAttackOfNoHitsSpendsVigorToo(int hits)
    {
        // Finisher with no Attack before it, Flak Cannon with no Status card: AttackCommand.ExecuteInternal tells BeforeAttack, runs its loop no time,
        // logs the attack and tells AfterAttack, where Vigor takes back what it kept.
        var after = After(Board(), target: 0, Attack(baseDamage: 10, hits: hits));
        Assert.Equal(hits == 0 ? 100 : 85, after.Enemies[0].Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        Assert.Equal(1, after.You.Turn[YourAttacks.Key]);
    }

    [Fact]
    public void HitsCountedFromTheCardsTakenGoThroughTheHitCountHooks()
    {
        // Fiend Fire with Thumbscrew: a hit per card it exhausted, then Hook.ModifyAttackHitCount's one more past one: 3 cards, 4 hits of 7.
        var state = Board(vigor: 0);
        state.You.HandCount = 4;
        var after = After(state, target: 0, Attack(baseDamage: 7) with { HitsFrom = SimCount.HandRoom, Hits = 3, HitsWithHooks = new[] { 0, 1, 3, 4 } });
        Assert.Equal(100 - 4 * 7, after.Enemies[0].Hp);
    }

    [Theory]
    [InlineData(0, 47)]
    [InlineData(5, 47)]
    public void AHitOfNoDamageMeetsThorns(int damage, int yourHp)
    {
        // Body Slam with no block: CreatureCmd.Damage of 0 runs Hook.BeforeDamageReceived as any other does, and Thorns answers it.
        var state = Board(vigor: 0);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Thorns, amount: 3);
        var after = After(state, target: 0, Attack(baseDamage: damage));
        Assert.Equal((100 - damage, yourHp), (after.Enemies[0].Hp, after.You.Hp));
    }

    [Fact]
    public void WhatTheHitSetsOffIsNoneOfWhatTheAttackDealt()
    {
        // Fisticuffs gains the block its attack's own results dealt (AttackCommand.Results): not a damage a hook of its hit dealt meanwhile.
        var state = Board(vigor: 0);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.TheGambit, amount: 1);
        var after = After(state, target: 0, Attack(baseDamage: 7));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal(7, after.AttackDealt);
        Assert.False(after.AttackKilled); // WasTargetKilled is the damage's own kill: The Gambit's comes after it
    }

    [Fact]
    public void AnAttackThatWinsTheFightLeavesVigorUnspent()
    {
        // Celestial Might+'s four hits of 6 with Vigor 2 on the last enemy, 13 HP (the Obscura's report, issue #547): the second hit kills it and the fight
        // is ending, so AttackCommand.Execute's later hits find no target, and VigorPower.AfterAttack's PowerCmd.ModifyAmount returns at its start
        // (CombatManager.IsEnding): Vigor stays 2.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 13) } };
        state.You.Hp = 50;
        state.You.Powers = state.You.Powers.With(PowerId.Vigor, amount: 2);
        var after = After(state, target: 0, Attack(baseDamage: 6, hits: 4));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal(2, after.You.Powers[PowerId.Vigor]);
    }

    [Fact]
    public void AnAttackContextSpendsVigorOnceButIsNotLogged()
    {
        // AttackContext.CreateAsync tells BeforeAttack of the context's command (FromCard: its attacker the card's owner, ValueProp.Move): Vigor keeps it,
        // every hit inside gets its 5, and the context's disposal tells AfterAttack, which spends it. Neither logs a CreatureAttackedEntry.
        var after = After(Board(), target: Who.None, Attack(baseDamage: 10, mode: SimPlay.Target.All) with { Command = SimAttackCommand.Context });
        Assert.Equal(85, after.Enemies[0].Hp);
        Assert.Equal(85, after.Enemies[1].Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        Assert.Equal(0, after.You.Turn[YourAttacks.Key]);
    }

    /// <summary>Timber's body: its hit on the target, then one on every enemy once it killed, both given to one attack context (decision #890).</summary>
    private static SimAction[] SharedContext(decimal first, decimal everyone) => new SimAction[]
    {
        new BeginAttackContextAction(),
        Attack(baseDamage: first) with { Command = SimAttackCommand.SharedContext },
        new WhenAction(new AttackKilledCondition(), new SimAction[] { Attack(baseDamage: everyone, mode: SimPlay.Target.All) with { Command = SimAttackCommand.SharedContext } }),
        new EndAttackContextAction(),
    };

    [Fact]
    public void DamagesSharingAContextAreOneAttack()
    {
        // Timber.OnPlay: await using one AttackContext around its hit and, when it killed, its hit on every enemy left: Vigor's BeforeAttack keeps the context's
        // attack, adds its 5 to both damages, and its AfterAttack at the context's end takes it back, once.
        var state = Board();
        state.Enemies[0].Hp = 15;
        var after = Assert.Single(ScriptBuilder.After(state, Play(Card("Slash"), target: 0, plays: 1, SharedContext(first: 10, everyone: 20))));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal(75, after.Enemies[1].Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        Assert.Equal(0, after.You.Turn[YourAttacks.Key]); // a context logs no attack
        // No kill: the second damage doesn't happen, and the context still ends.
        after = Assert.Single(ScriptBuilder.After(Board(), Play(Card("Slash"), target: 0, plays: 1, SharedContext(first: 10, everyone: 20))));
        Assert.Equal(85, after.Enemies[0].Hp);
        Assert.Equal(100, after.Enemies[1].Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        // Played twice (a replay), each play makes its own: the second has no Vigor left.
        after = Assert.Single(ScriptBuilder.After(Board(), Play(Card("Slash"), target: 0, plays: 2, SharedContext(first: 10, everyone: 20))));
        Assert.Equal(75, after.Enemies[0].Hp);
    }

    [Fact]
    public void ASharedContextWhoseHitWinsTheFightLeavesVigorUnspent()
    {
        // The hit kills the last enemy: the fight is ending as the context is disposed, so Hook.AfterAttack reaches no one (Vigor stays), and no attack is
        // under way after it.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 13) } };
        state.You.Hp = 50;
        state.You.Powers = state.You.Powers.With(PowerId.Vigor, amount: 5);
        var after = Assert.Single(ScriptBuilder.After(state, Play(Card("Slash"), target: 0, plays: 1, SharedContext(first: 10, everyone: 20))));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal(5, after.You.Powers[PowerId.Vigor]);
        Assert.Equal(0, after.CurrentAttack);
    }

    [Fact]
    public void SkittishHearsASharedContextOnceAtItsEnd()
    {
        // SkittishPower.AfterAttack gives its owner block for the first attack that lands unblocked damage on it each turn: told once, at the context's end, so
        // the damage on everyone lands on an enemy with no block yet, and it's gained once.
        var state = Board(vigor: 0);
        state.Enemies[0].Hp = 10;
        state.Enemies[1].Powers = state.Enemies[1].Powers.With(PowerId.Skittish, amount: 6);
        var after = Assert.Single(ScriptBuilder.After(state, Play(Card("Slash"), target: 0, plays: 1, SharedContext(first: 10, everyone: 20))));
        Assert.Equal(80, after.Enemies[1].Hp);
        Assert.Equal(6, after.Enemies[1].Block);
    }

    [Fact]
    public void AnAttackCardsDamageOutsideAContextAddsVigorWithoutSpendingIt()
    {
        // CreatureCmd.Damage runs no BeforeAttack: Vigor keeps no attack, so its ModifyDamageAdditive adds its amount to any powered damage its owner
        // deals (no kept command to compare the card with), and no AfterAttack takes it back. Nothing is logged as an attack.
        var after = After(Board(), target: 0, Attack(baseDamage: 10) with { Command = SimAttackCommand.None });
        Assert.Equal(85, after.Enemies[0].Hp);
        Assert.Equal(5, after.You.Powers[PowerId.Vigor]);
        Assert.Equal(0, after.You.Turn[YourAttacks.Key]);
        // Twice: both hits get it, as nothing spends it.
        var twice = Assert.Single(ScriptBuilder.After(Board(), Play(Card("Slash"), target: 0, plays: 1,
            Attack(baseDamage: 10) with { Command = SimAttackCommand.None }, Attack(baseDamage: 10) with { Command = SimAttackCommand.None })));
        Assert.Equal(70, twice.Enemies[0].Hp);
        Assert.Equal(5, twice.You.Powers[PowerId.Vigor]);
    }

    [Fact]
    public void WhatItsDamageDealtIsStillThePlays()
    {
        // A card reading its damage's results (WasTargetKilled, the damage dealt) reads them whatever command its hits are part of.
        var state = Board(vigor: 0);
        state.Enemies[0].Hp = 8;
        var after = Assert.Single(ScriptBuilder.After(state, Play(Card("Slash"), target: 0, plays: 1,
            Attack(baseDamage: 10) with { Command = SimAttackCommand.None },
            new WhenAction(new AttackKilledCondition(), new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 2) }))));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal(state.You.Energy + 2, after.You.Energy);
    }

    [Fact]
    public void OnlyAnExecutedAttackKeepsItsDeadAttackersPowersToItsEnd()
    {
        // Beta's CreatureCmd.Kill leaves the powers of a creature that IsAttacking until AttackCommand.Execute's end; only Execute sets IsAttacking. One
        // CreatureCmd.Damage hits every enemy in turn: the first's Thorns (its BeforeDamageReceived) kills you, and the second's damage is worked out
        // after. Your own attack keeps your Vigor for it (15); an attack context's puts you out at once, Vigor and all (10).
        foreach (var (command, second) in new[] { (SimAttackCommand.Own, 85), (SimAttackCommand.Context, 90) })
        {
            var state = Board();
            state.You.Hp = 3;
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
            state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Thorns, amount: 5);
            var after = After(state, target: Who.None, Attack(baseDamage: 10, mode: SimPlay.Target.All) with { Command = command });
            Assert.True(after.You.Died);
            Assert.Equal(85, after.Enemies[0].Hp);
            Assert.Equal(second, after.Enemies[1].Hp);
            Assert.False(after.You.Powers.Has(PowerId.Vigor));
        }
    }
}
