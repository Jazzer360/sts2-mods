using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The copy of a card exhausted that Burning Sticks makes into your hand (BurningSticks.AfterCardExhausted: card.CreateClone(), then
/// CardPileCmd.AddGeneratedCardToCombat to PileType.Hand; the same on both branches). A clone keeps the card's own keywords (CardModel.DeepCloneFields
/// copies its local keywords, and on beta the keywords added from outside too), so the copy of an Ethereal Skill is Ethereal: it exhausts as your turn
/// ends (CombatManager's turn end exhausts every Ethereal card left in hand), and what hears an exhaust hears it.
/// </summary>
public class ExhaustedCardCopyTests
{
    /// <summary>You at 50 with Burning Sticks unused and Feel No Pain 3, the card played your hand's only card, an enemy that doesn't attack.</summary>
    private static SimState BurningSticksUnused()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1;
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        return state;
    }

    /// <summary>A Skill played from your hand that exhausts itself (the adapter's play: its exhaust after the play, SimAdapter.Play).</summary>
    private static SimPlay ExhaustSkill(bool ethereal)
    {
        var card = new SimCard("Skill", SimCardType.Skill) { ExhaustsSelf = true, Ethereal = ethereal };
        var play = new SimPlay
        {
            Name = "Skill", HandCard = 1, HandDelta = -1,
            Card = new SimCardPlay(card, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = card });
        return play;
    }

    [Fact]
    public void TheCopyOfAnEtherealSkillExhaustsAsYourTurnEnds()
    {
        // Feel No Pain hears the play's own exhaust (3), then the copy's as the turn ends (3 more); the copy has left your hand by then.
        var branch = Assert.Single(SimEngine.Run(BurningSticksUnused(), ExhaustSkill(ethereal: true)).Branches);
        Assert.Equal(6, branch.You.Block);
        Assert.Equal(0, branch.You.HandCount);
    }

    [Fact]
    public void TheCopyOfASkillNotEtherealStaysInYourHand()
    {
        // Only the play's own exhaust: the copy isn't Ethereal, so it's in your hand as the turn ends (then discarded with it).
        var branch = Assert.Single(SimEngine.Run(BurningSticksUnused(), ExhaustSkill(ethereal: false)).Branches);
        Assert.Equal(3, branch.You.Block);
    }

    [Fact]
    public void TheCopyOfACardKnownByItsTypeAloneIsUnknown()
    {
        // A take of every Skill in your hand with its cards not read (TakeFromHandAction.TakenType): the card exhausted is a Skill, so Burning Sticks copies
        // it, but whether it's Ethereal isn't followed, so whether the copy exhausts as the turn ends isn't known.
        var state = BurningSticksUnused();
        state.You.HandCount = 3;
        var play = new SimPlay
        {
            Name = "Taker", HandCard = 1, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Taker", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted, Leaves = true, TakenType = SimCardType.Skill, Filter = "skills", Matching = 1 } },
        };
        Assert.All(ThePlay.Leaves(state, play), branch => Assert.Equal(ReadModel.CopiedEtherealUnread, branch.Unmodelled));
    }

    [Fact]
    public void CharonsAshesHitsForTheCopysExhaustToo()
    {
        // Charon's Ashes, 3 to every enemy for each exhaust: the play's and the copy's.
        var state = BurningSticksUnused();
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        var branch = Assert.Single(SimEngine.Run(state, ExhaustSkill(ethereal: true)).Branches);
        Assert.Equal(44, branch.Enemy(id: 0)!.Hp);
    }
}

/// <summary>
/// A listener testing whether a card your pick took is Ethereal (an exhaust's or a discard's card, SimEngine.PickedCard): its profile carries it (Ethereal
/// where it fades: decision #812), so only a card known by its type alone (a take of one type with your hand's cards not read: SimCard.EtherealUnread)
/// leaves it unknown (decision #817).
/// </summary>
public class PickedEtherealTests
{
    /// <summary>A power that gives its owner 5 block on each Ethereal card exhausted (`card.Keywords.Contains(CardKeyword.Ethereal)` in AfterCardExhausted).</summary>
    private static readonly ReadModel BlocksOnAnEtherealExhaust = new(new ModelSpec("TestEtherealExhaustPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.AfterCardExhausted, new HookStep[]
        {
            new GainBlockStep(new HookConstant(5m), new HookConstant(0m)) { When = new HookTest("Test.AfterCardExhausted:0001", new HookFactValue(HookFact.CardEthereal)) },
        }),
    }));

    private static SimState Exhausted(SimCard card)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 3;
        state.You.Powers = state.You.Powers.With(new PowerId("TestEtherealExhaustPower"), amount: 1);
        state.EventCard = card;
        return Assert.Single(BlocksOnAnEtherealExhaust.AfterCardEvent(state, Who.You, CardEvent.Exhausted, Who.You));
    }

    [Fact]
    public void APickedCardsEtherealIsItsProfiles()
    {
        // Not Ethereal by its profile: no block, and known.
        var plain = Exhausted(new SimCard("", SimCardType.Skill) { Picked = true });
        Assert.Null(plain.Unmodelled);
        Assert.Equal(0, plain.You.Block);
        // Ethereal by its profile: 5 block.
        var ethereal = Exhausted(new SimCard("", SimCardType.Skill) { Picked = true, Ethereal = true });
        Assert.Null(ethereal.Unmodelled);
        Assert.Equal(5, ethereal.You.Block);
    }

    [Fact]
    public void ACardKnownByItsTypeAloneIsUnknown()
    {
        var unread = Exhausted(new SimCard("", SimCardType.Skill) { Picked = true, EtherealUnread = true });
        Assert.Equal(ReadModel.PickedEtherealUnread, unread.Unmodelled);
    }
}
