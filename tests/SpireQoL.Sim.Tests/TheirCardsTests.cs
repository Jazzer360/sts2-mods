using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a play of yours does to the cards of a teammate (decision #920: TheirCardsAction, a potion thrown at them or Tutor): their hand and piles by count, the
/// same whichever cards they are, and what hears each card. How many they pick is their choice: a range, never a `?`.
/// </summary>
public class TheirCardsTests
{
    private static readonly int Mate = Who.Teammate(teammateIndex: 0);

    private static SimState Board(int hand = 4, int draw = 6, int discard = 3)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.Hp = state.You.MaxHp = 60;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 40, HandCount = hand, DrawPileCount = draw, DiscardPileCount = discard, Powers = PowerSet.Empty.With(PowerId.FeelNoPain, amount: 3) });
        return state;
    }

    private static List<SimState> Thrown(SimState state, TheirCards change, int count = 1)
    {
        var branches = After(state, new SimScript { Name = "potion", Actions = { new TheirCardsAction(Mate, change) { Count = count } } }).ToList();
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal((0, state.You.HandCount), (branch.You.Block, branch.You.HandCount))); // yours are left alone
        return branches;
    }

    private static (int Hand, int? Draw, int? Discard, int Exhaust, int Block) Theirs(SimState state) => state.Teammates[0] is var mate ? (mate.HandCount, mate.DrawPileCount, mate.DiscardPileCount, mate.ExhaustPile, mate.Block) : default;

    [Fact]
    public void TheirPilesMoveByCount()
    {
        Assert.Equal((0, 10, 3, 0, 0), Theirs(Assert.Single(Thrown(Board(), TheirCards.HandIntoDrawPile))));
        Assert.Equal((4, 9, 0, 0, 0), Theirs(Assert.Single(Thrown(Board(), TheirCards.DiscardPileIntoDrawPile))));
        Assert.Equal((6, 4, 3, 0, 0), Theirs(Assert.Single(Thrown(Board(), TheirCards.DrawPileIntoHand, count: 2))));
        Assert.Equal((7, 6, 0, 0, 0), Theirs(Assert.Single(Thrown(Board(), TheirCards.DiscardPileIntoHand, count: 5)))); // no more than the pile holds
        // Into a full hand: the card taken goes to their discard pile.
        Assert.Equal((SimEngine.MaxHand, 5, 4, 0, 0), Theirs(Assert.Single(Thrown(Board(hand: SimEngine.MaxHand), TheirCards.DrawPileIntoHand))));
    }

    [Fact]
    public void EachCardOfTheirHandExhaustedIsHeard()
    {
        // Glowwater Potion on them: their Feel No Pain, 3 block for each of the four.
        Assert.Equal((0, 6, 3, 4, 12), Theirs(Assert.Single(Thrown(Board(), TheirCards.HandExhausted))));
        Assert.Equal((0, 6, 3, 0, 0), Theirs(Assert.Single(Thrown(Board(hand: 0), TheirCards.HandExhausted))));
    }

    [Fact]
    public void HowManyTheyPickIsTheirChoiceSoARange()
    {
        // Ashwater on them: none to all of their hand, each a choice, not a roll; 3 block for each one.
        var branches = Thrown(Board(), TheirCards.ChosenExhausted);
        Assert.Equal(new[] { 0, 3, 6, 9, 12 }, branches.Select(branch => branch.Teammates[0].Block).Order());
        Assert.All(branches, branch => Assert.Equal(5, Assert.Single(branch.Choices).Options));
        // Gambler's Brew: as many discarded as drawn, so their hand is what it was whatever they pick.
        branches = Thrown(Board(), TheirCards.ChosenDiscardedThenDrawn);
        Assert.All(branches, branch => Assert.Equal(4, branch.Teammates[0].HandCount));
    }
}
