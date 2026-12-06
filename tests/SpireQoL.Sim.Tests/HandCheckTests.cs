using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The hand check (decision #615): the cards a simulation holds for your hand's end-of-turn picks (SimPlayer.AutoHand, UnplayableHand), run from a play's
/// start state to its end, held to the game's hand there by class, upgrade, type and Ethereal; and the ways a play can leave those lists wrong, followed:
/// a take of yours that isn't followed card by card (SimPlayer.HandListsStale), a transform in place, a pick of yours upgraded, an Unplayable card your
/// lists don't hold.
/// </summary>
public class HandCheckTests
{
    private static SimHandCard Card(int id, string name, SimCardType type, bool upgraded = false, bool upgradable = true, bool ethereal = false) => new()
    {
        Id = id, Name = name, IsAttack = type == SimCardType.Attack, Cost = 1, LocalCost = 1,
        Card = new SimCard(name, type) { Upgraded = upgraded, Upgradable = upgradable, Ethereal = ethereal },
        Plays = { new SimPlay { Name = name, IsAttack = type == SimCardType.Attack, HandCard = id, HandDelta = -1 } },
    };

    /// <summary>A Stampede board (only Attacks are picked) whose hand lists hold <paramref name="cards"/>, your hand that many cards.</summary>
    private static SimState Stampede(params SimHandCard[] cards)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Stampede = 1;
        state.You.HandCount = cards.Length;
        state.You.AutoHand = cards.ToList();
        return state;
    }

    [Fact]
    public void TheSameHandHasNoDifference()
    {
        var predicted = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Defend", SimCardType.Skill));
        // The game's ids are its own: the check matches by the cards, not their ids.
        var game = Stampede(Card(id: 7, name: "Strike", SimCardType.Attack), Card(id: 8, name: "Defend", SimCardType.Skill));
        Assert.Null(HandCheck.NotChecked(predicted, game));
        Assert.Empty(HandCheck.Differences(predicted, game, "after play"));
    }

    [Fact]
    public void AnUpgradeOrEtherealTheListsMissIsADifference()
    {
        var predicted = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Bash", SimCardType.Attack));
        var game = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack, upgraded: true), Card(id: 2, name: "Bash", SimCardType.Attack, ethereal: true));
        var differences = HandCheck.Differences(predicted, game, "after play");
        Assert.Equal(2, differences.Count);
        Assert.Contains(differences, line => line == "after play hand: Strike predicted not upgraded Attack, actual upgraded Attack");
        Assert.Contains(differences, line => line == "after play hand: Bash predicted not upgraded Attack, actual not upgraded Attack Ethereal");
    }

    [Fact]
    public void ACardListedThatLeftYourHandIsADifferenceUnlessTheListsSaidSo()
    {
        var predicted = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Bash", SimCardType.Attack));
        var game = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack));
        Assert.Equal(new[] { "after play hand: Bash (not upgraded Attack) is listed, not in your hand" }, HandCheck.Differences(predicted, game, "after play"));
        predicted.You.HandListsStale = true;
        Assert.Empty(HandCheck.Differences(predicted, game, "after play"));
        // A card in your hand the lists lack is one either way.
        var missing = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Bash", SimCardType.Attack), Card(id: 3, name: "Anger", SimCardType.Attack));
        Assert.Equal(new[] { "after play hand: Anger (not upgraded Attack) is in your hand, the simulation doesn't list it" }, HandCheck.Differences(predicted, missing, "after play"));
    }

    [Fact]
    public void OnlyTheCardsAPickTakesAreCompared()
    {
        // Stampede picks Attacks: a Skill drawn doesn't join the lists, and isn't compared. With Simpleton every playable card is.
        var predicted = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack));
        var game = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Defend", SimCardType.Skill));
        Assert.Empty(HandCheck.Differences(predicted, game, "after play"));
        predicted.You.Simpleton = game.You.Simpleton = 1;
        Assert.Single(HandCheck.Differences(predicted, game, "after play"));
        // An Unplayable card your lists lack (one drawn with Simpleton isn't listed) isn't a difference: what reads them as your whole hand counts it first.
        game.You.AutoHand!.RemoveAt(1);
        game.You.UnplayableHand = new List<SimHandCard> { Card(id: 3, name: "Wound", SimCardType.Status) };
        Assert.Empty(HandCheck.Differences(predicted, game, "after play"));
        // One listed that has left your hand is.
        predicted.You.UnplayableHand = new List<SimHandCard> { Card(id: 4, name: "Dazed", SimCardType.Status), Card(id: 3, name: "Wound", SimCardType.Status) };
        Assert.Equal(new[] { "after play hand: Dazed (not upgraded Status Unplayable) is listed, not in your hand" }, HandCheck.Differences(predicted, game, "after play"));
    }

    [Fact]
    public void ItIsNotCheckedWhereThePicksAreAlreadyUnknownOrNoListsAreRead()
    {
        var predicted = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack));
        var game = Stampede();
        predicted.AutoPlaysUnknown = true;
        Assert.NotNull(HandCheck.NotChecked(predicted, game));
        Assert.Empty(HandCheck.Differences(predicted, game, "after play"));
        predicted.AutoPlaysUnknown = false;
        game.You.AutoHand = null;
        Assert.NotNull(HandCheck.NotChecked(predicted, game));
    }

    /// <summary>The play's branches as the play audit runs them (to the play's end, not the turn's).</summary>
    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.ApplyPlayTo(state, play, out var branches, out var truncated);
        Assert.False(truncated);
        return branches;
    }

    private static SimPlay Taking(TakeFromHandAction take) => new() { Name = "Taker", HandCard = 9, HandDelta = -1, Body = { take } };

    [Fact]
    public void ATakeOfYoursNotFollowedCardByCardMarksTheListsStale()
    {
        // An exhaust you pick from a hand of an Attack, a Skill and the card played, whose cards aren't read for it: Stampede's lists follow the Attack, the
        // Skill could be the card taken. The lists are kept (the picks still take from them), marked as maybe holding a card gone.
        var state = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Defend", SimCardType.Skill));
        state.You.HandCount = 3;
        var branches = Played(state, Taking(new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1 }));
        Assert.All(branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.True(branch.You.HandListsStale);
            Assert.Equal(2, branch.You.AutoHand!.Count);
        });
        // With only Attacks listed, nothing a pick doesn't take is listed: not stale.
        var attacks = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Bash", SimCardType.Attack));
        attacks.You.HandCount = 3;
        Assert.All(Played(attacks, Taking(new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1 })), branch => Assert.False(branch.You.HandListsStale));
    }

    [Fact]
    public void StaleListsAreNotYourWholeHand()
    {
        // Pael's Eye's exhaust of a hand held card by card (decision #614) names each card from the lists; where they may hold a card gone, it doesn't.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = { 10 } } } };
        ScriptBuilder.GivePaelsEye(state);
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        state.You.HandCount = 2;
        state.You.AutoHand = new List<SimHandCard> { Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Defend", SimCardType.Skill) };
        Assert.Empty(SimEngine.Run(state).UnmodelledReasons);
        state.You.HandListsStale = true;
        Assert.NotEmpty(SimEngine.Run(state).UnmodelledReasons);
    }

    /// <summary>Simpleton and Mummified Hand, your hand lists holding <paramref name="cards"/> and <paramref name="unplayable"/>, your hand that many cards.</summary>
    private static SimState Mummified(SimHandCard[] cards, params SimHandCard[] unplayable)
    {
        var state = Stampede(cards);
        state.You.Stampede = 0;
        state.You.Simpleton = 1;
        state.You.Relics = state.You.Relics.With(RelicId.MummifiedHand, amount: 0, data: 0);
        state.You.UnplayableHand = unplayable.ToList();
        state.You.HandCount = cards.Length + unplayable.Length;
        return state;
    }

    private static SimScript PowerPlayed => ScriptBuilder.Play(new SimCard("Inflame", SimCardType.Power) { OthersInHandCost = true, HandId = 9 }, target: Who.None, plays: 1);

    [Fact]
    public void MummifiedHandsPickIsUnknownWhereTheListsMayHoldACardGoneOrLackOne()
    {
        var cards = new[] { Card(id: 1, name: "Strike", SimCardType.Attack), Card(id: 2, name: "Defend", SimCardType.Skill) };
        var wound = Card(id: 3, name: "Wound", SimCardType.Status);
        Assert.Empty(SimEngine.Run(Mummified(cards, wound), PowerPlayed).UnmodelledReasons);
        // An Unplayable card listed that may have left your hand.
        var stale = Mummified(cards, wound);
        stale.You.HandListsStale = true;
        Assert.Contains(SimEngine.StaleHandPick, SimEngine.Run(stale, PowerPlayed).UnmodelledReasons);
        // A card in your hand neither list holds (an Unplayable card drawn with Simpleton).
        var unlisted = Mummified(cards, wound);
        unlisted.You.HandCount++;
        Assert.Contains(SimEngine.UnlistedHandPick, SimEngine.Run(unlisted, PowerPlayed).UnmodelledReasons);
    }

    [Fact]
    public void ACardTransformedWhereItIsLeavesThePicksUnknown()
    {
        // Compact's transform of cards in your hand: what they become isn't what the lists hold.
        var state = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack));
        state.You.HandCount = 2;
        Assert.All(Played(state, Taking(new TakeFromHandAction(HandTakeWay.Each) { Leaves = false })), branch => Assert.True(branch.AutoPlaysUnknown));
    }

    [Fact]
    public void AnUpgradeOfACardYouPickLeavesThePicksUnknownWhereOneCouldBeIt()
    {
        // Armaments' upgrade of a card you pick: which is yours to choose, so a pick among cards one of which could be it isn't known.
        var upgrade = new SimPlay { Name = "Armaments", HandCard = 9, HandDelta = -1, Body = { new UpgradeCardsAction(UpgradedPiles.Hand, "Armaments") { Picked = true } } };
        var state = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack));
        state.You.HandCount = 2;
        Assert.All(Played(state, upgrade), branch => Assert.True(branch.AutoPlaysUnknown));
        // Cards that can't be upgraded: nothing changes.
        var upgraded = Stampede(Card(id: 1, name: "Strike", SimCardType.Attack, upgraded: true, upgradable: false));
        upgraded.You.HandCount = 2;
        Assert.All(Played(upgraded, upgrade), branch => Assert.False(branch.AutoPlaysUnknown));
    }
}
