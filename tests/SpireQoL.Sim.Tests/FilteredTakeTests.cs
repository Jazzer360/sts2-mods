using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A take from your hand with a filter (decision #448), where your hand's cards are read by profile (TakeFromHandAction.PickedFrom): the filter's own test of
/// each card is its profile's (SimDrawCard.TakenBy, the adapter's test of the card through the take's code), so the take knows its cards. Every card it lets
/// through (Second Wind's `c.Type != CardType.Attack`, Optimism's `c is Sadness`, Flak Cannon's statuses in your hand) leaves what your hand follows of it
/// (its Ethereal exhaust, its Burn) and its card event tells it; a pick its test sends one way or the other (The Hermit: a Curse exhausted, any other card
/// discarded) is each way of picking, each card's event its own. A card whose test isn't known (its profile's TakenBy marks it) leaves the take as it was.
/// </summary>
public class FilteredTakeTests
{
    private const string Filter = "Taker#0";
    private static readonly SimDrawCard Attack = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard Skill = new("skill") { Type = SimCardType.Skill, TakenBy = new[] { Filter } };
    private static readonly SimDrawCard Curse = new("curse") { Type = SimCardType.Curse, TakenBy = new[] { Filter } };

    /// <summary>Your hand <paramref name="handCount"/> cards beside the card played, three plain cards to draw, Burning Sticks unused where asked.</summary>
    private static SimState Board(int handCount, bool burningSticks = true, int enemyHit = 0)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = enemyHit > 0 ? new() { enemyHit } : new() } } };
        state.You.Hp = 50;
        state.You.HandCount = 1 + handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        if (burningSticks) state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        return state;
    }

    /// <summary>A Skill whose body is <paramref name="body"/>.</summary>
    private static SimPlay Taking(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "Taker", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Taker", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    /// <summary>Every card of your hand the filter lets through exhausted (Second Wind's loop over your non-Attacks), <paramref name="matching"/> of them.</summary>
    private static TakeFromHandAction EachExhausted(int matching, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Each) { Event = CardEvent.Exhausted, Filter = Filter, Matching = matching, PickedFrom = hand };

    [Fact]
    public void EachCardItLetsThroughIsTold()
    {
        // Second Wind (a Skill) with an Attack and a Skill in hand: the Skill is exhausted, and Burning Sticks copies it (before: `?`, the card not known).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Skill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ATakeOfNoSkillNeverCopies()
    {
        // Optimism's Sadness (a Curse) beside an Attack: the Curse is exhausted, not a Skill, so no copy (before: `?`).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Curse, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void AnEtherealCardItTakesNoLongerExhaustsAsYourTurnEnds()
    {
        // Second Wind with an Attack and an Ethereal Skill in hand, Feel No Pain 3: the Skill is exhausted once, by the play (3 block against the 10). Before:
        // the take was any card, the Ethereal one kept as fading, so it exhausted again as the turn ended (6 block): silently wrong.
        var ethereal = new SimDrawCard("ethereal skill") { Type = SimCardType.Skill, Fading = true, TakenBy = new[] { Filter } };
        var state = Board(handCount: 2, burningSticks: false, enemyHit: 10);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var outcome = SimEngine.Run(state, Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(ethereal, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }

    [Fact]
    public void ABurnItTakesNoLongerBurnsYou()
    {
        // Flak Cannon's statuses leaving your hand (its hand's share, no event of its own) with a Burn and two plain cards there: the Burn is gone, so it doesn't
        // burn you as the turn ends. Before: the take was any card, the Burn kept, 2 lost: silently wrong.
        var burn = new SimDrawCard("burn") { Type = SimCardType.Status, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2), TakenBy = new[] { Filter } };
        var state = Board(handCount: 3, burningSticks: false);
        state.You.TurnEndCards.Add(burn.TurnEnd!);
        var take = new TakeFromHandAction(HandTakeWay.Each) { Filter = Filter, Matching = 1, PickedFrom = new[] { new SimDrawGroup(new SimDrawCard("plain"), Count: 2), new SimDrawGroup(burn, Count: 1) } };
        var outcome = SimEngine.Run(state, Taking(take));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void ACardThatJoinedYourHandIsTakenAsItIs()
    {
        // A play that draws a Skill, then exhausts your non-Attacks, with only an Attack in hand as it starts: the Skill drawn is the one exhausted, copied.
        var state = Board(handCount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Skill, Count: 3) } };
        var outcome = SimEngine.Run(state, Taking(new DrawnCardAction(Count: 1), EachExhausted(matching: 0, new SimDrawGroup(Attack, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ACardWhoseTestIsntKnownLeavesTheTakeAsItWas()
    {
        // The filter's test of a card couldn't be read (its profile marks it): which cards are taken isn't known, so Burning Sticks' test of one is unknown.
        var unread = new SimDrawCard("unread") { Type = SimCardType.Skill, TakenBy = new[] { Filter, SimDrawCard.TestUnread(Filter) } };
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(unread, Count: 1))));
        Assert.Contains(ReadModel.TakenTypeUnread, outcome.UnmodelledReasons);
    }

    /// <summary>The Hermit's pick: a Curse exhausted, any other card discarded.</summary>
    private static TakeFromHandAction HermitPick(int matching, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Pick) { Event = CardEvent.Exhausted, EventIfNot = CardEvent.Discarded, Most = 1, Filter = Filter, Matching = matching, PickedFrom = hand };

    private static int DiscardedOf(SimState branch, string key) => branch.You.Draw!.Discard.Where(group => group.Card.Key == key).Sum(group => group.Count);

    [Fact]
    public void APickItsTestSendsEitherWayIsEachWayOfPicking()
    {
        // The Hermit with a Curse and a Skill in hand (its filter lets only the Curse through): two ways of picking, the Curse exhausted or the Skill discarded
        // into your discard pile as it is. Before: one branch where neither happened (the pick a card, either way).
        var notCurse = new SimDrawCard("not curse") { Type = SimCardType.Skill };
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(HermitPick(matching: 1, new SimDrawGroup(Curse, Count: 1), new SimDrawGroup(notCurse, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "not curse") == 1);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "not curse") == 0 && DiscardedOf(branch, "curse") == 0);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void APickOfOnlyCursesExhaustsACurse()
    {
        // The Hermit with two Curses in hand: one is exhausted, a Curse, not copied (before: `?`, the card exhausted not known).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(HermitPick(matching: 2, new SimDrawGroup(Curse, Count: 2))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    /// <summary>
    /// A random card of your hand the filter lets through exhausted (Thrash's `CombatCardSelection.NextItem` of your Attacks), <paramref name="matching"/> of
    /// them, what acts when exhausted among its Attacks where its cards aren't followed (the play's ExhaustFromHandAction).
    /// </summary>
    private static TakeFromHandAction RandomExhausted(int matching, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, Filter = Filter, Matching = matching, TakenType = SimCardType.Attack, PickedFrom = hand,
            UnfollowedExhaust = new ExhaustFromHandAction(ExhaustPick.Random) { Only = SimCardType.Attack } };

    private static readonly SimDrawCard EtherealAttack = new("ethereal attack") { Type = SimCardType.Attack, Fading = true, TakenBy = new[] { Filter } };
    private static readonly SimDrawCard TakenAttack = new("taken attack") { Type = SimCardType.Attack, TakenBy = new[] { Filter } };
    private static readonly SimDrawCard PlainSkill = new("plain skill") { Type = SimCardType.Skill };

    /// <summary>Your hand of <paramref name="handCount"/> cards with one Ethereal card, Feel No Pain 3, an enemy hitting 10.</summary>
    private static SimState FeelNoPainBoard(int handCount)
    {
        var state = Board(handCount, burningSticks: false, enemyHit: 10);
        state.You.Fading = 1;
        state.You.FadingTypes = new[] { SimCardType.Attack };
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        return state;
    }

    [Fact]
    public void ARandomTakeOfAnEtherealAttackNoLongerExhaustsItAsYourTurnEnds()
    {
        // Thrash with an Ethereal Attack and a Skill in hand: the Attack is exhausted once, by the play (3 block against the 10). Before: the card was told
        // only its type, the Ethereal one kept as fading, so it exhausted again as the turn ended (6 block): silently wrong.
        var outcome = SimEngine.Run(FeelNoPainBoard(handCount: 2),
            Taking(RandomExhausted(matching: 1, new SimDrawGroup(EtherealAttack, Count: 1), new SimDrawGroup(PlainSkill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }

    [Fact]
    public void ARandomTakeIsABranchPerCardItLetsThrough()
    {
        // Thrash with an Ethereal Attack, a plain Attack and a Skill in hand: half the rolls take the Ethereal one (7 lost), half the plain one, the
        // Ethereal one exhausting as the turn ends (4 lost); the Skill is never taken.
        var outcome = SimEngine.Run(FeelNoPainBoard(handCount: 3), Taking(RandomExhausted(matching: 2,
            new SimDrawGroup(EtherealAttack, Count: 1), new SimDrawGroup(TakenAttack, Count: 1), new SimDrawGroup(PlainSkill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        var lost = outcome.Branches.GroupBy(branch => 50 - branch.You.Hp).ToDictionary(group => group.Key, group => group.Sum(branch => branch.Weight));
        Assert.Equal(new[] { 4, 7 }, lost.Keys.Order());
        Assert.Equal(lost[4], lost[7], precision: 6);
    }

    [Fact]
    public void ARandomTakeWhoseHandIsntHeldRunsWhatActsWhenExhaustedOfItsKind()
    {
        // Thrash with a hand not held (a card beyond the ones read) and an Attack that acts when exhausted there: which Attack goes isn't followed, so the
        // play's ExhaustFromHandAction of Attacks runs as before, and the card acting among a kind's cards is unknown.
        var state = FeelNoPainBoard(handCount: 3);
        state.You.ExhaustingInHand = new() { new ExhaustingCard(HandCard: 3, Energy: 1, SimCardType.Attack, SimExhaustTimes.PlayCount) };
        var outcome = SimEngine.Run(state, Taking(RandomExhausted(matching: 1, new SimDrawGroup(EtherealAttack, Count: 1), new SimDrawGroup(PlainSkill, Count: 1))));
        Assert.Contains("it exhausts a random card of a kind from your hand, and a card that acts when exhausted (Drum of Battle) is one", outcome.UnmodelledReasons);
    }

    [Fact]
    public void ACardMadeIntoYourHandIsTakenAsItIs()
    {
        // A play that makes an Ethereal Attack into your hand (its profile read: SimPlayer.MadeCards), then exhausts a random Attack of your hand, with only
        // a Skill there as it starts: the made Attack is the one exhausted, once (Feel No Pain 3 against the 10). Before: the hand wasn't held (a card made
        // into it), so the take ran as before and the Ethereal Attack exhausted again as the turn ended (6 block): silently wrong (decision #452).
        var state = FeelNoPainBoard(handCount: 1);
        state.You.Fading = 0;
        state.You.FadingTypes = Array.Empty<SimCardType>();
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = EtherealAttack };
        var make = new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, MadeCard = "Made", TakenBy = new[] { Filter } };
        var outcome = SimEngine.Run(state, Taking(make, RandomExhausted(matching: 0, new SimDrawGroup(PlainSkill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }

    [Fact]
    public void ACardMadeIntoYourHandThatYouMaySkipLeavesTheTakeAsItWas()
    {
        // The same card offered with a skip (Discovery's pick, decision #408): whether it's in your hand is your later decision, so it isn't held as the
        // card taken, and the take isn't the made card's certain outcome.
        var state = FeelNoPainBoard(handCount: 1);
        state.You.Fading = 0;
        state.You.FadingTypes = Array.Empty<SimCardType>();
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = EtherealAttack };
        var make = new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, MadeCard = "Made", TakenBy = new[] { Filter }, YouMaySkip = true };
        var outcome = SimEngine.Run(state, Taking(make, RandomExhausted(matching: 0, new SimDrawGroup(PlainSkill, Count: 1))));
        Assert.False(outcome.UnmodelledReasons.Count == 0 && outcome.TakenMin == 7 && outcome.TakenMax == 7);
    }

    [Fact]
    public void APickWithAFilterIsAmongTheCardsItLetsThrough()
    {
        // A pick of a Skill of your hand to exhaust (a pick's test of the card, with no other way), an Attack and an Ethereal Skill in hand: it takes the
        // Skill, which no longer exhausts as your turn ends (Feel No Pain 3 once: 7 of the 10).
        var ethereal = new SimDrawCard("ethereal skill") { Type = SimCardType.Skill, Fading = true, TakenBy = new[] { Filter } };
        var state = Board(handCount: 2, burningSticks: false, enemyHit: 10);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var take = new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, Filter = Filter, Matching = 1,
            PickedFrom = new[] { new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(ethereal, Count: 1) } };
        var outcome = SimEngine.Run(state, Taking(take));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }

    // ---- every pile's cards (decision #889)

    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Status = new("status") { Type = SimCardType.Status, TakenBy = new[] { Filter } };

    /// <summary>
    /// Flak Cannon: your hand's statuses leave it, then every pile's are exhausted one after another, then it hits once for 5 a card exhausted.
    /// <paramref name="hand"/> statuses and one plain card in hand, the piles as they are.
    /// </summary>
    private static SimPlay FlakCannon(int hand, SimDrawPile pile)
    {
        int Listed(IEnumerable<SimDrawGroup> groups) => groups.Where(group => group.Card.TakenBy != null).Sum(group => group.Count);
        var every = hand + pile.Top.Count(card => card.TakenBy != null) + Listed(pile.Rest) + Listed(pile.Discard);
        var play = Taking(
            new TakeFromHandAction(HandTakeWay.Each) { Filter = Filter, Matching = hand, PickedFrom = new[] { new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Status, Count: hand) } },
            new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted, Leaves = false, Filter = SimDrawCard.EveryPile + Filter, Matching = every, TakenType = SimCardType.Status },
            new AttackAction(Hits: every, SimPlay.Target.Random, new DamageSpec(Base: 5m, SimProps.Move) { Fixed = true, BaseOn = new Dictionary<int, decimal> { [1] = 5m } }) { HitsFrom = SimCount.CardsTaken });
        return play;
    }

    /// <summary>The board of a Flak Cannon: Joss Paper drawing at the <paramref name="jossDrawsAt"/>th card exhausted (none: no Joss Paper).</summary>
    private static SimState FlakBoard(int hand, SimDrawPile pile, int? jossDrawsAt = null)
    {
        var state = Board(handCount: hand + 1, burningSticks: false);
        state.Enemies[0].Hp = 200;
        state.You.Draw = pile;
        if (jossDrawsAt is { } at)
        {
            state.WithRelic(Who.You, RelicId.JossPaper, "ExhaustAmount", value: 5);
            state.You.Fields = state.You.Fields.With(((ReadModel)SimModels.Get(RelicId.JossPaper.Name)!).FieldKey("CardsExhausted"), 5 - at);
        }
        return state;
    }

    private static List<SimState> After(SimState state, SimPlay play)
    {
        SimEngine.ApplyPlayTo(state, play, out var branches, out var truncated);
        Assert.False(truncated);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        return branches;
    }

    [Fact]
    public void ATakeOfEveryPilesCardsTakesThemFromThePilesToo()
    {
        // Two statuses in hand, two in the draw pile (one known to be on top), three in the discard pile: seven exhausted, seven hits, and the piles left
        // without them. Before: as many as your hand had cards left (one here), silently.
        var pile = new SimDrawPile { Top = { Plain, Status }, Rest = { new(Plain, Count: 4), new(Status, Count: 1) }, Discard = { new(Status, Count: 3), new(Plain, Count: 2) } };
        var branch = Assert.Single(After(FlakBoard(hand: 2, pile), FlakCannon(hand: 2, pile)));
        Assert.Equal(200 - 7 * 5, branch.Enemies[0].Hp);
        Assert.Equal(7, branch.PlayEvents[CardEvent.Exhausted]);
        Assert.Equal((1, 5, 2 + 1), (branch.You.HandCount, branch.You.Draw!.Count, branch.You.Draw.DiscardCount));
        Assert.Null(branch.You.Draw.Gone); // (the card played joined the discard pile's two)
        Assert.All(branch.You.Draw.Top.Concat(branch.You.Draw.Rest.Concat(branch.You.Draw.Discard).Select(group => group.Card)), card => Assert.Null(card.TakenBy));
    }

    [Fact]
    public void WithNoCardLeftInHandEveryPilesStillGo()
    {
        // The owner's play: nothing in hand but the statuses. Before: none exhausted, no hit.
        var pile = new SimDrawPile { Rest = { new(Plain, Count: 2), new(Status, Count: 2) }, Discard = { new(Status, Count: 2) } };
        var state = FlakBoard(hand: 2, pile);
        state.You.HandCount = 3;
        var play = FlakCannon(hand: 2, pile);
        play.Body[0] = (TakeFromHandAction)play.Body[0] with { PickedFrom = new[] { new SimDrawGroup(Status, Count: 2) } };
        var branch = Assert.Single(After(state, play));
        Assert.Equal(200 - 6 * 5, branch.Enemies[0].Hp);
        Assert.Equal(0, branch.You.HandCount);
    }

    [Fact]
    public void AStatusDrawnBetweenTheExhaustsIsStillTaken()
    {
        // Joss Paper draws as the first of your hand's two is exhausted, from a draw pile of one status and three plain cards: a status (1 in 4) is one of the
        // cards listed, so it's exhausted from your hand and your hand is left as it was; a plain card stays. Four hits whatever is drawn.
        var pile = new SimDrawPile { Rest = { new(Plain, Count: 3), new(Status, Count: 1) }, Discard = { new(Status, Count: 1) } };
        var branches = After(FlakBoard(hand: 2, pile, jossDrawsAt: 1), FlakCannon(hand: 2, pile));
        Assert.All(branches, branch => Assert.Equal(200 - 4 * 5, branch.Enemies[0].Hp));
        Assert.All(branches, branch => Assert.Equal(1, branch.You.Drawn));
        Assert.Equal(0.25, branches.Where(branch => branch.You.HandCount == 1).Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(0.75, branches.Where(branch => branch.You.HandCount == 2).Sum(branch => branch.Weight), precision: 9);
        Assert.All(branches, branch => Assert.Equal(branch.You.HandCount == 1 ? 3 : 2, branch.You.Draw!.Count));
    }

    [Fact]
    public void ADrawBetweenTheDrawPilesOwnKnowsTheyWentFromTheTop()
    {
        // No status in hand, two in a draw pile of three: the first exhausted was the topmost of them, then Joss Paper draws the top of what's left. In the six
        // orders of status, status, plain the plain card is above both or between them in two of three: the draw is the plain card 2 in 3 (not 1 in 2, as if what's
        // left were in a random order), a status, exhausted next, 1 in 3.
        var pile = new SimDrawPile { Rest = { new(Plain, Count: 1), new(Status, Count: 2) } };
        var state = FlakBoard(hand: 0, pile, jossDrawsAt: 1);
        var play = FlakCannon(hand: 0, pile);
        play.Body[0] = (TakeFromHandAction)play.Body[0] with { PickedFrom = new[] { new SimDrawGroup(Plain, Count: 1) } };
        var branches = After(state, play);
        Assert.All(branches, branch => Assert.Equal(200 - 2 * 5, branch.Enemies[0].Hp));
        Assert.Equal(2.0 / 3, branches.Where(branch => branch.You.HandCount == 2).Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(1.0 / 3, branches.Where(branch => branch.You.HandCount == 1).Sum(branch => branch.Weight), precision: 9);
        Assert.All(branches, branch => Assert.Equal(branch.You.HandCount == 2 ? 0 : 1, branch.You.Draw!.Count));
    }

    [Fact]
    public void AStatusShuffledInBetweenTheExhaustsIsStillTaken()
    {
        // An empty draw pile, a status in hand, one and a plain card in the discard pile: Joss Paper's draw shuffles them in. Two hits either way, and no
        // status left anywhere.
        var pile = new SimDrawPile { Discard = { new(Plain, Count: 1), new(Status, Count: 1) } };
        var branches = After(FlakBoard(hand: 1, pile, jossDrawsAt: 1), FlakCannon(hand: 1, pile));
        Assert.All(branches, branch => Assert.Equal(200 - 2 * 5, branch.Enemies[0].Hp));
        Assert.Equal(0.5, branches.Where(branch => branch.You.HandCount == 1).Sum(branch => branch.Weight), precision: 9);
        Assert.All(branches, branch => Assert.Equal(branch.You.HandCount == 1 ? 1 : 0, branch.You.Draw!.Count));
        Assert.All(branches, branch => Assert.DoesNotContain(branch.You.Draw!.Rest, group => group.Card.TakenBy != null));
    }

    [Fact]
    public void AReplayTakesWhatsBeenMadeSince()
    {
        // Played twice with a status made into your discard pile by each play: the second play exhausts and hits for the first's one only.
        var pile = new SimDrawPile { Rest = { new(Plain, Count: 2) }, Discard = { new(Status, Count: 2) } };
        var state = FlakBoard(hand: 0, pile);
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Dazed"] = Status };
        var play = FlakCannon(hand: 0, pile);
        play.Body[0] = (TakeFromHandAction)play.Body[0] with { PickedFrom = new[] { new SimDrawGroup(Plain, Count: 1) } };
        play.Body.Add(new CardEventAction(CardEvent.Generated, Count: 1) { MadeCard = "Dazed", IntoPile = SimMadeInto.Discard });
        play.Plays = 2;
        play.Card = play.Card! with { PlayCount = 2 };
        var branch = Assert.Single(After(state, play));
        Assert.Equal(200 - (2 + 1) * 5, branch.Enemies[0].Hp);
        Assert.Equal(1 + 1, branch.You.Draw!.DiscardCount); // the second play's status and the card played
    }
}
