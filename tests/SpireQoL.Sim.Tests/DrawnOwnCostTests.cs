using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's own cost changed by its own draw hook (decision #753, decompile v0.114.0, beta and main alike): KinglyKick.AfterCardDrawn returns for any card
/// but itself, then base.EnergyCost.AddThisCombat(-1), a relative local modifier after its others (LocalCostModifier.Modify, the cost at least 0 in
/// GetWithModifiers). Read from its code (ChangeDrawnCostStep), where it was unknown after its own draw (SimState.CostsUnknown, decision #524): the drawn
/// card's cost read later this turn is one less (Simpleton's cheapest card at the turn's end, Scrape's test of what it drew), never below 0, in its place
/// among the draw's listeners (after Confused's roll, a power's).
/// </summary>
public class DrawnOwnCostTests
{
    private const string KinglyKick = "KinglyKick";

    private static SimPlay CardPlay(SimCard card, int handCard, int target, SimAction body) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, TargetId = target, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(card, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Body = { body },
    };

    private static SimHandCard Kick(int id, int cost) => new()
    {
        Id = id, Name = KinglyKick, IsAttack = true, Cost = cost, LocalCost = cost, Card = new SimCard(KinglyKick, SimCardType.Attack),
        Plays = { CardPlay(new SimCard(KinglyKick, SimCardType.Attack), id, target: 1, Attack(baseDamage: 27) with { TargetId = 1 }) },
    };

    private static SimHandCard Defend(int id, int cost) => new()
    {
        Id = id, Name = "Defend", Cost = cost, LocalCost = cost, Card = new SimCard("Defend", SimCardType.Skill),
        Plays = { CardPlay(new SimCard("Defend", SimCardType.Skill), id, target: Who.None, Block(baseBlock: 5)) },
    };

    /// <summary>A Kingly Kick in your draw pile at <paramref name="cost"/> as the adapter profiles it: its class listening, its cost kept for Simpleton and Scrape.</summary>
    private static SimDrawCard KickProfile(int cost) =>
        new($"kingly kick {cost}") { Listens = KinglyKick, Type = SimCardType.Attack, Pickable = true, Auto = Kick(id: 0, cost), Free = false, LocalCost = cost, Costed = new SimCard(KinglyKick, SimCardType.Attack) };

    private static SimDrawPile Pile(SimDrawCard card, int count) => new() { Rest = { new SimDrawGroup(card, count) } };

    /// <summary>You and an enemy at 50, your draw pile <paramref name="pile"/>, the Kingly Kick class listening from your piles where <paramref name="listening"/>.</summary>
    private static SimState Board(SimDrawPile pile, bool listening = true, bool confused = false)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 2;
        state.You.Draw = pile;
        if (listening) state.You.Cards = state.You.Cards.With(new CardId(KinglyKick), amount: 1);
        if (confused) state.You.Powers = state.You.Powers.With(PowerId.Confused, 1);
        return state;
    }

    private static SimPlay DrawsOne => new() { Name = "Acrobatics", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } };

    private static SimPlay Scrape => new() { Name = "Scrape", HandCard = 7, HandDelta = 0, Body = { new DrawnCardAction(Count: 1) { DiscardUnlessFree = true } } };

    private static double Discarded(SimOutcome outcome) => outcome.Branches.Where(branch => branch.PlayEvents[CardEvent.Discarded] > 0).Sum(branch => branch.Weight);

    [Fact]
    public void ItsCostAsItsDrawnIsOneLessForSimpletonsPick()
    {
        // A Defend of 1 in your hand; a Kingly Kick of 1 drawn costs 0: Simpleton plays it, the cheapest, as your turn ends (27 damage). Before its reading,
        // its cost there was unknown (`?`).
        var state = Board(Pile(KickProfile(cost: 1), count: 2));
        state.You.Simpleton = 1;
        state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, DrawsOne);
        Assert.False(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.Null(branch.CostsUnknown));
        Assert.Equal(23, outcome.HpAtTurnEndMin(enemyId: 1));
        Assert.Equal(23, outcome.HpAtTurnEndMax(enemyId: 1));
    }

    [Fact]
    public void ItsCostAsItsDrawnIsOneLessForScrapesTest()
    {
        // Scrape keeps what it drew only where it costs 0: a Kingly Kick of 1 drawn costs 0 (kept), one of 2 costs 1 (discarded).
        var one = SimEngine.Run(Board(Pile(KickProfile(cost: 1), count: 2)), Scrape);
        Assert.False(one.AnyUnmodelled);
        Assert.Equal(0, Discarded(one), precision: 9);
        var two = SimEngine.Run(Board(Pile(KickProfile(cost: 2), count: 2)), Scrape);
        Assert.False(two.AnyUnmodelled);
        Assert.Equal(1, Discarded(two), precision: 9);
    }

    [Fact]
    public void ItsCostNeverGoesBelowZero()
    {
        // At 0 already, one less is still 0 (GetWithModifiers' clamp): Scrape keeps it, and its cost in your hand stays 0.
        var state = Board(Pile(KickProfile(cost: 0), count: 2));
        state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, DrawsOne);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, Assert.Single(outcome.Branches).You.AutoHand!.Single(card => card.Name == KinglyKick).LocalCost);
        Assert.Equal(0, Discarded(SimEngine.Run(Board(Pile(KickProfile(cost: 0), count: 2)), Scrape)), precision: 9);
    }

    [Fact]
    public void OnlyItsOwnDrawChangesACostAndOnlyWhereItListens()
    {
        // A plain card drawn with Kingly Kick in your piles keeps its cost (card != this: it returns); a Kingly Kick profile with no Kingly Kick among
        // your piles' listeners changes nothing (the listener is what acts).
        var plain = new SimDrawCard("attack 1") { Type = SimCardType.Attack, Free = false, LocalCost = 1, Costed = new SimCard("Strike", SimCardType.Attack) };
        Assert.Equal(1, Discarded(SimEngine.Run(Board(Pile(plain, count: 2)), Scrape)), precision: 9);
        Assert.Equal(1, Discarded(SimEngine.Run(Board(Pile(KickProfile(cost: 1), count: 2), listening: false), Scrape)), precision: 9);
    }

    [Fact]
    public void ItTakesOneOffAfterConfusedsRoll()
    {
        // Confused (a power) rolls the drawn card's cost first, 0 to 3; Kingly Kick (a card in your piles) then takes one off: 0, 0, 1, 2. Scrape keeps
        // it at 0: half the time.
        var outcome = SimEngine.Run(Board(Pile(KickProfile(cost: 4), count: 2), confused: true), Scrape);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0.5, Discarded(outcome), precision: 9);
        Assert.Equal(1, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
    }
}
