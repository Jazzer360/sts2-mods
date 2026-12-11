using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The followed copies' moves (decisions #549, #553: SimEngine.Copies) that the other copy tests don't run: a copy your whole hand's discard takes is in your
/// discard pile as its profile, so its own hook finds it there; a copy an auto-play from your hand sends to the discard pile unplayed is in no pile followed;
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

    [Fact]
    public void AMakeItSoAnAutoPlaySendsToYourDiscardPileUnplayedIsInNoPileFollowed()
    {
        // An auto-play of a random card of your hand (The Fool's) picks the Make It So there, but no enemy can be hit: CardCmd.AutoPlay moves it to the discard pile without playing it, a move the
        // copies don't follow, so it's held in no pile followed (a Skill's pass of Make It So's hook then can't tell where it is: unknown, never a guess).
        const string key = "Card#0";
        var board = Board(hand: 5, skills: 0, new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand));
        board.Enemies[0].Hittable = false;
        board.You.PileAutoPlays = new SimPileAutoPlays(new[] { key }) { FromHand = true };
        var strike = new SimPlay
        {
            Name = CardId.MakeItSo.Name, IsAttack = true, AutoPlay = true, HandDelta = -1, HandCard = 5, TargetId = 0,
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
        Assert.Equal(SimCopyPile.Unknown, Assert.Single(after.You.Copies!).Pile);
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
}
