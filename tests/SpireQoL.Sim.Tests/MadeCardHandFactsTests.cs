using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card made into your hand is, there, the card its read profile is (SimPlayer.MadeCards: SimEngine.AddToHand), as a card drawn into it is (JoinHand):
/// what it does as the turn ends, its Ethereal, what Stampede or Simpleton could pick (decision #591), and (decision #736) what it does as it's exhausted
/// (Drum of Battle's own AfterCardExhausted, its energy: SimPlayer.ExhaustingInHand, by its id in your hand) and its Ethereal through a keyword pass
/// (Hex's: SimPlayer.KeywordFading, decision #481).
/// </summary>
public class MadeCardHandFactsTests
{
    private static readonly ExhaustingCard DrumActs = new(HandCard: 0, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount);

    private static SimState Board(SimDrawCard made)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 1;
        state.You.Energy = 0;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = made };
        return state;
    }

    private static SimPlay Plays(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "Maker", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Maker", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    private static CardEventAction MadeIntoHand(int count) => new(CardEvent.Generated, count) { Indirect = true, JoinsHand = true, MadeCard = "Made" };

    /// <summary>Fiend Fire's way: every card of your hand exhausted, what acts then among them found in the hand the take finds (decision #732).</summary>
    private static TakeFromHandAction ExhaustYourHand() =>
        new(HandTakeWay.Each) { Event = CardEvent.Exhausted, ActingWhenExhausted = new ExhaustFromHandAction(ExhaustPick.All) };

    [Fact]
    public void ADrumMadeIntoYourHandGivesItsEnergyAsItsExhausted()
    {
        // A Drum of Battle made into your hand, then your whole hand exhausted: its 2 energy (CardCmd.Exhaust runs its own AfterCardExhausted). Before: the
        // made card wasn't one that acts as it's exhausted, so none.
        var made = new SimDrawCard("drum") { Type = SimCardType.Skill, Exhausting = DrumActs };
        var branch = Assert.Single(ThePlay.Leaves(Board(made), Plays(MadeIntoHand(count: 1), ExhaustYourHand())));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(2, branch.You.Energy);
        Assert.Empty(branch.You.ExhaustingInHand);
    }

    [Fact]
    public void ADrumMadeIntoYourHandIsOneCardForThePicksAndItsExhaust()
    {
        // With Stampede's picks followed (SimPlayer.AutoHand): the made Drum joins both lists with one id, so the hand they list is the hand.
        var auto = new SimHandCard { Id = 0, Name = "DrumOfBattle", Card = new SimCard("DrumOfBattle", SimCardType.Skill) };
        var made = new SimDrawCard("drum") { Type = SimCardType.Skill, Exhausting = DrumActs, Pickable = true, Auto = auto };
        var state = Board(made);
        state.You.AutoHand = new();
        var branch = Assert.Single(ThePlay.Leaves(state, Plays(MadeIntoHand(count: 2))));
        Assert.Equal(2, branch.You.ExhaustingInHand.Count);
        Assert.Equal(branch.You.AutoHand!.Select(card => card.Id), branch.You.ExhaustingInHand.Select(card => card.HandCard));
        Assert.Equal(2, branch.You.AutoHand!.Select(card => card.Id).Distinct().Count());
    }

    [Fact]
    public void ACardMadeWithNoProfileTakesTheAfflictionEveryMadeCardTakes()
    {
        // Hex on you (decision #740): every card of yours made into the fight enters Hexed whatever card it is (SimPlayer.MadeAfflicted), so one with no
        // profile read is Ethereal through Hex's pass, held by those facts for the pass to be asked again as the turn ends. Before: it joined your hand as a
        // card that stays there.
        var state = Board(new SimDrawCard("other"));
        SimHexTests.Hexed(state, caster: 1, cards: 0);
        state.You.MadeAfflicted = SimAffliction.Hexed;
        var unread = new CardEventAction(CardEvent.Generated, 2) { Indirect = true, JoinsHand = true, MadeCard = "NotRead" };
        var branch = Assert.Single(ThePlay.Leaves(state, Plays(unread)));
        Assert.Equal(2, branch.You.Fading);
        Assert.Equal(2, branch.You.KeywordFading.Count);
        Assert.All(branch.You.KeywordFading, facts => Assert.Equal(SimAffliction.Hexed, facts.Affliction));
    }

    [Fact]
    public void ACardMadeWithNoProfileIsEtherealOnlyWhileAPassMakesItSo()
    {
        // The affliction read, but no Hex on you any more (its caster died earlier in the simulation): no pass makes the made card Ethereal, so it stays.
        var state = Board(new SimDrawCard("other"));
        state.You.MadeAfflicted = SimAffliction.Hexed;
        var unread = new CardEventAction(CardEvent.Generated, 1) { Indirect = true, JoinsHand = true, MadeCard = "NotRead" };
        var branch = Assert.Single(ThePlay.Leaves(state, Plays(unread)));
        Assert.Equal(0, branch.You.Fading);
        Assert.Empty(branch.You.KeywordFading);
    }

    [Fact]
    public void ACardMadeEtherealOnlyThroughAKeywordPassIsAskedItAgainAsTheTurnEnds()
    {
        // Hex's pass makes its owner's Hexed cards Ethereal (decision #481): the made card joins the cards the pass is asked of again as the turn ends.
        var facts = SimHexTests.HexedCard();
        var made = new SimDrawCard("hexed") { Type = SimCardType.Skill, Fading = true, KeywordFading = facts };
        var branch = Assert.Single(ThePlay.Leaves(Board(made), Plays(MadeIntoHand(count: 1))));
        Assert.Equal(1, branch.You.Fading);
        Assert.Equal(facts, Assert.Single(branch.You.KeywordFading));
    }
}

/// <summary>
/// What a card made into your hand brings to the hand's counts as it joins (SimEngine.AddToHand, decisions #709, #591): whether it may keep Retain through
/// the flush (its profile's, where the make is yours to take or the card isn't read: it may), its Ethereal once whoever says so (the make or its profile),
/// and whether it's an upgradable card acting as the turn ends.
/// </summary>
public class MadeCardJoinsTests
{
    private static SimState Joined(SimDrawCard? profile, int count = 2, bool ethereal = false, bool mayBeSkipped = false)
    {
        var state = new SimState();
        if (profile != null) state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = profile };
        SimEngine.AddToHand(state, Who.You, count, ethereal, made: profile == null ? null : "Made", mayBeSkipped: mayBeSkipped);
        return state;
    }

    [Fact]
    public void ItMayKeepRetainOnlyWhereItsProfileSaysSoOrIsntItsOwn()
    {
        Assert.Equal(0, Joined(new SimDrawCard("plain")).You.MayRetain);
        Assert.Equal(2, Joined(new SimDrawCard("retains") { Retains = true }).You.MayRetain);
        // No profile read: it may.
        Assert.Equal(2, Joined(profile: null).You.MayRetain);
        // A card you may skip taking: what joins is your later pick, so any may.
        Assert.Equal(2, Joined(new SimDrawCard("plain"), mayBeSkipped: true).You.MayRetain);
    }

    [Fact]
    public void ItsEtherealCountsOnceWhoeverSaysSo()
    {
        var fading = new SimDrawCard("fading") { Fading = true, Type = SimCardType.Skill };
        Assert.Equal(2, Joined(fading).You.Fading);
        Assert.Equal(2, Joined(fading, ethereal: true).You.Fading);
        Assert.Equal(2, Joined(new SimDrawCard("plain"), ethereal: true).You.Fading);
        Assert.Equal(0, Joined(new SimDrawCard("plain")).You.Fading);
    }

    [Fact]
    public void AnUpgradableCardThatActsAsTheTurnEndsIsCounted()
    {
        // Exhausting as the turn ends (Ethereal) and upgradable: an upgrade of the hand changes what it does then.
        Assert.Equal(2, Joined(new SimDrawCard("upgradable fading") { Fading = true, Upgradable = true }).You.UpgradableAtTurnEnd);
        Assert.Equal(0, Joined(new SimDrawCard("upgradable") { Upgradable = true }).You.UpgradableAtTurnEnd);
        Assert.Equal(0, Joined(new SimDrawCard("fading") { Fading = true }).You.UpgradableAtTurnEnd);
    }
}
