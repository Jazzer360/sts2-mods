using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A play looking at the top of your draw pile (LookAtTopAction, decision #703; KiChant.OnPlay, v0.114.0): Take(drawPile.Cards, Cards), one of them picked
/// into your hand (CardSelectCmd.FromCombatPile filtered to them, then CardPileCmd.Add), the rest discarded (CardCmd.Discard of the ones still in the draw
/// pile); with a draw pile shorter than it looks at and a discard pile to shuffle in, CardPileCmd.Shuffle, then the draw pile's own cards back on its top
/// (ShuffleDrawPileAction.KeepsDrawOnTop). The cards it looks at leave the simulated draw pile, so later draws and pile counts are right.
/// </summary>
public class LookAtTopTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    private static SimState You(int handCount = 5, IReadOnlyList<SimDrawCard>? top = null, IReadOnlyList<SimDrawGroup>? rest = null, IReadOnlyList<SimDrawGroup>? discard = null)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = handCount;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Top = top?.ToList() ?? new(), Rest = rest?.ToList() ?? new(), Discard = discard?.ToList() ?? new() };
        return state;
    }

    /// <summary>Ki Chant's play as the adapter translates it: the shuffle when your draw pile is short of three, then the look.</summary>
    private static SimPlay KiChant(int plays = 1) => new()
    {
        Name = "KiChant", HandCard = 7, HandDelta = -1, Plays = plays,
        Body =
        {
            new ShuffleDrawPileAction(Array.Empty<SimDrawGroup>()) { WhenShorterThan = 1 },
            new ShuffleDrawPileAction(Array.Empty<SimDrawGroup>()) { WhenShorterThan = 3, KeepsDrawOnTop = true },
            new LookAtTopAction(Count: 3) { IntoHand = 1, DiscardsRest = true, OnBoard = 3 },
        },
    };

    [Fact]
    public void TheCardsItLooksAtLeaveYourDrawPileOneIntoYourHandTheRestIntoYourDiscardPile()
    {
        // Six plain cards: it looks at three, takes one, discards two. The draw pile is three cards smaller, the discard pile two bigger (and Ki Chant once played).
        var outcome = SimEngine.Run(You(rest: new[] { new SimDrawGroup(Plain, 6) }), KiChant());
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(3, branch.You.Draw!.Count);
        Assert.Equal(2 + 1, branch.You.Draw.DiscardCount);
        Assert.Equal(5 - 1 + 1, branch.You.HandCount);
    }

    [Fact]
    public void WhatItLooksAtIsABranchByEachCardsShareThenYourPickAmongThem()
    {
        // Three plain cards and a Burn: the Burn is among the three looked at 3/4 of the time; then you pick it or a plain card (two ways), each a branch
        // (decisions #437, #440). The Burn is never left in the draw pile once looked at: it's in your hand or your discard pile.
        var outcome = SimEngine.Run(You(rest: new[] { new SimDrawGroup(Plain, 3), new SimDrawGroup(Burn, 1) }), KiChant());
        Assert.Equal(3, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        var stillInPile = outcome.Chance(branch => branch.You.Draw!.Rest.Any(group => group.Card.Key == "burn"));
        Assert.Equal(0.25, stillInPile.Low, precision: 9);
        Assert.Equal(0.25, stillInPile.High, precision: 9);
        // Where it was looked at, the two ways of picking: the Burn in your hand (it acts as your turn ends), or in your discard pile.
        var lookedAt = outcome.Branches.Where(branch => !branch.You.Draw!.Rest.Any(group => group.Card.Key == "burn")).ToList();
        Assert.Equal(2, lookedAt.Count);
        Assert.Single(lookedAt, branch => branch.You.TurnEndCards.Count == 1);
        Assert.Single(lookedAt, branch => branch.You.Draw!.Discard.Any(group => group.Card.Key == "burn"));
    }

    [Fact]
    public void AShortDrawPileStaysOnTopOverTheShuffledDiscardPile()
    {
        // Two Burns in your draw pile and three plain cards in your discard pile: the discard pile is shuffled in beneath the Burns, so both are among the three
        // looked at, with one plain card. Shuffled together (as before), a Burn could have stayed in the pile.
        var outcome = SimEngine.Run(You(rest: new[] { new SimDrawGroup(Burn, 2) }, discard: new[] { new SimDrawGroup(Plain, 3) }), KiChant());
        Assert.Equal(2, outcome.Branches.Count); // you take a Burn or the plain card
        Assert.All(outcome.Branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(new[] { "plain" }, branch.You.Draw!.Rest.Select(group => group.Card.Key));
            Assert.Equal(2, branch.You.Draw.Count);
            Assert.Equal(2 + 1, branch.You.Draw.DiscardCount);
        });
    }

    [Fact]
    public void AReplaysLaterPlayLooksAtWhatTheFirstLeft()
    {
        // Ki Chant played twice (a replay) over four plain cards and a discard pile of three: the first looks at three, leaving one; the second finds it short,
        // shuffles the first's two discards and the three beneath it, and looks at that one and two of them. Five cards are left in the draw pile less two.
        var outcome = SimEngine.Run(You(rest: new[] { new SimDrawGroup(Plain, 4) }, discard: new[] { new SimDrawGroup(Plain, 3) }), KiChant(plays: 2));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(5 - 2, branch.You.Draw!.Count);
        Assert.Equal(2 + 1, branch.You.Draw.DiscardCount);
        Assert.Equal(5 - 1 + 2, branch.You.HandCount);
    }

    [Fact]
    public void AnEmptyPileLooksAtNothing()
    {
        var outcome = SimEngine.Run(You(), KiChant());
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(5 - 1, branch.You.HandCount);
        Assert.Equal(1, branch.You.Draw!.DiscardCount);
    }

    [Fact]
    public void AKnownTopIsLookedAtFirst()
    {
        // A Burn known on top (put there) is always among the cards looked at.
        var outcome = SimEngine.Run(You(top: new[] { Burn }, rest: new[] { new SimDrawGroup(Plain, 6) }), KiChant());
        Assert.All(outcome.Branches, branch => Assert.DoesNotContain(branch.You.Draw!.Top, card => card.Key == "burn"));
        Assert.All(outcome.Branches, branch => Assert.Equal(4, branch.You.Draw!.Count));
    }
}
