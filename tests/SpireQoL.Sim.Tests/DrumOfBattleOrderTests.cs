using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Drum of Battle's energy in the game's order (round 192): CardCmd.Exhaust runs Hook.AfterCardExhausted over CombatState.IterateHookListeners, your
/// powers and relics before the cards in your piles, so a card's own AfterCardExhausted (Drum of Battle's PlayerCmd.GainEnergy, from the exhaust pile it
/// is in by then) comes after Dark Embrace's draw for it; a Void that draw takes loses its energy first, and PlayerCmd.LoseEnergy stops at 0. Each card a
/// play exhausts is its own CardCmd.Exhaust, its reactions before the next card's. Where the order of several isn't followed (your hand isn't held in
/// order), the energy comes after all of them, and is unknown only where an energy loss among them stopped at 0.
/// </summary>
public class DrumOfBattleOrderTests
{
    private static readonly ExhaustingCard DrumInHand = new(HandCard: 21, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount);
    private static readonly SimDrawCard Drum = new("drum") { Type = SimCardType.Skill, Exhausting = DrumInHand with { HandCard = 0 } };
    private static readonly SimDrawCard Plain = new("plain") { Type = SimCardType.Skill };
    private static readonly SimDrawCard Void = new("void") { Type = SimCardType.Status, Listens = CardId.Void.Name };

    /// <summary>
    /// You with <paramref name="energy"/>, Dark Embrace (draws 1 for each card exhausted) and a draw pile of Voids (each takes 1 energy as it's drawn), a hand
    /// of <paramref name="handCount"/> cards (the one played among them) holding a Drum of Battle.
    /// </summary>
    private static SimState Board(int energy, int handCount, int voids = 4)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Energy = energy;
        state.You.HandCount = handCount;
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        state.You.Cards = state.You.Cards.With(CardId.Void, amount: 1); // its own AfterCardDrawn (read from its code: decision #500)
        state.You.ExhaustingInHand = new() { DrumInHand };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Void, voids) } };
        return state;
    }

    private static SimPlay Takes(TakeFromHandAction take) => new() { Name = "Exhauster", HandCard = 7, HandDelta = -1, Body = { take } };

    private static double ChanceOfEnergy(IEnumerable<SimState> branches, int energy) => branches.Where(branch => branch.You.Energy == energy).Sum(branch => branch.Weight);

    [Fact]
    public void ADrumYouPickGivesItsEnergyAfterDarkEmbracesDraw()
    {
        // Burning Pact on a Drum at 0 energy: Dark Embrace draws a Void, which takes nothing from 0; then the Drum's 2. Before: the Drum's 2 first, the Void's 1 off.
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 1),
            Takes(new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = new[] { new SimDrawGroup(Drum, Count: 1) } }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.All(after, branch => Assert.Equal(2, branch.You.Energy));
    }

    [Fact]
    public void ADrumRolledGivesItsEnergyAfterItsReactions()
    {
        // True Grit's random exhaust between a Drum and a plain card: the Drum half the time, 2 energy after the Void its draw took.
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 2),
            Takes(new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = new[] { new SimDrawGroup(Drum, Count: 1), new SimDrawGroup(Plain, Count: 1) } }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(0.5, ChanceOfEnergy(after, energy: 2), precision: 9);
        Assert.Equal(0.5, ChanceOfEnergy(after, energy: 0), precision: 9);
    }

    [Fact]
    public void ADrumATakeNotHeldByCardExhaustsGivesItsEnergyAfterItsReactions()
    {
        // The hand not read card by card: the play's pick where every card is a Drum (ExhaustFromHandAction's Chosen, decided before the take, given after it).
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 1),
            Takes(new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.Chosen) }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.All(after, branch => Assert.Equal(2, branch.You.Energy));
        Assert.All(after, branch => Assert.Empty(branch.You.ExhaustingInHand));
    }

    [Fact]
    public void ADrumCleansedFromYourDrawPileGivesItsEnergyAfterItsReactions()
    {
        // Cleanse's pick from your draw pile: the way that takes the Drum gives 2 after Dark Embrace's Void; the way that takes a Void, none (Dark Embrace
        // drawing the Drum or a Void then).
        var state = Board(energy: 0, handCount: 1);
        state.You.ExhaustingInHand = new();
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Drum, Count: 1), new SimDrawGroup(Void, Count: 3) } };
        var after = ThePlay.Leaves(state, Takes(new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, FromDrawPile = true }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(new[] { 0, 2 }, after.Select(branch => branch.You.Energy).Distinct().Order());
        Assert.Single(after, branch => branch.You.Energy == 2);
    }

    [Fact]
    public void TwoCardsRolledGiveTheDrumsEnergyInTheirOrder()
    {
        // A roll of both cards, one after the other: the Drum first gives its 2 before the plain card's Void takes 1 (1 left); the plain card first, both Voids
        // take nothing from 0 and the Drum's 2 come last (2 left).
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 2),
            Takes(new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 2, PickedFrom = new[] { new SimDrawGroup(Drum, Count: 1), new SimDrawGroup(Plain, Count: 1) } }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(0.5, ChanceOfEnergy(after, energy: 1), precision: 9);
        Assert.Equal(0.5, ChanceOfEnergy(after, energy: 2), precision: 9);
    }

    [Fact]
    public void YourWholeHandExhaustedNotInOrderIsUnknownWhereAVoidsLossStoppedAtNothing()
    {
        // Fiend Fire on a Drum and another card, the hand not held in order: whether the Drum's 2 come before the second Void (1 left) or after both (2 left)
        // isn't known.
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 2),
            Takes(new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.All) }));
        Assert.All(after, branch => Assert.Equal(SimEngine.ExhaustOrderUnknown, branch.Unmodelled));
    }

    [Fact]
    public void YourWholeHandExhaustedNotInOrderIsExactWhereNoLossStopped()
    {
        // The same with 3 energy: each Void takes its 1 whichever comes first, 3 - 1 - 1 + 2.
        var after = ThePlay.Leaves(Board(energy: 3, handCount: 1 + 2),
            Takes(new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.All) }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.All(after, branch => Assert.Equal(3, branch.You.Energy));
    }

    [Fact]
    public void YourWholeHandHeldByProfileIsTheSame()
    {
        // Fiend Fire with your hand by profile (its cards each event's card): their order is still not held.
        var take = new TakeFromHandAction(HandTakeWay.Each)
        {
            Event = CardEvent.Exhausted, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.All),
            PickedFrom = new[] { new SimDrawGroup(Drum, Count: 1), new SimDrawGroup(Plain, Count: 1) },
        };
        Assert.All(ThePlay.Leaves(Board(energy: 0, handCount: 1 + 2), Takes(take)), branch => Assert.Equal(SimEngine.ExhaustOrderUnknown, branch.Unmodelled));
        Assert.All(ThePlay.Leaves(Board(energy: 3, handCount: 1 + 2), Takes(take)), branch => Assert.Equal(3, branch.You.Energy));
    }

    [Fact]
    public void ARollWeighsEachProfileByItsCopies()
    {
        // True Grit's random exhaust between a Drum and two plain cards: the Drum a third of the time, the plain cards two thirds, adding to one.
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 3),
            Takes(new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = new[] { new SimDrawGroup(Drum, Count: 1), new SimDrawGroup(Plain, Count: 2) } }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(1.0 / 3, ChanceOfEnergy(after, energy: 2), precision: 9);
        Assert.Equal(2.0 / 3, ChanceOfEnergy(after, energy: 0), precision: 9);
    }

    [Fact]
    public void ARollOfAHandNotReadGivesTheDrumItsShareOfTheCards()
    {
        // The same roll where your hand's cards aren't read (no PickedFrom: ExhaustFromHandAction's Random, each card equally likely): the Drum one card of
        // three, so its energy a third of the time and another card two thirds, adding to one.
        var after = ThePlay.Leaves(Board(energy: 0, handCount: 1 + 3),
            Takes(new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.Random) }));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(1.0 / 3, ChanceOfEnergy(after, energy: 2), precision: 9);
        Assert.Equal(2.0 / 3, ChanceOfEnergy(after, energy: 0), precision: 9);
    }
}
