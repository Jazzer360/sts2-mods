using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Stratagem read from its code (decision #488): StratagemPower.AfterShuffle, on a shuffle of its owner's (player == base.Owner.Player), flashes and puts
/// its Amount of cards they pick from their draw pile into their hand (CardSelectCmd.FromCombatPile with CardSelectorPrefs(prompt, Amount): exactly that
/// many, or every card when the pile holds fewer; then CardPileCmd.Add of each to PileType.Hand, a full hand sending the rest to the discard pile). The
/// pick comes after the shuffle and before the draw that set it off goes on (CardPileCmd.Draw: ShuffleIfNecessary first). Which cards is the player's
/// later decision, a branch per way of picking.
/// </summary>
public class SimStratagemTests
{
    private static readonly SimDrawCard Plain = new("plain") { Type = SimCardType.Skill };
    private static readonly SimDrawCard Burn = new("burn") { Type = SimCardType.Status, Status = true, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    /// <summary>You with Stratagem at <paramref name="amount"/>, an empty draw pile and a discard pile of these, your hand at <paramref name="hand"/>.</summary>
    private static SimState Board(int amount, int hand, params (SimDrawCard Card, int Count)[] discard)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 300, Hits = { 5 }, IntendsToAttack = true } } };
        state.You.Hp = 50;
        state.You.MaxHp = 60;
        state.You.HandCount = hand;
        if (amount > 0) state.You.Powers = state.You.Powers.With(PowerId.Stratagem, amount);
        state.You.Draw = new SimDrawPile { Discard = discard.Select(cardCount => new SimDrawGroup(cardCount.Card, cardCount.Count)).ToList() };
        return state;
    }

    /// <summary>A card of yours that draws: it leaves your hand, then draws (the shuffle when your draw pile is empty).</summary>
    private static SimPlay Draws(int count, int? player = null) => new()
    {
        Name = "Draw", HandCard = 1, HandDelta = player is null or Who.You ? -1 : 0, PileProfile = new SimDrawCard("drawer") { Type = SimCardType.Skill },
        Body = { new CardEventAction(CardEvent.Drawn, count) { Player = player } },
    };

    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var played, out _);
        return played;
    }

    [Fact]
    public void ItsPickTakesItsAmountIntoYourHandBeforeTheDrawGoesOn()
    {
        // Three plain cards shuffled in: Stratagem 2 takes two into your hand, and the draw takes the third. Every card is plain: one way.
        var branch = Assert.Single(Played(Board(amount: 2, hand: 5, (Plain, 3)), Draws(count: 1)));
        Assert.Equal(5 - 1 + 2 + 1, branch.You.HandCount);
        Assert.Equal(0, branch.You.Draw!.Count);
        Assert.True(branch.FiredAny.Has(PowerId.Stratagem.Name));
        Assert.True(branch.FlashedAny.Has(PowerId.Stratagem.Name));
        // Without it, the draw takes one and two stay in the pile.
        var plain = Assert.Single(Played(Board(amount: 0, hand: 5, (Plain, 3)), Draws(count: 1)));
        Assert.Equal(5, plain.You.HandCount);
        Assert.Equal(2, plain.You.Draw!.Count);
    }

    [Fact]
    public void WhatItTakesIsYourPickABranchPerWay()
    {
        // A Burn and two plain cards shuffled in, Stratagem 1, then the draw of one: you pick the Burn or a plain card, then the draw takes one of the
        // two left. Each way leaves one card in the pile: a plain one where the Burn was picked or drawn, the Burn in some ways where it wasn't.
        var played = Played(Board(amount: 1, hand: 5, (Burn, 1), (Plain, 2)), Draws(count: 1));
        Assert.True(played.Count >= 2, $"{played.Count} branches");
        Assert.All(played, branch => Assert.NotEmpty(branch.Choices));
        Assert.All(played, branch => Assert.Equal(5 - 1 + 1 + 1, branch.You.HandCount));
        // The pile after: one card, the Burn picked or drawn in some ways, not in others.
        Assert.All(played, branch => Assert.Equal(1, branch.You.Draw!.Count));
        Assert.Contains(played, branch => branch.You.Draw!.Rest.All(group => group.Card.Key == "plain"));
        Assert.Contains(played, branch => branch.You.Draw!.Rest.Any(group => group.Card.Key == "burn"));
    }

    [Fact]
    public void ItsPickCountsTheKnownTopAndTheRestAlike()
    {
        // A Burn known on top and two plain cards beneath, Stratagem's pick of three: every card, from both parts of the pile.
        var state = new SimState();
        state.You.Draw = new SimDrawPile { Top = new() { Burn }, Rest = { new SimDrawGroup(Plain, 2) } };
        var branch = Assert.Single(SimEngine.PickFromDrawToHand(state, Who.You, count: 3));
        Assert.Equal(3, branch.You.HandCount);
        Assert.Equal(0, branch.You.Draw!.Count);
    }

    /// <summary>
    /// Ki Chant's pile as it shuffles (decision #722: SimDrawPile.MixedTop): the cards held on top for its put-back are shuffled in with the rest in the game,
    /// so a pick of their profile takes one of them by their share of the profile's copies there (TakeOneOfAProfile), the known top card below them aside.
    /// </summary>
    [Theory]
    [InlineData(1, 0.25)]
    [InlineData(2, 0.4)]
    public void APickOfAProfileHeldOnTopTakesAHeldCopyByItsShare(int mixedTop, double heldShare)
    {
        var state = new SimState();
        state.You.Draw = new SimDrawPile { Top = new() { Plain, Plain }, Rest = { new SimDrawGroup(Plain, 3) }, MixedTop = mixedTop };
        var branches = SimEngine.PickFromDrawToHand(state, Who.You, count: 1).ToList();
        Assert.Equal(2, branches.Count);
        Assert.Equal(1.0, branches.Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(heldShare, Assert.Single(branches, branch => branch.You.Draw!.Top.Count == 1).Weight, precision: 9);
        Assert.Equal(2, Assert.Single(branches, branch => branch.You.Draw!.Top.Count == 2).You.Draw!.Rest.Sum(group => group.Count));
        Assert.All(branches, branch => Assert.Equal(1, branch.You.HandCount));
    }

    [Fact]
    public void APickOfAProfileHeldOnlyOnTopTakesThatCopy()
    {
        // A plain card held for the put-back and a Burn beneath in the rest, a pick of one: picking the plain card takes the held one, one way (no
        // branch of no weight for a copy in the rest there isn't); picking the Burn the other.
        var state = new SimState();
        state.You.Draw = new SimDrawPile { Top = new() { Plain }, Rest = { new SimDrawGroup(Burn, 1) }, MixedTop = 1 };
        var branches = SimEngine.PickFromDrawToHand(state, Who.You, count: 1).ToList();
        Assert.Equal(2, branches.Count);
        Assert.All(branches, branch => Assert.True(branch.Weight > 0));
    }

    [Fact]
    public void APickOfTheKnownCardBeneathTheHeldOnesLeavesThemHeld()
    {
        // A plain card held for the put-back, a Burn known beneath it (the card a shuffle puts on top) and two plain cards in the rest, a pick of one:
        // picking the Burn takes it from beneath the held card, which is still held (and still first); picking a plain card, a held one by its share
        // (1 of 3) lowers the count, one from the rest leaves it.
        var state = new SimState();
        state.You.Draw = new SimDrawPile { Top = new() { Plain, Burn }, Rest = { new SimDrawGroup(Plain, 2) }, MixedTop = 1 };
        var branches = SimEngine.PickFromDrawToHand(state, Who.You, count: 1).ToList();
        var burnPicked = Assert.Single(branches, branch => branch.You.Draw!.Top.All(card => card.Key != "burn"));
        Assert.Equal(1, burnPicked.You.Draw!.MixedTop);
        Assert.Equal("plain", Assert.Single(burnPicked.You.Draw.Top).Key);
        Assert.Contains(branches, branch => branch.You.Draw!.MixedTop == 0 && branch.You.Draw.Top.Count == 1);
        Assert.Contains(branches, branch => branch.You.Draw!.MixedTop == 1 && branch.You.Draw.Top.Count == 2);
    }

    [Fact]
    public void APileOfFewerCardsGivesEveryOne()
    {
        // Stratagem 3 with two cards shuffled in: both, no pick to make; the draw then finds none.
        var branch = Assert.Single(Played(Board(amount: 3, hand: 5, (Plain, 1), (Burn, 1)), Draws(count: 1)));
        Assert.Empty(branch.Choices);
        Assert.Equal(5 - 1 + 2, branch.You.HandCount);
        Assert.Equal(0, branch.You.Draw!.Count);
    }

    [Fact]
    public void AFullHandSendsTheRestToTheDiscardPile()
    {
        // Nine cards, the draw card played (eight): Stratagem 3 takes two into the hand (ten), the third to the discard pile (CardPileCmd.Add).
        var branch = Assert.Single(Played(Board(amount: 3, hand: 9, (Plain, 4)), Draws(count: 1)));
        Assert.Equal(10, branch.You.HandCount);
        Assert.Equal(1, branch.You.Draw!.Count);
        // The draw card and the third picked.
        Assert.Equal(2, branch.You.Draw.DiscardCount);
    }

    [Fact]
    public void ATeammatesShuffleIsntYours()
    {
        // Stratagem on you; your teammate's draw shuffles their pile: their shuffle, not yours (player != base.Owner.Player). Nothing taken.
        var state = Board(amount: 2, hand: 5);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3, Draw = new SimDrawPile { Discard = { new SimDrawGroup(Plain, 3) } } });
        var branch = Assert.Single(Played(state, Draws(count: 1, player: Who.Teammate(teammateIndex: 0))));
        Assert.False(branch.FiredAny.Has(PowerId.Stratagem.Name));
        Assert.Equal(4, branch.Teammates[0].HandCount);
        Assert.Equal(2, branch.Teammates[0].Draw!.Count);
    }

    [Fact]
    public void ATeammatesStratagemPicksIntoTheirHand()
    {
        var state = Board(amount: 0, hand: 5);
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3, Draw = new SimDrawPile { Discard = { new SimDrawGroup(Plain, 3) } } };
        mate.Powers = mate.Powers.With(PowerId.Stratagem, amount: 1);
        state.Teammates.Add(mate);
        var branch = Assert.Single(Played(state, Draws(count: 1, player: Who.Teammate(teammateIndex: 0))));
        Assert.Equal(3 + 1 + 1, branch.Teammates[0].HandCount);
        Assert.Equal(1, branch.Teammates[0].Draw!.Count);
        Assert.Equal(5, branch.You.HandCount);
    }

    [Fact]
    public void ADrawPileNotReadMakesItsPickUnknown()
    {
        // A shuffle the adapter saw coming on a pile it didn't read (a teammate's draw: SimAdapter's Shuffled event): what the pick takes isn't known.
        var state = Board(amount: 0, hand: 5);
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3 };
        mate.Powers = mate.Powers.With(PowerId.Stratagem, amount: 1);
        state.Teammates.Add(mate);
        var shuffle = new SimPlay { Name = "Shuffle", Body = { new CardEventAction(CardEvent.Shuffled, Count: 1) { Player = Who.Teammate(teammateIndex: 0) } } };
        var branch = Assert.Single(Played(state, shuffle));
        Assert.NotNull(branch.Unmodelled);
    }
}
