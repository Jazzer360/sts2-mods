using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The followed copies' moves (decisions #549, #553: SimEngine.Copies) that the other copy tests don't run: a copy your whole hand's discard takes is in your
/// discard pile as its profile, so its own hook finds it there, as is one a pick discards, and one a pick puts on your draw pile is there; one Feral sends
/// back to your hand is in your hand; a copy an auto-play from your hand sends to the discard pile unplayed is in it as its profile (decision #820), or in no
/// pile followed where its profile there isn't read;
/// and where a card class's own hook would move or play a copy from somewhere the engine doesn't follow it (no card does today: Make It So's test of its pile
/// leaves out your hand, Howl from Beyond's asks for your exhaust pile), the branch is unknown with why (decision #92), never a guess.
/// </summary>
public class FollowedCopyMovesTests
{
    private static SimDrawCard Copy(CardId card) => new(card.Name) { Listens = card.Name };

    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>Your board: one enemy, a hand of <paramref name="hand"/>, <paramref name="skills"/> Skills finished this turn, your piles followed, the copies held.</summary>
    private static SimState Board(int hand, int skills, params SimFollowedCopy[] held)
    {
        var state = new SimState { TurnNumber = 1, Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = hand;
        state.You.Energy = 3;
        state.You.Turn = state.You.Turn.With(SimKeys.Plays(PlayStage.Started), skills).With(SimKeys.Plays(PlayStage.Finished), skills)
            .With(SimKeys.Plays(PlayStage.Started, SimCardType.Skill), skills).With(SimKeys.Plays(PlayStage.Finished, SimCardType.Skill), skills);
        state.You.Draw = new SimDrawPile();
        state.You.HoldCopies(held);
        foreach (var copy in held) state.You.Cards = state.You.Cards.Add(new CardId(copy.Card.Listens!), delta: 1);
        return state;
    }

    private static SimPlay Skill(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "Defend", HandCard = 7, HandDelta = -1, PileProfile = Plain, TargetId = Who.None,
            Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill) { Energy = 1 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state.Clone(), SimScript.Of(play), out var branches, out _);
        return branches;
    }

    [Fact]
    public void AMakeItSoYourHandsDiscardTakesComesBackFromYourDiscardPile()
    {
        // Your third Skill discards your whole hand (its cards read: a Make It So and a plain card), then Make It So's AfterCardPlayedLate finds the copy in
        // your discard pile (its Pile isn't your hand) and puts it back in your hand: it's in your discard pile as its profile, not a copy lost track of.
        var board = Board(hand: 3, skills: 2, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        var discard = new TakeFromHandAction(HandTakeWay.Each)
        {
            Event = CardEvent.Discarded, PickedFrom = new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Plain, Count: 1) },
        };
        var after = Assert.Single(Played(board, Skill(discard)));
        Assert.Null(after.Unmodelled);
        Assert.True(after.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(1, after.You.HandCount);
        Assert.Equal(SimCopyPile.Hand, Assert.Single(after.You.Copies!).Pile);
        Assert.DoesNotContain(after.You.Draw!.Discard, group => group.Card.Listens == CardId.MakeItSo.Name);
        Assert.Contains(after.You.Draw!.Discard, group => group.Card == Plain);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMakeItSoAnAutoPlaySendsToYourDiscardPileUnplayedIsThereAsItsProfile(bool profileRead)
    {
        // An auto-play of a random card of your hand (The Fool's) picks the Make It So there, but no enemy can be hit: CardCmd.AutoPlay moves it to the
        // discard pile without playing it (MoveToResultPileWithoutPlaying, decision #820). Its play's profile read, it's there as that profile, as a played
        // one is (a Skill's pass of Make It So's hook finds it there); not read, it's held in no pile followed (that pass then can't tell where it is:
        // unknown, never a guess).
        const string key = "Card#0";
        var board = Board(hand: 5, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        board.Enemies[0].Hittable = false;
        board.You.PileAutoPlays = new SimPileAutoPlays(new[] { key }) { FromHand = true };
        var strike = new SimPlay
        {
            Name = CardId.MakeItSo.Name, IsAttack = true, AutoPlay = true, HandDelta = -1, HandCard = 5, TargetId = 0, PileProfile = profileRead ? Copy(CardId.MakeItSo) : null,
            Card = new SimCardPlay(new SimCard(CardId.MakeItSo.Name, SimCardType.Attack) { HandId = 5 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [0] = 6 }, Fixed = true }) },
        };
        var inHand = new SimHandCard { Id = 5, Name = CardId.MakeItSo.Name, IsAttack = true, AutoPlayedBy = new[] { key } };
        inHand.Plays.Add(strike);
        board.You.AutoHand = new() { inHand };
        var autoPlay = Skill(new AutoPlayCardsAction(key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        // Played by an Attack, so Make It So's hook (a Skill's) doesn't ask where the copy is during this play.
        autoPlay.Card = autoPlay.Card! with { Card = new SimCard("AutoPlayer", SimCardType.Attack) { Energy = 1 } };
        var after = Assert.Single(Played(board, autoPlay));
        Assert.Null(after.Unmodelled);
        Assert.Equal(50, after.Enemies[0].Hp);
        Assert.Equal(5 - 2, after.You.HandCount); // the Skill played, and the Make It So unplayed
        Assert.Equal(2, after.You.Draw!.DiscardCount); // both
        if (profileRead)
        {
            Assert.Empty(after.You.Copies ?? Array.Empty<SimFollowedCopy>());
            Assert.Contains(after.You.Draw.Discard, group => group.Card.Listens == CardId.MakeItSo.Name);
        }
        else
        {
            Assert.Equal(SimCopyPile.Unknown, Assert.Single(after.You.Copies!).Pile);
            Assert.DoesNotContain(after.You.Draw.Discard, group => group.Card.Listens == CardId.MakeItSo.Name);
        }
    }

    [Fact]
    public void ACopyMovingItselfFromWhereTheEngineDoesntFollowItIsUnknown()
    {
        // CardPileCmd.Add(this, PileType.Hand) run for a copy: from a pile the simulation lost track of, one of a teammate's piles it doesn't follow by card,
        // your hand or the play pile (no card's hook does it from there today), or for an owner whose piles aren't followed by card: unknown, with why.
        foreach (var (pile, why) in new[]
                 {
                     (SimCopyPile.Unknown, "which pile it was in isn't followed"), (SimCopyPile.Unfollowed, "which pile it was in isn't followed"),
                     (SimCopyPile.Hand, "from their hand"), (SimCopyPile.Play, "from their play pile"),
                 })
        {
            var state = Board(hand: 3, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), pile));
            var listed = new SimListedCopy(state.You.Copies![0], OrderUnknown: false);
            SimEngine.CopyToHand(state, Who.You, listed, HookName.AfterCardPlayedLate, CardId.MakeItSo.Name);
            Assert.Contains(why, state.Unmodelled);
            Assert.Equal(3, state.You.HandCount);
        }
        var unfollowed = Board(hand: 3, skills: 0);
        unfollowed.You.Draw = null;
        SimEngine.CopyToHand(unfollowed, Who.You, new SimListedCopy(new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Discard), OrderUnknown: false),
            HookName.AfterCardPlayedLate, CardId.MakeItSo.Name);
        Assert.Contains("whose piles the simulator doesn't follow by card", unfollowed.Unmodelled);
        // A hook run for no copy the engine listed.
        var none = Board(hand: 3, skills: 0);
        SimEngine.CopyToHand(none, Who.You, listed: null, HookName.AfterCardPlayedLate, CardId.MakeItSo.Name);
        Assert.Contains("moves a copy of it the simulator doesn't follow", none.Unmodelled);
        // An owner who died: CardPileCmd.Add skips a dead owner's card, and nothing is unknown.
        var dead = Board(hand: 3, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Unknown));
        dead.You.Died = true;
        SimEngine.CopyToHand(dead, Who.You, new SimListedCopy(dead.You.Copies![0], OrderUnknown: false), HookName.AfterCardPlayedLate, CardId.MakeItSo.Name);
        Assert.Null(dead.Unmodelled);
        Assert.Equal(3, dead.You.HandCount);
    }

    [Fact]
    public void ACopyPlayingItselfFromAPileOtherThanYourExhaustPileIsUnknown()
    {
        // CardCmd.AutoPlay(this) run for a copy: the exhaust pile is the only pile the engine follows a copy playing itself from (Howl from Beyond's). From
        // your discard pile, or a pile not followed, it's unknown with why; for no copy listed, too; for a dead owner, nothing happens (the command returns).
        foreach (var (pile, why) in new[] { (SimCopyPile.Discard, "from its owner's discard pile"), (SimCopyPile.Unknown, "which pile it was in isn't followed") })
        {
            var state = Board(hand: 3, skills: 0);
            var listed = new SimListedCopy(new SimFollowedCopy(HowlCopy(state, Who.You, damage: 10), pile), OrderUnknown: false);
            var after = Assert.Single(SimEngine.CopyPlaysItself(state, Who.You, listed, CardId.HowlFromBeyond.Name));
            Assert.Contains(why, after.Unmodelled);
            Assert.Equal(50, after.Enemies[0].Hp);
        }
        var none = Board(hand: 3, skills: 0);
        Assert.Contains("plays a copy of it the simulator doesn't follow", Assert.Single(SimEngine.CopyPlaysItself(none, Who.You, listed: null, CardId.HowlFromBeyond.Name)).Unmodelled);
        var dead = Board(hand: 3, skills: 0);
        GiveHowl(dead, Who.You, damage: 10, SimCopyPile.Exhaust);
        dead.You.Died = true;
        var listedDead = new SimListedCopy(new SimFollowedCopy(HowlCopy(dead, Who.You, damage: 10), SimCopyPile.Exhaust), OrderUnknown: false);
        var stays = Assert.Single(SimEngine.CopyPlaysItself(dead, Who.You, listedDead, CardId.HowlFromBeyond.Name));
        Assert.Null(stays.Unmodelled);
        Assert.Equal(50, stays.Enemies[0].Hp);
        Assert.Equal(1, stays.You.ExhaustPile);
    }

    [Fact]
    public void AMakeItSoYouPickToDiscardComesBackFromYourDiscardPile()
    {
        // Your third Skill makes you discard a card of your hand (Survivor's pick), its cards read: a Make It So and a plain card. Picked, the Make It So
        // leaves your hand for your discard pile as its profile, and its AfterCardPlayedLate finds it there (its Pile isn't your hand) and puts it back.
        // The plain card picked, the Make It So stays in your hand, where its hook doesn't move it.
        var board = Board(hand: 3, skills: 2, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        var discard = new TakeFromHandAction(HandTakeWay.Pick)
        {
            Event = CardEvent.Discarded, Most = 1, PickedFrom = new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Plain, Count: 1) },
        };
        var branches = Played(board, Skill(discard));
        Assert.Equal(2, branches.Count);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(SimCopyPile.Hand, Assert.Single(branch.You.Copies!).Pile));
        var returned = Assert.Single(branches, branch => branch.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(2, returned.You.HandCount);
        Assert.DoesNotContain(returned.You.Draw!.Discard, group => group.Card.Listens == CardId.MakeItSo.Name);
        var kept = Assert.Single(branches, branch => !branch.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(1, kept.You.HandCount);
        Assert.Contains(kept.You.Draw!.Discard, group => group.Card == Plain);
    }

    [Fact]
    public void AMakeItSoYouPutOnYourDrawPileComesBackFromThere()
    {
        // Your third Skill puts a card of your hand on top of your draw pile (Thinking Ahead's pick): the Make It So picked leaves your hand for the top of
        // your draw pile as its profile, and its hook finds it there and puts it back in your hand; the plain card picked is on top, the Make It So kept.
        var board = Board(hand: 3, skills: 2, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        var onTop = new TakeFromHandAction(HandTakeWay.Pick) { Most = 1, OntoDrawTop = new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Plain, Count: 1) } };
        var branches = Played(board, Skill(onTop));
        Assert.Equal(2, branches.Count);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(SimCopyPile.Hand, Assert.Single(branch.You.Copies!).Pile));
        var returned = Assert.Single(branches, branch => branch.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(2, returned.You.HandCount);
        Assert.Empty(returned.You.Draw!.Top);
        var kept = Assert.Single(branches, branch => !branch.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(1, kept.You.HandCount);
        Assert.Equal(Plain, Assert.Single(kept.You.Draw!.Top));
    }

    [Fact]
    public void AMakeItSoFeralSendsBackToYourHandIsInYourHand()
    {
        // Make It So costs 0 and is an Attack: played from your hand with a charge of Feral left, FeralPower.ModifyCardPlayResultLocation sends it back to
        // the top of your hand (both branches), so the copy is in your hand again, not in your discard pile.
        var board = Board(hand: 3, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        board.You.Powers = board.You.Powers.With(PowerId.Feral, amount: 1);
        var play = new SimPlay
        {
            Name = CardId.MakeItSo.Name, IsAttack = true, HandCard = 7, HandDelta = -1, PileProfile = Copy(CardId.MakeItSo), TargetId = 0,
            Card = new SimCardPlay(new SimCard(CardId.MakeItSo.Name, SimCardType.Attack) { Energy = 0 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6m, SimProps.Move)) },
        };
        var after = Assert.Single(Played(board, play));
        Assert.Null(after.Unmodelled);
        Assert.Equal(3, after.You.HandCount);
        Assert.Equal(SimCopyPile.Hand, Assert.Single(after.You.Copies!).Pile);
        Assert.Empty(after.You.Draw!.Discard);
    }

    [Fact]
    public void AMakeItSoPickedFromYourHandWhereNoCopyIsHeldThereIsUnknown()
    {
        // The pick's cards name a Make It So in your hand, but the copy is followed in your discard pile (the hand read and the copies disagree): the way that
        // picks it is unknown, with why, never a guess; the way that picks the plain card is followed.
        var board = Board(hand: 3, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Discard));
        var discard = new TakeFromHandAction(HandTakeWay.Pick)
        {
            Event = CardEvent.Discarded, Most = 1, PickedFrom = new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Plain, Count: 1) },
        };
        var branches = Played(board, Skill(discard));
        Assert.Equal(2, branches.Count);
        Assert.Single(branches, branch => branch.Unmodelled == null);
        Assert.Single(branches, branch => branch.Unmodelled?.Contains("what the simulation follows of it there isn't held") == true);
    }
}
