using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The crossed potion tag for cards a full hand turns away (decision #584, the owner's request): CardPileCmd.Add sends a card added to a hand holding
/// CardPile.MaxCardsInHand cards to its owner's discard pile instead (isFullHandAdd). The simulator logs each card it gives a hand (made into it, or moved
/// there from a pile: never a draw) that a full hand turns away (SimKeys.TurnedAwayFromHand), and that some joined (SimKeys.JoinedHand), under the hand's
/// owner; PotionTabs.HandFull reads the use's outcomes: the most likely count where some outcome turns one away, the cross alone where none fit.
/// </summary>
public class HandFullPotionTests
{
    private static SimState Fight(int hand)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40, Hits = new() { 6 }, IntendsToAttack = true } } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.Potions = 2;
        state.You.HandCount = hand;
        return state;
    }

    private static SimPlay Potion(string name, params SimAction[] body)
    {
        var play = new SimPlay { Name = name, TargetId = Who.You, Potion = new SimPotionUse(name, Who.You, Target: Who.You) };
        play.Body.AddRange(body);
        return play;
    }

    /// <summary>Pot of Ghouls: Soul.CreateInHand(target.Player, Cards: 2): two Souls made into the target's hand, one after the other.</summary>
    private static SimPlay PotOfGhouls() =>
        Potion("PotOfGhouls", new CardEventAction(CardEvent.Generated, Count: 2) { Indirect = true, JoinsHand = true, Card = new SimCard("Soul", SimCardType.Skill) });

    /// <summary>Colorless Potion: a pick of one of three you may skip (FromChooseACardScreen, canSkip), then AddGeneratedCardToCombat to the hand.</summary>
    private static SimPlay ColorlessPotion() =>
        Potion("ColorlessPotion", new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, YouMaySkip = true });

    private static HandFullOutcome Used(SimState state, SimPlay potion) => PotionTabs.HandFull(SimSearch.PlayOnly(state, potion).SearchAll(), Who.You);

    [Fact]
    public void SomeOfItsCardsFitTheRestShowHowManyYouDontGet()
    {
        // A hand of 9: the first Soul fits, the second goes to your discard pile. The tag shows -1.
        var used = Used(Fight(hand: 9), PotOfGhouls());
        Assert.Equal(1, used.Shown);
        Assert.False(used.NoneFit);
        Assert.Equal(-1, used.Number);
        Assert.Equal((1, 1), (used.Least, used.Most));
        Assert.True(used.Allows(turnedAway: 1));
        Assert.False(used.Allows(turnedAway: 0));
    }

    [Fact]
    public void NoneOfItsCardsFitTheCrossAlone()
    {
        var used = Used(Fight(hand: 10), PotOfGhouls());
        Assert.Equal(2, used.Shown);
        Assert.True(used.NoneFit);
        Assert.Null(used.Number);
        Assert.Equal((2, 2), (used.Least, used.Most));
    }

    [Fact]
    public void ARoomyHandHasNoTag()
    {
        var used = Used(Fight(hand: 8), PotOfGhouls());
        Assert.Null(used.Shown);
        Assert.Null(used.Number);
        Assert.Equal((0, 0), (used.Least, used.Most));
        Assert.True(used.Allows(turnedAway: 0));
    }

    [Fact]
    public void APickYouMaySkipCountsAsTheCardYouWouldTake()
    {
        // Decision #408: whether you take it is your later pick; the tag counts the card you'd take, so a full hand turns it away.
        var used = Used(Fight(hand: 10), ColorlessPotion());
        Assert.Equal(1, used.Shown);
        Assert.True(used.NoneFit);
        Assert.Null(Used(Fight(hand: 9), ColorlessPotion()).Shown);
    }

    [Fact]
    public void ASkippedPickIsHeldToTheOutcomeWhereYouSkip()
    {
        // Skipped (FromChooseACardScreen returns null), Colorless Potion makes no card: none turned away, whatever the hand. The check holds a skip to that.
        var full = Used(Fight(hand: 10), ColorlessPotion());
        Assert.True(full.Allows(turnedAway: 1));
        Assert.False(full.Allows(turnedAway: 0));
        Assert.Equal((0, 0), (full.SkippedLeast, full.SkippedMost));
        Assert.True(full.AllowsSkipped(turnedAway: 0));
        Assert.False(full.AllowsSkipped(turnedAway: 1));
        Assert.True(Used(Fight(hand: 9), ColorlessPotion()).AllowsSkipped(turnedAway: 0));
    }

    [Fact]
    public void ASkippedPickLeavesTheCardsItsUseMakesAnyway()
    {
        // Two Souls and a pick you may skip, into a full hand: three turned away taken, two skipped (the Souls are made whatever you pick).
        var potion = Potion("SoulsAndAPick",
            new CardEventAction(CardEvent.Generated, Count: 2) { Indirect = true, JoinsHand = true, Card = new SimCard("Soul", SimCardType.Skill) },
            new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, YouMaySkip = true });
        var full = Used(Fight(hand: 10), potion);
        Assert.Equal((3, 3), (full.Least, full.Most));
        Assert.Equal((2, 2), (full.SkippedLeast, full.SkippedMost));
        Assert.False(full.AllowsSkipped(turnedAway: 3));
        Assert.False(full.SkipNotFollowed);
        // A pick first that joins a hand of 9 leaves the Souls no room only if you took it: whether you did is your pick, so past it is unknown, and the
        // outcome where you skip isn't followed (the check says so rather than compare).
        var pickFirst = Potion("PickThenSouls",
            new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, YouMaySkip = true },
            new CardEventAction(CardEvent.Generated, Count: 2) { Indirect = true, JoinsHand = true, Card = new SimCard("Soul", SimCardType.Skill) });
        var nine = Used(Fight(hand: 9), pickFirst);
        Assert.True(nine.Unknown);
        Assert.True(nine.SkipNotFollowed);
    }

    [Fact]
    public void ItsCardsArriveAfterWhatTheUseDoesFirst()
    {
        // A draw of 2 into a hand of 7 fills it to 9 before the use makes its two cards: one fits. A draw isn't a card given (a full hand leaves it in the
        // pile), so it neither joins nor is turned away in the log.
        var state = Fight(hand: 7);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        var potion = Potion("DrawThenMake",
            new CardEventAction(CardEvent.Drawn, Count: 2) { Indirect = true, JoinsHand = true },
            new CardEventAction(CardEvent.Generated, Count: 2) { Indirect = true, JoinsHand = true });
        Assert.Equal(-1, Used(state, potion).Number);
        // Drawing into a full hand turns nothing away.
        var drawOnly = Used(Fight(hand: 10), Potion("SwiftPotion", new CardEventAction(CardEvent.Drawn, Count: 3) { Indirect = true, JoinsHand = true }));
        Assert.Null(drawOnly.Shown);
    }

    [Fact]
    public void ACardTakenFromYourDiscardPileIntoAFullHandIsTurnedAway()
    {
        // Liquid Memories: CardSelectCmd.FromCombatPile of your discard pile, then CardPileCmd.Add to your hand: a full one sends it back to your discard pile.
        var state = Fight(hand: 10);
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(new SimDrawCard("strike"), Count: 1) } };
        var take = new TakeToHandAction(1, new Dictionary<string, int> { ["strike"] = 1 }) { FromDiscard = true, JoinsHand = true };
        var used = Used(state, Potion("LiquidMemories", take));
        Assert.Equal(1, used.Shown);
        Assert.True(used.NoneFit);
        state.You.HandCount = 9;
        Assert.Null(Used(state, Potion("LiquidMemories", take)).Shown);
    }

    [Fact]
    public void ATeammatesHandIsCountedUnderThem()
    {
        // A card made into a teammate's hand (IntoHandOf: Largesse's, a potion thrown at them) is turned away by their full hand, logged under them.
        var state = Fight(hand: 3);
        state.Teammates.Add(new SimPlayer { Hp = 50, MaxHp = 50, HandCount = 10 });
        var teammate = Who.Teammate(teammateIndex: 0);
        var potion = Potion("ThrownAtATeammate", new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, IntoHandOf = teammate });
        var use = SimSearch.PlayOnly(state, potion).SearchAll();
        Assert.Equal(1, PotionTabs.HandFull(use, teammate).Shown);
        Assert.Null(PotionTabs.HandFull(use, Who.You).Shown);
    }

    [Fact]
    public void WhereOutcomesDifferTheMostLikelyCountShowsAndTheRangeHoldsEvery()
    {
        // Three outcomes: none turned away (weight 0.5), one with some fitting (0.3), two with none fitting (0.2). The tag shows where some outcome
        // turns a card away, with the most likely count of those: 1, some fitting (-1). The check holds the game to 0 to 2.
        static SimState Branch(double weight, int turnedAway, bool joined)
        {
            var branch = new SimState { Weight = weight };
            if (joined) branch.LogFired(SimKeys.JoinedHand, owner: Who.You);
            for (var i = 0; i < turnedAway; i++) branch.LogFired(SimKeys.TurnedAwayFromHand, owner: Who.You);
            return branch;
        }
        var use = new SimOutcome { Branches = { Branch(weight: 0.5, turnedAway: 0, joined: true), Branch(weight: 0.3, turnedAway: 1, joined: true), Branch(weight: 0.2, turnedAway: 2, joined: false) } };
        var outcome = PotionTabs.HandFull(use, Who.You);
        Assert.Equal(-1, outcome.Number);
        Assert.Equal((0, 2), (outcome.Least, outcome.Most));
        Assert.True(outcome.Allows(turnedAway: 2));
        Assert.False(outcome.Allows(turnedAway: 3));
        // A tie goes to the higher count.
        var tied = new SimOutcome { Branches = { Branch(weight: 0.5, turnedAway: 1, joined: true), Branch(weight: 0.5, turnedAway: 2, joined: true) } };
        Assert.Equal(-2, PotionTabs.HandFull(tied, Who.You).Number);
    }

    [Fact]
    public void PastSomethingNotModelledMoreMayBeTurnedAway()
    {
        var branch = new SimState { Unmodelled = "something not modelled" };
        branch.LogFired(SimKeys.TurnedAwayFromHand, owner: Who.You);
        var outcome = PotionTabs.HandFull(new SimOutcome { Branches = { branch } }, Who.You);
        Assert.True(outcome.Unknown);
        Assert.True(outcome.Allows(turnedAway: 3));
        Assert.False(outcome.Allows(turnedAway: 0));
    }
}
