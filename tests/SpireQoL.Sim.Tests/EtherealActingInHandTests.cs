using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An Ethereal card that acts in your hand as your turn ends (decision #508; CombatManager.DoTurnEnd, both branches): DoTurnEnd lists the cards that act in hand
/// and the Ethereal cards that don't (`if (card.HasTurnEndInHandEffect) turnEndCards.Add(card); else if (Ethereal) list.Add(card)`), exhausts the latter, then
/// each card acts (ResolveTurnEndCardEffects: OnTurnEndInHand, then CardCmd.Exhaust causedByEthereal where it's Ethereal, before the next one acts). A Burn
/// Sculpting Strike made Ethereal burns you first, then its exhaust sets off Feel No Pain, Charon's Ashes and the rest; the simulator exhausted it first.
/// </summary>
public class EtherealActingInHandTests
{
    private static TurnEndCard Burn => new(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) };

    /// <summary>You at 50 with no block and Feel No Pain 3, an Ethereal Burn then a Burn in hand (the Ethereal one counted among your Ethereal cards too).</summary>
    private static SimState EtherealBurnFirst()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 2;
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        state.You.TurnEndCards.Add(Burn with { Ethereal = true });
        state.You.TurnEndCards.Add(Burn);
        return state;
    }

    [Fact]
    public void AnEtherealBurnBurnsYouThenExhausts()
    {
        // The Ethereal Burn's 2 lands on no block (48), its exhaust gives 3 block, the next Burn's 2 takes 2 of it: 1 left as the enemies act. Exhausted first,
        // its 3 block took both Burns' 4 but 1 (49, no block left).
        var outcome = SimEngine.Run(EtherealBurnFirst());
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.BlockAtEnemyTurn));
    }

    [Fact]
    public void TheEtherealCardsThatDontActStillExhaustFirst()
    {
        // An Ethereal Skill beside it exhausts before any card acts: its 3 block takes the Ethereal Burn's 2 (50, 1 left), whose exhaust gives 3 more (4), and
        // the Burn's 2 takes 2 of that (2 left).
        var state = EtherealBurnFirst();
        state.You.HandCount = 3;
        state.You.Fading = 2;
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(2, branch.BlockAtEnemyTurn));
    }

    [Fact]
    public void ABurnEtherealOnlyThroughHexExhaustsOnceItHasActedWhileHexLasts()
    {
        // A Hexed Burn (Ethereal through Hex's keyword pass, decision #481): asked as it acts. With Hex on you, it exhausts once it has acted, as above.
        var state = EtherealBurnFirst();
        var hexed = SimHexTests.HexedCard(SimCardType.Status);
        state.You.TurnEndCards[0] = Burn with { EtherealByPasses = hexed };
        state.You.KeywordFading = new[] { hexed };
        state.You.Powers = state.You.Powers.With(PowerId.Hex, amount: 2, data: DataCreature.Of(0));
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.BlockAtEnemyTurn));
        // Without Hex, it isn't Ethereal: no exhaust, no block, both Burns burn you.
        state.You.Powers = state.You.Powers.Without(PowerId.Hex);
        var unhexed = SimEngine.Run(state);
        Assert.All(unhexed.Branches, branch => Assert.Equal(46, branch.You.Hp));
        Assert.All(unhexed.Branches, branch => Assert.Equal(0, branch.BlockAtEnemyTurn));
    }

    /// <summary>
    /// Round 93's finding: DoTurnEnd asks whether the fight is ending once, after the orb passives, and DoTurnEndCards never does (both branches), so an
    /// Ethereal exhaust that kills the last enemy (Charon's Ashes) leaves the hand's cards to act, and CreatureCmd.Damage has no guard for the fight's end
    /// (decision #469): the Burn still burns you. The simulator skipped the cards once the exhausts had won the fight.
    /// </summary>
    [Fact]
    public void ACardInHandStillActsOnceAnEtherealExhaustHasWonTheFight()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 3 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 2;
        state.You.Fading = 1;
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        state.You.TurnEndCards.Add(Burn);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.False(branch.Enemies[0].Alive));
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
    }

    [Fact]
    public void AnExhaustOnceTheFightIsWonLeavesTheCardInHand()
    {
        // CardCmd.Exhaust returns at its start once the fight is ending: the first Ethereal card's Charon's Ashes kill leaves the second in hand, and an
        // Ethereal Burn that acts after it burns you but doesn't exhaust.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 3 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 3;
        state.You.Fading = 3;
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        state.You.TurnEndCards.Add(Burn with { Ethereal = true });
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.You.ExhaustPile));
    }

    [Fact]
    public void NoCardInHandActsOnceTheFightWasOverBeforeTheTurnsEnd()
    {
        // DoTurnEnd's own check: a fight over before it starts (an orb passive's kill, or one before the players' turn's end) leaves the hand alone.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 0 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 1;
        state.You.TurnEndCards.Add(Burn);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.You.Hp));
    }

    [Fact]
    public void AnEtherealCardActingInHandIsAnotherHand()
    {
        // Ethereal as it acts is part of what the hand is (the branch key): two hands that differ only there aren't merged.
        var plain = new SimState();
        plain.You.TurnEndCards.Add(Burn);
        var ethereal = new SimState();
        ethereal.You.TurnEndCards.Add(Burn with { Ethereal = true });
        Assert.NotEqual(plain.Key(), ethereal.Key());
    }
}
