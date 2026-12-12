using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Howl from Beyond read from its code (decision #553): its AfterAutoPostPlayPhaseEntered, for each player ending the turn, plays the copy it's run for when
/// that copy is in its owner's exhaust pile and the player is its owner (CardCmd.AutoPlay: nothing once the fight is ending or its owner is dead; a card
/// a listener won't let play goes to the discard pile unplayed; one that plays goes where its play leaves it, your discard pile by default). Each copy
/// is followed through its owner's piles (SimPlayer.Copies), so a copy exhausted this turn plays too.
/// </summary>
public class HowlFromBeyondTests
{
    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hits.ToList() };

    private static SimPlay Strike(int target, int damage)
        => new() { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = 7, HandDelta = -1 };

    /// <summary>A play that exhausts the rest of your hand (Fiend Fire's TakeFromHandAction, each card).</summary>
    private static SimPlay ExhaustTheHand() => new()
    {
        Name = "FiendFire", HandCard = 7, HandDelta = -1,
        Body = { new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted } },
    };

    /// <summary>Your copy of Howl from Beyond played from your hand for 10 at every enemy, as its <paramref name="profile"/> (null: not read), exhausting itself or not.</summary>
    private static SimPlay HowlFromHand(SimState state, SimDrawCard? profile, bool exhausts)
    {
        var card = new SimCard(CardId.HowlFromBeyond.Name, SimCardType.Attack) { Energy = 3, ExhaustsSelf = exhausts };
        var play = new SimPlay
        {
            Name = CardId.HowlFromBeyond.Name, IsAttack = true, HitTarget = SimPlay.Target.All, Hits = 1, HandCard = 7, HandDelta = -1, TargetId = Who.None, PileProfile = profile,
            Card = new SimCardPlay(card, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        foreach (var enemy in state.Enemies) play.HitDamage[enemy.Id] = 10;
        if (exhausts) play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = card });
        return play;
    }

    private static SimState Board(int hp)
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: hp, hits: 5) } };
        state.You.HandCount = 3;
        state.You.Draw = new SimDrawPile();
        return state;
    }

    [Fact]
    public void ACopyYourPlayExhaustsFromYourHandPlaysAsYourTurnEnds()
    {
        // In your hand as the turn starts, it does nothing there; exhausted by a play, it's in your exhaust pile as your turn ends, and plays.
        var state = Board(hp: 10);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand);
        var kept = SimEngine.Run(state, Strike(target: 1, damage: 1));
        Assert.False(kept.DeadInAny(enemyId: 1));
        Assert.Equal(5, kept.TakenMax);
        Assert.Empty(kept.UnmodelledReasons);
        var exhausted = SimEngine.Run(state, ExhaustTheHand());
        Assert.True(exhausted.DeadInAll(enemyId: 1));
        Assert.Equal(0, exhausted.TakenMax);
        Assert.All(exhausted.Branches, branch => Assert.Equal(1, branch.AutoPlayed));
        Assert.Empty(exhausted.UnmodelledReasons);
    }

    [Fact]
    public void ACopyUpgradedInYourHandThenExhaustedIsUnknown()
    {
        // Its play of itself is built at the board from its profile, not its upgraded copy's: once the hand's upgraded, one that can be upgraded has
        // none, so if it plays its damage isn't known. One that can't be upgraded (Howl from Beyond+) keeps its play.
        var play = new SimPlay
        {
            Name = "Apotheosis", HandCard = 7, HandDelta = -1,
            Body = { new UpgradeCardsAction(UpgradedPiles.Hand, Source: "Apotheosis"), new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted } },
        };
        var state = Board(hp: 50);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand, upgradable: true);
        Assert.Contains(SimEngine.Run(state, play).UnmodelledReasons, reason => reason.Contains("isn't built", StringComparison.Ordinal));
        // Upgraded but not exhausted: it doesn't play, nothing unknown.
        var kept = new SimPlay { Name = "Armaments", HandCard = 7, HandDelta = -1, Body = { new UpgradeCardsAction(UpgradedPiles.Hand, Source: "Armaments") } };
        Assert.Empty(SimEngine.Run(state, kept).UnmodelledReasons);
        var upgraded = Board(hp: 50);
        GiveHowl(upgraded, Who.You, damage: 14, pile: SimCopyPile.Hand);
        var outcome = SimEngine.Run(upgraded, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(36, Assert.Single(outcome.Branches).Enemy(id: 1)!.Hp);
    }

    /// <summary>Your copies of Howl from Beyond with their upgraded profile read at the board (a card of yours upgrades every card there: decision #734).</summary>
    private static void UpgradedReadAs(SimState state, int damage)
    {
        var player = state.MutablePlayer(Who.You);
        MapCopies(player, card => card with { UpgradedTo = HowlCopy(state, Who.You, damage) });
    }

    [Fact]
    public void ACopyUpgradedInYourHandWithItsUpgradeReadPlaysItsUpgradedSelf()
    {
        // Apotheosis upgrades your hand, then the play exhausts it: Howl from Beyond+ plays itself for 14 as your turn ends (its upgraded profile read).
        var play = new SimPlay
        {
            Name = "Apotheosis", HandCard = 7, HandDelta = -1,
            Body = { new UpgradeCardsAction(UpgradedPiles.Hand, Source: "Apotheosis"), new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted } },
        };
        var state = Board(hp: 50);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand, upgradable: true);
        UpgradedReadAs(state, damage: 14);
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(36, Assert.Single(outcome.Branches).Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ACopyInYourExhaustPileUpgradedWithItsUpgradeReadPlaysItsUpgradedSelf()
    {
        // Apotheosis with Howl from Beyond in your exhaust pile: it plays itself as Howl from Beyond+ (14), where it was `?`. Random cards upgraded
        // there (Dampen's give-back) leave it unknown: which ones isn't followed.
        var apotheosis = new SimPlay { Name = "Apotheosis", HandCard = 7, HandDelta = -1, Body = { new UpgradeCardsAction(UpgradedPiles.Hand | UpgradedPiles.Draw | UpgradedPiles.Discard | UpgradedPiles.Exhaust, Source: "Apotheosis") } };
        var state = Board(hp: 50);
        GiveHowl(state, Who.You, damage: 10, upgradable: true);
        UpgradedReadAs(state, damage: 14);
        var outcome = SimEngine.Run(state, apotheosis);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(36, Assert.Single(outcome.Branches).Enemy(id: 1)!.Hp);
        var random = new SimPlay { Name = "Dampen", HandCard = 7, HandDelta = -1, Body = { new UpgradeCardsAction(UpgradedPiles.Exhaust, Source: "Dampen") { Random = true } } };
        Assert.Contains(SimEngine.Run(state, random).UnmodelledReasons, reason => reason.Contains("exhaust pile", StringComparison.Ordinal));
    }

    [Fact]
    public void OnceACopyWinsTheFightTheRestStayInYourExhaustPile()
    {
        // CardCmd.AutoPlay does nothing once the fight is ending: the first copy's kill leaves the second where it is. The first goes to your discard pile.
        var state = Board(hp: 10);
        GiveHowl(state, Who.You, damage: 10);
        GiveHowl(state, Who.You, damage: 10);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(1, branch.AutoPlayed);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(1, branch.You.Draw!.DiscardCount);
    }

    [Fact]
    public void NoneOfThemPlaysOnceYourPlayWonTheFight()
    {
        var state = Board(hp: 5);
        GiveHowl(state, Who.You, damage: 10);
        var branch = Assert.Single(SimEngine.Run(state, Strike(target: 1, damage: 6)).Branches);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.NotNull(Assert.Single(branch.You.ExhaustCards!.Cards).Pile);
    }

    [Fact]
    public void ATeammatesCopyGoesToTheirPilesTheSimulatorDoesntFollowByCard()
    {
        // A teammate's draw and discard piles aren't followed by card: their copy that played is in one of them (Unfollowed), out of their exhaust pile.
        // Their next turn end, it's in no exhaust pile: it doesn't play again, and nothing is unknown.
        var state = Board(hp: 50);
        state.Teammates.Add(new SimPlayer { Hp = 50 });
        GiveHowl(state, Who.Teammate(teammateIndex: 0), damage: 10);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(40, branch.Enemy(id: 1)!.Hp);
        var mate = branch.Teammates[0];
        Assert.Equal(SimCopyPile.Unfollowed, Assert.Single(mate.Copies!).Pile);
        Assert.Equal(0, mate.ExhaustPile);
        Assert.Empty(SimEngine.Run(state).UnmodelledReasons);
        var later = Board(hp: 50);
        later.Teammates.Add(new SimPlayer { Hp = 50 });
        GiveHowl(later, Who.Teammate(teammateIndex: 0), damage: 10, pile: SimCopyPile.Unfollowed);
        var outcome = SimEngine.Run(later);
        Assert.Equal(50, Assert.Single(outcome.Branches).Enemy(id: 1)!.Hp);
        Assert.Empty(outcome.UnmodelledReasons);
    }

    [Fact]
    public void ADeadTeammatesCopyDoesntPlay()
    {
        // The hook runs for each player ending the turn; a dead one doesn't (and CardCmd.AutoPlay does nothing for a dead owner).
        var state = Board(hp: 50);
        state.Teammates.Add(new SimPlayer { Hp = 0 });
        GiveHowl(state, Who.Teammate(teammateIndex: 0), damage: 10);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ACopyInAPileNotFollowedIsUnknown()
    {
        // A copy whose pile isn't known (an auto-play from your hand put it somewhere): whether it's in your exhaust pile as your turn ends isn't known.
        var state = Board(hp: 50);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Unknown);
        Assert.NotEmpty(SimEngine.Run(state).UnmodelledReasons);
    }

    [Fact]
    public void ACopyWithoutItsPlayBuiltIsUnknown()
    {
        var state = Board(hp: 50);
        GiveHowl(state, Who.You, damage: 10);
        var player = state.MutablePlayer(Who.You);
        MapCopies(player, card => card with { PlaysItself = null });
        var outcome = SimEngine.Run(state);
        Assert.Contains(outcome.UnmodelledReasons, reason => reason.Contains("isn't built", StringComparison.Ordinal));
    }

    [Fact]
    public void ACopyYouPickToExhaustFromYourHandPlaysAsYourTurnEnds()
    {
        // A play that has you exhaust a card of your hand (Burning Pact's pick), its cards read: a copy of Howl from Beyond and a plain card. The copy picked
        // leaves your hand for your exhaust pile and plays as your turn ends; the plain card picked, the copy stays in your hand, where it does nothing, and
        // the plain card alone is in your exhaust pile.
        var state = Board(hp: 10);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand);
        var exhaust = new SimPlay
        {
            Name = "BurningPact", HandCard = 7, HandDelta = -1,
            Body =
            {
                new TakeFromHandAction(HandTakeWay.Pick)
                {
                    Event = CardEvent.Exhausted, Most = 1,
                    PickedFrom = new[] { new SimDrawGroup(HowlCopy(state, Who.You, damage: 10), Count: 1), new SimDrawGroup(new SimDrawCard("plain"), Count: 1) },
                },
            },
        };
        var outcome = SimEngine.Run(state, exhaust);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Contains(outcome.Branches, branch => !branch.Enemy(id: 1)!.Alive && branch.AutoPlayed == 1);
        Assert.Contains(outcome.Branches, branch => branch.Enemy(id: 1)!.Hp == 10 && branch.AutoPlayed == 0 && branch.You.ExhaustPile == 1);
    }

    [Fact]
    public void ACopyWhosePlayFromYourHandExhaustsItPlaysAgainAsYourTurnEnds()
    {
        // A copy played from your hand that its play exhausts (an Exhaust keyword on it: CardModel.GetResultLocationForCardPlay) is in your exhaust pile as
        // your turn ends, and plays itself from there; played into your discard pile, it doesn't.
        foreach (var (exhausts, hp) in new[] { (true, 5), (false, 15) })
        {
            var state = Board(hp: 25);
            GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand);
            var play = HowlFromHand(state, HowlCopy(state, Who.You, damage: 10), exhausts);
            var outcome = SimEngine.Run(state, play);
            Assert.Empty(outcome.UnmodelledReasons);
            Assert.Equal(hp, Assert.Single(outcome.Branches).Enemy(id: 1)!.Hp);
        }
    }

    [Fact]
    public void ACopyPlayedFromYourHandAsACardNotReadIsInNoPileFollowed()
    {
        // A copy's play built before your piles were read has no profile (CardPlayAction.PileProfile): into your discard pile, it's a copy of Howl from
        // Beyond the simulation lost track of, so its hook as your turn ends can't tell where it is: unknown, never a guess.
        var state = Board(hp: 25);
        GiveHowl(state, Who.You, damage: 10, pile: SimCopyPile.Hand);
        var outcome = SimEngine.Run(state, HowlFromHand(state, profile: null, exhausts: false));
        Assert.Contains(outcome.UnmodelledReasons, reason => reason.Contains("which pile a copy of it is in isn't followed"));
    }

    [Fact]
    public void ATeammatesCopyTheirSlothKeepsFromPlayingGoesToTheirPilesNotFollowed()
    {
        // Sloth on a teammate at its limit (SlothPower.ShouldPlay: their own cards only, both branches): their copy in their exhaust pile doesn't play as the
        // turn ends; CardCmd.AutoPlay moves it to their discard pile unplayed, a pile the simulator doesn't follow by card (Unfollowed), out of the exhaust pile.
        var state = Board(hp: 50);
        state.Teammates.Add(new SimPlayer { Hp = 50 });
        var mate = Who.Teammate(teammateIndex: 0);
        GiveHowl(state, mate, damage: 10);
        state.MutablePlayer(mate).Powers = state.MutablePlayer(mate).Powers.With(PowerId.Sloth, amount: 1);
        SimEngine.SetField(state, mate, Assert.IsType<ReadModel>(SimModels.Get(PowerId.Sloth.Name)).FieldKey("_cardsPlayedThisTurn"), value: 1);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(SimCopyPile.Unfollowed, Assert.Single(branch.Teammates[0].Copies!).Pile);
        Assert.Equal(0, branch.Teammates[0].ExhaustPile);
    }
}
