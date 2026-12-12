using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The exhaust of an Ethereal card that acted in your hand as your turn ended (ResolveTurnEndCardEffects: CardCmd.Exhaust(card, causedByEthereal: true),
/// decision #508), as its listeners read it (Hook.AfterCardExhausted): the card the event is about is the card itself, and the exhaust is the Ethereal one.
/// DarkEmbracePower.AfterCardExhausted only counts an exhaust caused by Ethereal (its etherealCount) and draws for it at AfterSideTurnEnd, after your hand
/// is flushed; any other exhaust draws at once (CardPileCmd.Draw). BurningSticks.AfterCardExhausted copies the card exhausted where it's a Skill (no card
/// that acts in hand is one on either branch, but the game's own test card that acts in hand, MockTurnEndInHandRecorderCard, is). Pael's Eye's exhaust of
/// your whole hand as your turn ends (SimEngine.ExhaustWholeHand) takes each card out of it as its exhaust is told.
/// </summary>
public class EtherealActingExhaustTests
{
    /// <summary>You at 50, an Ethereal Burn that acts in hand, the only card in your hand, five plain cards to draw.</summary>
    private static SimState EtherealBurnInHand(SimCard source)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 1;
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = source, Ethereal = true });
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        return state;
    }

    [Fact]
    public void DarkEmbraceDrawsForAnEtherealCardThatActedInHandOnceTheHandIsFlushed()
    {
        // Caused by Ethereal: counted, drawn at AfterSideTurnEnd, so the card drawn stays in your hand. Drawn at the exhaust, the flush would take it.
        var state = EtherealBurnInHand(new SimCard(CardId.Burn.Name, SimCardType.Status));
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(1, branch.You.Drawn);
        Assert.Equal(1, branch.You.HandCount);
        Assert.Equal(48, branch.You.Hp);
    }

    [Fact]
    public void BurningSticksCopiesAnEtherealSkillThatActedInHand()
    {
        // The exhaust is about the card itself (its Source: a Skill here), not a card of its class with no type: Burning Sticks copies it, once.
        var skill = EtherealBurnInHand(new SimCard(CardId.Burn.Name, SimCardType.Skill));
        skill.You.Relics = skill.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        Assert.True(SimEngine.Run(skill).ActedInAny(RelicId.BurningSticks.Name, owner: null));
        // A Status (every card that acts in hand is a Curse or a Status) isn't copied.
        var status = EtherealBurnInHand(new SimCard(CardId.Burn.Name, SimCardType.Status));
        status.You.Relics = status.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        Assert.False(SimEngine.Run(status).ActedInAny(RelicId.BurningSticks.Name, owner: null));
    }

    [Fact]
    public void ACardLeavingAnEmptyHandLeavesItEmpty()
    {
        // A card acting in hand or exhausting as Ethereal is in it; where the hand's count says none (a count not followed card by card), it stays at none.
        var state = new SimState();
        state.You.HandCount = 0;
        Assert.Equal(0, SimEngine.LeavesHand(state, Who.You).You.HandCount);
        state.You.HandCount = 2;
        Assert.Equal(1, SimEngine.LeavesHand(state, Who.You).You.HandCount);
    }

    [Fact]
    public void ExhaustingTheWholeHandEmptiesIt()
    {
        // Pael's Eye's loop (decision #486): each card leaves your hand before its exhaust is told, and Feel No Pain hears each.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.HandCount = 3;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var branch = Assert.Single(SimEngine.ExhaustWholeHand(state, Who.You));
        Assert.Equal(0, branch.You.HandCount);
        Assert.Equal(9, branch.You.Block);
    }
}
