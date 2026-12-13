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
        var played = ThePlay.Leaves(You(rest: new[] { new SimDrawGroup(Plain, 6) }), KiChant());
        var branch = Assert.Single(played);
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
        var played = ThePlay.Leaves(You(rest: new[] { new SimDrawGroup(Burn, 2) }, discard: new[] { new SimDrawGroup(Plain, 3) }), KiChant());
        Assert.Equal(2, played.Count); // you take a Burn or the plain card
        Assert.All(played, branch =>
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
        var played = ThePlay.Leaves(You(rest: new[] { new SimDrawGroup(Plain, 4) }, discard: new[] { new SimDrawGroup(Plain, 3) }), KiChant(plays: 2));
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(5 - 2, branch.You.Draw!.Count);
        Assert.Equal(2 + 1, branch.You.Draw.DiscardCount);
        Assert.Equal(5 - 1 + 2, branch.You.HandCount);
    }

    [Fact]
    public void AnEmptyPileLooksAtNothing()
    {
        var played = ThePlay.Leaves(You(), KiChant());
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(5 - 1, branch.You.HandCount);
        Assert.Equal(1, branch.You.Draw!.DiscardCount);
    }

    /// <summary>
    /// Decision #722: Ki Chant's short pile is shuffled in with the discard pile (CardPileCmd.Shuffle: the draw pile's cards among them), AfterShuffle runs
    /// on that pile, and only then are the draw pile's cards still in it put back on top. Stratagem's pick (StratagemPower.AfterShuffle) sees the pile
    /// unordered, so a plain card it takes is the one Ki Chant would have put back by its share of the plain cards (1 in 3 here).
    /// </summary>
    [Fact]
    public void StratagemsPickAsKiChantShufflesTakesACardItWouldPutBackByItsShare()
    {
        // Your draw pile: a Burn and a plain card. Your discard pile: two plain cards and a Dazed. Stratagem 1 picks a plain card: the draw pile's own
        // (1/3: the Burn alone goes back on top, then two of the plain cards and the Dazed beneath it are looked at: the Dazed left 1/3) or a shuffled one
        // (2/3: the Burn and the plain card back on top, one of a plain card and the Dazed beneath: the Dazed left 1/2). The Dazed is left 4/9 of the time
        // after that pick; it was 1/2, the draw pile's plain card always put back. A pick of the Burn leaves it 1/3, one of the Dazed never.
        var dazed = new SimDrawCard("dazed") { Status = true };
        var state = You(rest: new[] { new SimDrawGroup(Burn, 1), new SimDrawGroup(Plain, 1) }, discard: new[] { new SimDrawGroup(Plain, 2), new SimDrawGroup(dazed, 1) });
        state.You.Powers = state.You.Powers.With(PowerId.Stratagem, amount: 1);
        var outcome = SimEngine.Run(state, KiChant());
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        var dazedLeft = outcome.Chance(branch => branch.You.Draw!.Rest.Any(group => group.Card.Key == "dazed"));
        Assert.Equal(0, dazedLeft.Low, precision: 9);
        Assert.Equal(4.0 / 9, dazedLeft.High, precision: 9);
        // Nothing is left held for a put-back once the play is over.
        Assert.All(outcome.Branches, branch => Assert.Equal(0, branch.You.Draw!.MixedTop));
    }

    /// <summary>
    /// Decision #722: Biiig Hug's Soot (BiiigHug.AfterShuffle: CardPilePosition.Random) lands among the shuffled pile Ki Chant's own cards are mixed into,
    /// so once they're put back on top it's never among them: with two cards put back and three shuffled beneath, it's among the one card looked at below
    /// them 1 time in 4, where landing among the two on top made it 1 in 2.
    /// </summary>
    [Fact]
    public void BiiigHugsSootAsKiChantShufflesLandsBeneathTheCardsPutBack()
    {
        var state = You(rest: new[] { new SimDrawGroup(Plain, 2) }, discard: new[] { new SimDrawGroup(Plain, 3) });
        state.You.Relics = state.You.Relics.With(RelicId.BiiigHug, amount: 0, data: 1);
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { [CardId.Soot.Name] = new SimDrawCard("soot") };
        var outcome = SimEngine.Run(state, KiChant());
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        var sootLeft = outcome.Chance(branch => branch.You.Draw!.Rest.Any(group => group.Card.Key == "soot"));
        Assert.Equal(0.75, sootLeft.Low, precision: 9);
        Assert.Equal(0.75, sootLeft.High, precision: 9);
    }

    [Fact]
    public void AKnownTopIsLookedAtFirst()
    {
        // A Burn known on top (put there) is always among the cards looked at.
        var played = ThePlay.Leaves(You(top: new[] { Burn }, rest: new[] { new SimDrawGroup(Plain, 6) }), KiChant());
        Assert.All(played, branch => Assert.DoesNotContain(branch.You.Draw!.Top, card => card.Key == "burn"));
        Assert.All(played, branch => Assert.Equal(4, branch.You.Draw!.Count));
    }

    /// <summary>
    /// A card made into your draw pile at a random spot while Ki Chant shuffles (decision #722: Biiig Hug's Soot): the card held on top for the put-back is
    /// shuffled in with the rest in the game, so a spot above it is a spot in the rest. Of the pile's five spots (four cards), one is between the held card
    /// and the known card beneath it, and four are in the rest, the held card's among them: 1/5 and 4/5, adding to the branch's weight.
    /// </summary>
    [Fact]
    public void ACardMadeAtARandomSpotAsKiChantShufflesCountsTheHeldCardsSpotsInTheRest()
    {
        var soot = new SimDrawCard("soot") { Status = true };
        var state = You();
        state.You.Draw = new SimDrawPile { Top = new() { Plain, Burn }, Rest = new() { new SimDrawGroup(Plain, 2) }, MixedTop = 1 };
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Soot"] = soot };
        var branches = SimEngine.IntoDrawPile(state, Who.You, "Soot").ToList();
        Assert.Equal(2, branches.Count);
        Assert.Equal(1.0, branches.Sum(branch => branch.Weight), precision: 9);
        var between = Assert.Single(branches, branch => branch.You.Draw!.Top.Count == 3 && branch.You.Draw.Top[1] == soot);
        Assert.Equal(0.2, between.Weight, precision: 9);
        // Beneath the held card, the Soot isn't held for the put-back: the held card is still the only one.
        Assert.Equal(1, between.You.Draw!.MixedTop);
        Assert.Equal(0.8, Assert.Single(branches, branch => branch.You.Draw!.Rest.Any(group => group.Card == soot)).Weight, precision: 9);
    }
}
