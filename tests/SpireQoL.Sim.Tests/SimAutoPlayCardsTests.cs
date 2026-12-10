using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards in your piles a card plays (AutoPlayCardsAction, decision #360; decompile v0.114.0: CardCmd.AutoPlay from Uproar's draw pile Attack, Beat
/// Down's discard pile Attacks, Eidolon's and Knife Trap's exhaust pile cards, The Fool's and Cho Chorus' hand cards): the cards its filter lets through,
/// a random one a branch per card by its count, a list each in turn, each played free with its own play, then gone where a played card goes.
/// </summary>
public class SimAutoPlayCardsTests
{
    private const string Key = "Card#0";

    private static SimPlay Hits(int damage, int target = 1, int handCard = 0, bool exhausts = false)
    {
        var play = new SimPlay
        {
            Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandDelta = handCard == 0 ? 0 : -1, HandCard = handCard, TargetId = target,
            Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack) { HandId = handCard, ExhaustsSelf = exhausts }, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [target] = damage }, Fixed = true }) },
        };
        if (exhausts) play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1));
        return play;
    }

    private static SimPlay Blocks(int block, int handCard = 0) => new()
    {
        Name = "DefendIronclad", AutoPlay = true, HandDelta = handCard == 0 ? 0 : -1, HandCard = handCard, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill) { HandId = handCard }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new GainBlockAction(Times: 1, block, SimProps.Move) },
    };

    private static readonly IReadOnlyList<string> Listed = new[] { Key };
    private static readonly SimDrawCard Strike = new("strike") { AutoPlayedBy = Listed, FromPile = new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 6) } } };
    private static readonly SimDrawCard Defend = new("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } } };

    private static SimState Board(List<SimDrawGroup>? rest = null, List<SimDrawGroup>? discard = null)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 }, new SimEnemy { Id = 2, Name = "E2", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.PileAutoPlays = new SimPileAutoPlays(Listed) { FromHand = true };
        state.You.Draw = new SimDrawPile { Rest = rest ?? new(), Discard = discard ?? new() };
        return state;
    }

    private static SimPlay Card(AutoPlayCardsAction action, int target = Who.None) => new()
    {
        Name = "Card", HandCard = 7, HandDelta = -1, TargetId = target,
        Card = new SimCardPlay(new SimCard("Card", SimCardType.Skill) { HandId = 7 }, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { action },
    };

    [Fact]
    public void ARandomCardOfTheDrawPileItsFilterLetsThroughPlaysAtARandomEnemy()
    {
        // Uproar: an Attack of your draw pile (a Strike, 1 of the 3 cards there, the only Attack), at either enemy (CardCmd.AutoPlay given none).
        var strike = Strike with { FromPile = new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 6, target: 1), Hits(damage: 6, target: 2) } } };
        var played = ThePlay.Leaves(Board(rest: new() { new SimDrawGroup(strike, 1), new SimDrawGroup(Defend, 2) }), Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        Assert.Equal(2, played.Count);
        Assert.All(played, branch => Assert.Equal(94, branch.Enemy(id: 1)!.Hp + branch.Enemy(id: 2)!.Hp));
        Assert.All(played, branch => Assert.Equal(2, branch.You.Draw!.Count));
        Assert.All(played, branch => Assert.Equal(1 + 1, branch.You.Draw!.DiscardCount)); // the Strike, and the card played once played
        Assert.All(played, branch => Assert.Null(branch.Unmodelled));
    }

    [Fact]
    public void ARandomPickIsABranchPerProfileByItsCount()
    {
        var other = Strike with { Key = "other", FromPile = new SimHandCard { Name = "Other", IsAttack = true, Plays = { Hits(damage: 10) } } };
        var outcome = SimEngine.Run(Board(rest: new() { new SimDrawGroup(Strike, 3), new SimDrawGroup(other, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        var ten = outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 40);
        Assert.Equal(0.25, ten.Low, precision: 9);
    }

    [Fact]
    public void ARandomPickAndAShuffledListKeepTheirBranchForTheirLastOption()
    {
        // The pick from your draw pile and the next card of a shuffled list keep the branch they roll from for their last option, as every roll's
        // (decisions #498, #502): two profiles make one copy where they made two, the same shares as before.
        var other = Strike with { Key = "other", FromPile = new SimHandCard { Name = "Other", IsAttack = true, Plays = { Hits(damage: 10) } } };
        var drawn = SimEngine.Run(Board(rest: new() { new SimDrawGroup(Strike, 3), new SimDrawGroup(other, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        Assert.Equal(1, drawn.Copies);
        Assert.Equal(0.25, drawn.Chance(branch => branch.Enemy(id: 1)!.Hp == 40).Low, precision: 9);
        var listed = SimEngine.Run(Board(discard: new() { new SimDrawGroup(Strike, 2), new SimDrawGroup(other, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 1)));
        Assert.Equal(1, listed.Copies);
        Assert.Equal(1.0 / 3, listed.Chance(branch => branch.Enemy(id: 1)!.Hp == 40).Low, precision: 9);
    }

    [Fact]
    public void WithNoCardItsFilterLetsThroughItsFallbackFindsOneThatGoesUnplayed()
    {
        // Uproar with only an Unplayable Attack: found by its second filter, it goes to the discard pile unplayed (CardCmd.AutoPlay).
        var unplayable = new SimDrawCard("unplayable") { AutoPlayedBy = new[] { Key + "/else" }, FromPile = new SimHandCard { Name = "Unplayable" } };
        var played = ThePlay.Leaves(Board(rest: new() { new SimDrawGroup(unplayable, 1), new SimDrawGroup(Defend, 1) }),
            Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1) { Fallback = Key + "/else" }));
        var branch = Assert.Single(played);
        Assert.Equal(1, branch.You.Draw!.Count);
        Assert.Equal(1 + 1, branch.You.Draw.DiscardCount); // the Unplayable card, and the card played once played
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void NoCardThereIsNoPlay()
    {
        var outcome = SimEngine.Run(Board(rest: new() { new SimDrawGroup(Defend, 2) }), Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(0, branch.AutoPlayed);
    }

    [Fact]
    public void AShuffledListOfTheDiscardPilePlaysAtMostItsCountNoCardTwice()
    {
        // Beat Down: 3 of the discard pile's Attacks, shuffled: its 2 Strikes, each once (played, each goes back to the discard pile).
        var played = ThePlay.Leaves(Board(discard: new() { new SimDrawGroup(Strike, 2), new SimDrawGroup(Defend, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 3)));
        var branch = Assert.Single(played);
        Assert.Equal(38, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(3 + 1, branch.You.Draw!.DiscardCount); // and the card played, once played
        Assert.Equal(2, branch.AutoPlayed);
        Assert.Null(branch.You.PileAutoPlays!.Listed);
    }

    [Fact]
    public void AShuffledListIsABranchPerCardLeftByItsCount()
    {
        var other = Strike with { Key = "other", FromPile = new SimHandCard { Name = "Other", IsAttack = true, Plays = { Hits(damage: 10) } } };
        var outcome = SimEngine.Run(Board(discard: new() { new SimDrawGroup(Strike, 2), new SimDrawGroup(other, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 1)));
        var ten = outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 40);
        Assert.Equal(1.0 / 3, ten.Low, precision: 9);
    }

    [Fact]
    public void BranchesWhoseDiscardPilesHoldDifferentCardsStayApart()
    {
        // A random take from the discard pile (Strike or the other Attack, one each), then Beat Down's 1 Attack from what's left: the branches differ
        // only in which card the discard pile still holds, and that decides the play (6 or 10), so they mustn't merge.
        var other = Strike with { Key = "other", FromPile = new SimHandCard { Name = "Other", IsAttack = true, Plays = { Hits(damage: 10) } } };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 1));
        play.Body.Insert(0, new TakeToHandAction(Count: 1, new Dictionary<string, int> { ["strike"] = 1, ["other"] = 1 }) { Random = true, FromDiscard = true });
        var outcome = SimEngine.Run(Board(discard: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(other, 1) }), play);
        Assert.Equal(0.5, outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 40).Low, precision: 9);
        Assert.Equal(0.5, outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 44).Low, precision: 9);
    }

    [Fact]
    public void TheDiscardPilesCardsAreInTheBranchKeyInAnyOrder()
    {
        var other = Strike with { Key = "other" };
        SimState With(params SimDrawGroup[] discard) => Board(discard: discard.ToList());
        // The same cards in another order: one key (a card played from a pile joins the end of its list).
        Assert.Equal(With(new SimDrawGroup(Strike, 1), new SimDrawGroup(other, 2)).Key(), With(new SimDrawGroup(other, 2), new SimDrawGroup(Strike, 1)).Key());
        // The same count, different cards: two keys.
        Assert.NotEqual(With(new SimDrawGroup(Strike, 2), new SimDrawGroup(other, 1)).Key(), With(new SimDrawGroup(Strike, 1), new SimDrawGroup(other, 2)).Key());
        Assert.NotEqual(With(new SimDrawGroup(Strike, 1)).Key(), With(new SimDrawGroup(other, 1)).Key());
    }

    [Fact]
    public void TheExhaustPilesListedCardsPlayAtThePlaysTargetAndThoseThatExhaustGoBack()
    {
        // Knife Trap+ at enemy 2: each Shiv in the exhaust pile, upgraded first, at its target; a Shiv exhausts itself, so it's back there after.
        var shiv = new SimDrawCard("shiv")
        {
            AutoPlayedBy = Listed,
            FromPile = new SimHandCard { Name = "Shiv", IsAttack = true, Plays = { Hits(damage: 4, target: 1, exhausts: true), Hits(damage: 4, target: 2, exhausts: true) } },
            FromPileUpgraded = new SimHandCard { Name = "Shiv", IsAttack = true, Plays = { Hits(damage: 6, target: 1, exhausts: true), Hits(damage: 6, target: 2, exhausts: true) } },
        };
        var state = Board();
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard> { shiv, shiv, Defend } };
        state.You.ExhaustPile = 3;
        var outcome = SimEngine.Run(state, Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0) { AtTarget = true, Upgraded = true }, target: 2));
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(38, branch.Enemy(id: 2)!.Hp);
        Assert.Equal(3, branch.You.ExhaustPile);
        Assert.Equal(3, branch.You.PileAutoPlays!.ExhaustCards!.Count);
        Assert.Equal(2, branch.You.PileAutoPlays!.ExhaustCards!.Count(card => card.Key == "shiv|upgraded"));
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ACardOfYourHandThatExhaustsItselfJoinsTheExhaustPilesListForALaterPlayFromThere()
    {
        // A card that plays the Shiv in your hand (it exhausts itself: CardCmd.Exhaust at its result location), then every card of your exhaust pile
        // (Eidolon's way): the Shiv, now at the end of that pile's list, plays again from there, and is back once it exhausts.
        var shiv = new SimDrawCard("shiv") { AutoPlayedBy = Listed, FromPile = new SimHandCard { Name = "Shiv", IsAttack = true, Plays = { Hits(damage: 4, exhausts: true) } } };
        var state = Board();
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard>() };
        var handShiv = Hits(damage: 4, handCard: 5, exhausts: true);
        handShiv.ExhaustProfile = shiv;
        state.You.AutoHand = new() { InHand(id: 5, handShiv) };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Each, Count: 0));
        play.Body.Add(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
        var branch = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Equal(42, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal("shiv", Assert.Single(branch.You.PileAutoPlays!.ExhaustCards!).Key);
        Assert.Null(branch.Unmodelled);

        // Its exhausted profile not read: the pile's list falls behind its count, and the play from there is unknown.
        handShiv.ExhaustProfile = null;
        Assert.NotNull(Assert.Single(SimEngine.Run(state, play).Branches).Unmodelled);
    }

    [Fact]
    public void AnExhaustPilesCardThatDoesntExhaustItselfGoesToTheDiscardPile()
    {
        // Eidolon: an Ethereal Strike in the exhaust pile plays, then goes to the discard pile.
        var state = Board();
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard> { Strike } };
        state.You.ExhaustPile = 1;
        var played = ThePlay.Leaves(state, Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0)));
        var branch = Assert.Single(played);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(0, branch.You.ExhaustPile);
        Assert.Empty(branch.You.PileAutoPlays!.ExhaustCards!);
        Assert.Equal(1 + 1, branch.You.Draw!.DiscardCount); // the Strike, and the card played once played
    }

    [Fact]
    public void AnExhaustPileWithCardsNotFollowedOneByOneIsUnknown()
    {
        // A card exhausted earlier in the simulation joined only the count: the list isn't complete.
        var state = Board();
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard> { Strike } };
        state.You.ExhaustPile = 2;
        var outcome = SimEngine.Run(state, Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0)));
        Assert.NotNull(Assert.Single(outcome.Branches).Unmodelled);
    }

    /// <summary>A Shiv as it is in your exhaust pile (listed: Knife Trap's Shivs, Eidolon's Ethereal cards), dealing <paramref name="damage"/>, exhausting itself.</summary>
    private static SimDrawCard ExhaustedShiv(string key, int damage) =>
        new(key) { AutoPlayedBy = Listed, FromPile = new SimHandCard { Name = "Shiv", IsAttack = true, Plays = { Hits(damage, exhausts: true) } } };

    /// <summary>A card of your hand as its profile is, carrying what it is once exhausted (decision #735: SimDrawCard.Exhausted).</summary>
    private static SimDrawCard InHandExhaustingAs(SimDrawCard exhausted) => new("in hand: " + exhausted.Key) { Type = SimCardType.Attack, Exhausted = exhausted };

    private static readonly SimDrawCard Unlisted = new("unlisted") { Type = SimCardType.Skill, Exhausted = SimDrawCard.UnlistedExhausted };

    /// <summary>
    /// <paramref name="take"/> of your hand of <paramref name="hand"/> (the card played besides), then every card of your exhaust pile its filter lets through
    /// (Knife Trap's Shivs), the exhaust pile empty before.
    /// </summary>
    private static List<SimState> ExhaustsThenPlaysTheExhaustPile(TakeFromHandAction take, params SimDrawGroup[] hand)
    {
        var state = Board();
        state.You.HandCount = 1 + hand.Sum(group => group.Count);
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard>() };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
        play.Body.Insert(0, take with { Event = CardEvent.Exhausted, PickedFrom = hand });
        return SimEngine.Run(state, play).Branches.ToList();
    }

    [Fact]
    public void ACardYouPickToExhaustJoinsTheExhaustPilesListForALaterPlayFromThere()
    {
        // Burning Pact on a Shiv, then Knife Trap: the Shiv, exhausted as it is, plays from your exhaust pile and is back once it exhausts (decision #735).
        // Before: it joined only the pile's count, and the play from there was unknown.
        var shiv = ExhaustedShiv("shiv", damage: 4);
        var after = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Pick) { Most = 1 }, new SimDrawGroup(InHandExhaustingAs(shiv), Count: 1));
        var branch = Assert.Single(after);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(46, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal("shiv", Assert.Single(branch.You.PileAutoPlays!.ExhaustCards!).Key);
    }

    [Fact]
    public void CardsRolledToExhaustJoinTheExhaustPilesListInTheOrderRolled()
    {
        // True Grit+ twice over a Shiv and a plain card (a roll: the order is the roll's), then Knife Trap: the Shiv plays from there in either order.
        var after = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Random) { Most = 2 },
            new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv", damage: 4)), Count: 1), new SimDrawGroup(Unlisted, Count: 1));
        Assert.All(after, branch => Assert.Null(branch.Unmodelled));
        Assert.All(after, branch => Assert.Equal(46, branch.Enemy(id: 1)!.Hp));
        Assert.All(after, branch => Assert.Equal(2, branch.You.PileAutoPlays!.ExhaustCards!.Count));
    }

    [Fact]
    public void YourWholeHandExhaustedJoinsTheListWhereTheCardsListedThereAreAlike()
    {
        // Fiend Fire on two Shivs and a plain card, then Knife Trap: the hand's order isn't held, but every card a play from there lists is a Shiv, so
        // any order lists the same cards: both play.
        var shiv = ExhaustedShiv("shiv", damage: 4);
        var alike = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Each),
            new SimDrawGroup(InHandExhaustingAs(shiv), Count: 2), new SimDrawGroup(Unlisted, Count: 1));
        var branch = Assert.Single(alike);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(42, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(3, branch.You.PileAutoPlays!.ExhaustCards!.Count);

        // A Shiv and a Shiv that deals more: which plays first isn't held, so the list isn't, and the play from there is unknown as before.
        var differ = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Each),
            new SimDrawGroup(InHandExhaustingAs(shiv), Count: 1), new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv+", damage: 6)), Count: 1));
        Assert.All(differ, other => Assert.NotNull(other.Unmodelled));
    }

    [Fact]
    public void SeveralCardsYouPickToExhaustJoinTheListOnlyWhereTheCardsListedThereAreAlike()
    {
        // Two Shivs that differ, picked: the order you pick them in isn't held, so a play from there is unknown; two alike, both play.
        var differ = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Pick) { Most = 2 },
            new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv", damage: 4)), Count: 1), new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv+", damage: 6)), Count: 1));
        Assert.All(differ, branch => Assert.NotNull(branch.Unmodelled));
        var alike = ExhaustsThenPlaysTheExhaustPile(new TakeFromHandAction(HandTakeWay.Pick) { Most = 2 },
            new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv", damage: 4)), Count: 2), new SimDrawGroup(Unlisted, Count: 1));
        Assert.All(alike, branch => Assert.Null(branch.Unmodelled));
        Assert.Contains(alike, branch => branch.Enemy(id: 1)!.Hp == 42);
    }

    [Fact]
    public void ACardExhaustedFromYourDrawPileJoinsTheList()
    {
        // Cleanse on the Shiv in your draw pile, then Knife Trap: the Shiv plays from your exhaust pile (decision #735).
        var state = Board(rest: new() { new SimDrawGroup(InHandExhaustingAs(ExhaustedShiv("shiv", damage: 4)), Count: 1) });
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard>() };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
        play.Body.Insert(0, new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, FromDrawPile = true });
        var branch = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(46, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ACardAutoPlayedFromYourDrawPileThatExhaustsJoinsTheList()
    {
        // Havoc plays the Strike on top of your draw pile and exhausts it, then Eidolon's way: the Strike plays again from your exhaust pile (decision #735).
        // Before: it joined only the pile's count.
        var strikeThere = Strike;
        var state = Board(rest: new() { new SimDrawGroup(Strike with { Key = "strike in draw pile", Exhausted = strikeThere }, Count: 1) });
        state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard>() };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
        play.Body.Insert(0, new AutoPlayFromDrawAction(Count: 1) { ForceExhaust = true });
        var branch = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(38, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void AnUpgradeOfYourExhaustPileGivesEachListedCardItsUpgradedProfile()
    {
        // Apotheosis, then Knife Trap: the Shiv in your exhaust pile plays as the Shiv+ it is now (its upgraded profile, read at the board: decision #363),
        // where it was `?` (decision #744). A card there that can be upgraded whose upgrade isn't read, or random cards upgraded (Dampen's give-back), is
        // still unknown once played from there; one that can't be upgraded plays as it is.
        var shiv = ExhaustedShiv("shiv", damage: 4) with { Upgradable = true, UpgradedTo = ExhaustedShiv("shiv+", damage: 6) };
        List<SimState> UpgradedThenPlayed(SimDrawCard exhausted, bool random = false)
        {
            var state = Board();
            state.You.PileAutoPlays = state.You.PileAutoPlays! with { ExhaustCards = new List<SimDrawCard> { exhausted } };
            state.You.ExhaustPile = 1;
            var play = Card(new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
            play.Body.Insert(0, new UpgradeCardsAction(UpgradedPiles.Exhaust, Source: "Apotheosis") { Random = random });
            return SimEngine.Run(state, play).Branches.ToList();
        }
        var branch = Assert.Single(UpgradedThenPlayed(shiv));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal("shiv+", Assert.Single(branch.You.PileAutoPlays!.ExhaustCards!).Key);
        Assert.NotNull(Assert.Single(UpgradedThenPlayed(shiv with { UpgradedTo = null })).Unmodelled);
        Assert.NotNull(Assert.Single(UpgradedThenPlayed(shiv, random: true)).Unmodelled);
        var upgradedAlready = Assert.Single(UpgradedThenPlayed(ExhaustedShiv("shiv+", damage: 6)));
        Assert.Null(upgradedAlready.Unmodelled);
        Assert.Equal(44, upgradedAlready.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ACardNoPlayFromYourExhaustPileListsIsPlainThere()
    {
        // Its profile there is the one unlisted profile: still plain, so it's no way of picking of its own (decision #735).
        Assert.True(new SimDrawCard("strike") { Exhausted = SimDrawCard.UnlistedExhausted }.Plain);
        Assert.False(InHandExhaustingAs(ExhaustedShiv("shiv", damage: 4)).Plain);
    }

    private static SimHandCard InHand(int id, SimPlay play, bool listed = true) =>
        new() { Id = id, Name = play.Name, IsAttack = play.IsAttack, AutoPlayedBy = listed ? Listed : null, Plays = { play } };

    [Fact]
    public void ARandomCardOfYourHandPlaysButNeverTheCardBeingPlayed()
    {
        // The Fool: one of your Strike and Defend (itself, card 7, in the play pile), each 1/2.
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, Hits(damage: 6, handCard: 5)), InHand(id: 6, Blocks(block: 5, handCard: 6)), InHand(id: 7, Blocks(block: 99, handCard: 7)) };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        var outcome = SimEngine.Run(state, play);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Equal(0.5, outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 44).Low, precision: 9);
        Assert.Equal(0.5, outcome.Chance(branch => branch.You.Block == 5).Low, precision: 9);
        Assert.All(ThePlay.Leaves(state, play), branch => Assert.Equal(3, branch.You.HandCount));
    }

    [Fact]
    public void EachListedCardOfYourHandPlaysInTurn()
    {
        // Cho Chorus: the Wah and Ki cards (5 and 6), not the other (8).
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, Hits(damage: 6, handCard: 5)), InHand(id: 6, Blocks(block: 5, handCard: 6)), InHand(id: 8, Blocks(block: 99, handCard: 8), listed: false) };
        var played = ThePlay.Leaves(state, Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Each, Count: 0)));
        var branch = Assert.Single(played);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(5, branch.You.Block);
        Assert.Equal(2, branch.AutoPlayed);
        Assert.Equal(2, branch.You.HandCount);
    }

    [Fact]
    public void AnAutoPlayTheBoardDidntReadForIsUnknown()
    {
        var state = Board(rest: new() { new SimDrawGroup(Strike, 1) });
        state.You.PileAutoPlays = null;
        var outcome = SimEngine.Run(state, Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        Assert.NotNull(Assert.Single(outcome.Branches).Unmodelled);
    }

    [Fact]
    public void ACardItsFilterCantBeAskedOfIsUnknown()
    {
        var unknown = Strike with { Key = "unknown", AutoPlayedBy = new[] { Key + "?" } };
        var outcome = SimEngine.Run(Board(rest: new() { new SimDrawGroup(unknown, 1) }), Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1)));
        Assert.NotNull(Assert.Single(outcome.Branches).Unmodelled);
    }

    [Fact]
    public void ItStopsOnceTheFightIsOver()
    {
        // Two Strikes for 30 at the one enemy left at 20: the first kills it, the second isn't played (CardCmd.AutoPlay does nothing then).
        var strike = Strike with { FromPile = new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 30) } } };
        var state = Board(discard: new() { new SimDrawGroup(strike, 2) });
        state.Enemies.RemoveAt(1);
        state.Enemies[0].Hp = 20;
        var outcome = SimEngine.Run(state, Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 3)));
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(1, branch.AutoPlayed);
    }
}
