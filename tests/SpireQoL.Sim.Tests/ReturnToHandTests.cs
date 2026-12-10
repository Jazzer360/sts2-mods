using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards that bring themselves back to your hand by their own hooks, read from their code (decision #549): Make It So's AfterCardPlayedLate (each copy outside
/// your hand when your Skills finished this turn reach a multiple of 3), Right Hand Hand's (each copy in your discard pile on a play whose energy value is 2 or
/// more) and Whistling Arrows' AfterArrowShot (each copy in your discard pile when you shoot an arrow). Each copy is a card listener in its pile, followed
/// through your piles; CardPileCmd.Add(this, PileType.Hand) moves it to your hand, or to your discard pile when the hand is full.
/// </summary>
public class ReturnToHandTests
{
    private static SimDrawCard Copy(CardId card) => new(card.Name) { Listens = card.Name };

    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>Your board: one enemy, a hand of <paramref name="hand"/> (the card played among them), the Skills you finished this turn, your piles.</summary>
    private static SimState Board(int hand, int skills = 0, IEnumerable<SimDrawGroup>? draw = null, IEnumerable<SimDrawGroup>? discard = null,
        IEnumerable<SimFollowedCopy>? held = null, int arrows = 0, IEnumerable<SimDrawCard>? discardOrder = null, params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.AddRange(enemies.Length > 0 ? enemies : new[] { Enemy(id: 0, hp: 50) });
        state.You.HandCount = hand;
        state.You.Energy = 3;
        state.You.Arrows = arrows;
        state.You.Turn = state.You.Turn.With(SimKeys.Plays(PlayStage.Started), skills).With(SimKeys.Plays(PlayStage.Finished), skills)
            .With(SimKeys.Plays(PlayStage.Started, SimCardType.Skill), skills).With(SimKeys.Plays(PlayStage.Finished, SimCardType.Skill), skills);
        state.You.Draw = new SimDrawPile { DiscardOrder = discardOrder?.ToList() };
        state.You.Draw.Rest.AddRange(draw ?? Array.Empty<SimDrawGroup>());
        state.You.Draw.Discard.AddRange(discard ?? Array.Empty<SimDrawGroup>());
        state.You.HoldCopies(held);
        state.You.ExhaustPile = held?.Count(copy => copy.Pile == SimCopyPile.Exhaust) ?? 0;
        foreach (var group in state.You.Draw.Rest.Concat(state.You.Draw.Discard))
            if (group.Card.Listens is { } listens) state.You.Cards = state.You.Cards.Add(new CardId(listens), delta: group.Count);
        foreach (var copy in held ?? Array.Empty<SimFollowedCopy>())
            state.You.Cards = state.You.Cards.Add(new CardId(copy.Card.Listens!), delta: 1);
        return state;
    }

    private static SimPlay Play(string name, SimCardType type, int energy, int draws = 0, int plays = 1, params SimCardTag[] tags)
    {
        var play = new SimPlay
        {
            Name = name, IsAttack = type == SimCardType.Attack, HandCard = 7, HandDelta = -1 + draws, Draws = draws, Plays = plays, PileProfile = Plain,
            TargetId = type == SimCardType.Attack ? 0 : Who.None,
            Card = new SimCardPlay(new SimCard(name, type) { Energy = energy, Tags = tags.ToHashSet(), Targets = type == SimCardType.Attack ? SimPlay.Target.Single : SimPlay.Target.None },
                Who.You, type == SimCardType.Attack ? 0 : Who.None, PlayIndex: 0, PlayCount: plays, AutoPlay: false),
        };
        if (draws > 0) play.Body.Add(new CardEventAction(CardEvent.Drawn, draws));
        return play;
    }

    private static SimPlay Skill(int energy = 1, int draws = 0, int plays = 1) => Play("Defend", SimCardType.Skill, energy, draws, plays);

    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state.Clone(), SimScript.Of(play), out var branches, out _);
        return branches;
    }

    private static bool Returned(SimState branch, CardId card) => branch.Fired.Has(SimKeys.Returned(card.Name));

    private static int Discarded(SimState branch, CardId card) => branch.You.Draw!.Discard.Where(group => group.Card.Listens == card.Name).Sum(group => group.Count);

    [Fact]
    public void MakeItSoComesBackFromYourDiscardPileOnYourThirdSkill()
    {
        var board = Board(hand: 5, skills: 2, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        var after = Assert.Single(Played(board, Skill()));
        Assert.True(Returned(after, CardId.MakeItSo));
        Assert.Equal(5, after.You.HandCount);
        Assert.Equal(0, Discarded(after, CardId.MakeItSo));
        Assert.Contains(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand);
        Assert.Null(after.Unmodelled);
        // On the second Skill, nothing.
        var early = Assert.Single(Played(Board(hand: 5, skills: 1, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) }), Skill()));
        Assert.False(Returned(early, CardId.MakeItSo));
        Assert.Equal(4, early.You.HandCount);
    }

    [Fact]
    public void MakeItSoComesBackFromYourExhaustAndDrawPilesButNotFromYourHand()
    {
        var board = Board(hand: 5, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) },
            held: new[] { new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand), new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Exhaust) });
        var after = Assert.Single(Played(board, Skill()));
        // The one in your hand stays (its pile is your hand); the draw pile's and the exhaust pile's come back.
        Assert.Equal(4 + 2, after.You.HandCount);
        Assert.Equal(0, after.You.ExhaustPile);
        Assert.Equal(0, after.You.Draw!.Count);
        Assert.Equal(3, after.You.Copies!.Count(copy => copy.Pile == SimCopyPile.Hand));
    }

    [Fact]
    public void CopiesYourWholeHandExhaustedComeBackInAnOrderNotHeld()
    {
        // Your whole hand exhausted (Fiend Fire's loop over it, in the hand's order, which the simulation doesn't hold) with a Make It So and an enchanted one
        // in it, then the play draws 9: on your third Skill both come back from your exhaust pile with room for one. Which is first there is the hand's order:
        // unknown. Before: the one held first came back, as if that order were known (TRACKER "kept twice", part (d)).
        var enchanted = Copy(CardId.MakeItSo) with { Key = CardId.MakeItSo.Name + "/enchanted" };
        var differ = Played(WholeHandExhaustBoard(Copy(CardId.MakeItSo), enchanted), WholeHandExhaustedThenDraws());
        Assert.Contains(differ, branch => branch.Unmodelled != null);
        // Two alike: whichever is first, the same card comes back.
        var alike = Assert.Single(Played(WholeHandExhaustBoard(Copy(CardId.MakeItSo), Copy(CardId.MakeItSo)), WholeHandExhaustedThenDraws()));
        Assert.Null(alike.Unmodelled);
        Assert.True(Returned(alike, CardId.MakeItSo));
        Assert.Equal(10, alike.You.HandCount);
        Assert.Equal(1, Discarded(alike, CardId.MakeItSo));
    }

    private static SimState WholeHandExhaustBoard(SimDrawCard first, SimDrawCard second) =>
        Board(hand: 3, skills: 2, draw: new[] { new SimDrawGroup(Plain, Count: 9) },
            held: new[] { new SimFollowedCopy(first, SimCopyPile.Hand), new SimFollowedCopy(second, SimCopyPile.Hand) });

    private static SimPlay WholeHandExhaustedThenDraws()
    {
        var play = Skill(draws: 9);
        play.Body.Insert(0, new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted });
        return play;
    }

    [Fact]
    public void ACopyThePlayDrewIsInYourHandAndStays()
    {
        // The Skill draws the draw pile's only card, a Make It So: in your hand as the Late pass runs, it doesn't come back (it's there already).
        var board = Board(hand: 5, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        var after = Assert.Single(Played(board, Skill(draws: 1)));
        Assert.False(Returned(after, CardId.MakeItSo));
        Assert.Equal(5, after.You.HandCount);
        Assert.Single(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand);
    }

    [Fact]
    public void RightHandHandComesBackOnAPlayOfTwoEnergyOrMore()
    {
        var discard = new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 2) };
        var cheap = Assert.Single(Played(Board(hand: 5, discard: discard), Skill(energy: 1)));
        Assert.False(Returned(cheap, CardId.RightHandHand));
        Assert.Equal(2, Discarded(cheap, CardId.RightHandHand));
        var costly = Assert.Single(Played(Board(hand: 5, discard: discard), Skill(energy: 2)));
        Assert.True(Returned(costly, CardId.RightHandHand));
        Assert.Equal(4 + 2, costly.You.HandCount);
        Assert.Equal(0, Discarded(costly, CardId.RightHandHand));
    }

    [Fact]
    public void AFullHandSendsItToYourDiscardPile()
    {
        // 10 cards with the one played: room for one (the card played has left it), so one of the two Right Hand Hands comes back, the other stays.
        var discard = new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 2) };
        var after = Assert.Single(Played(Board(hand: 10, discard: discard), Skill(energy: 2)));
        Assert.True(Returned(after, CardId.RightHandHand));
        Assert.Equal(10, after.You.HandCount);
        Assert.Equal(1, Discarded(after, CardId.RightHandHand));
        Assert.Null(after.Unmodelled);
        // The one left out is logged as turned away from your hand, the one that came back as joining it (decision #584).
        Assert.Equal(1, after.Fired[SimKeys.TurnedAwayFromHand]);
        Assert.True(after.Fired.Has(SimKeys.JoinedHand));
        // A Make It So from your draw pile into a hand the play filled (its draw of the known top card) goes to your discard pile (CardPileCmd.Add).
        var filled = Board(hand: 10, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        filled.You.Draw!.Top.Add(Plain);
        var full = Assert.Single(Played(filled, Skill(draws: 1)));
        Assert.False(Returned(full, CardId.MakeItSo));
        Assert.Equal(0, full.You.Draw!.Count);
        Assert.Equal(1, Discarded(full, CardId.MakeItSo));
        Assert.Equal(1, full.Fired[SimKeys.TurnedAwayFromHand]);
        Assert.False(full.Fired.Has(SimKeys.JoinedHand)); // the draw joined it, which isn't a card given to it
    }

    [Fact]
    public void ACopyAutoPlayedFromYourHandIsFollowedWhereItsPlaySendsIt()
    {
        // The Fool's way (an auto-play of your hand's cards) plays the Make It So in your hand during your second Skill: it goes to your discard pile as its
        // profile, as a card played from your hand does, so that Skill finishing (your third) brings it back (decision #737). Before: where it went after
        // its auto-play wasn't followed, and its return was unknown.
        const string key = "Card#0";
        var makeItSo = Copy(CardId.MakeItSo);
        var board = Board(hand: 5, skills: 1, held: new[] { new SimFollowedCopy(makeItSo, SimCopyPile.Hand) });
        var itsPlay = Play(CardId.MakeItSo.Name, SimCardType.Skill, energy: 1);
        itsPlay.HandCard = 21;
        itsPlay.AutoPlay = true;
        itsPlay.PileProfile = makeItSo;
        itsPlay.Card = itsPlay.Card! with { Card = itsPlay.Card.Card with { HandId = 21 }, AutoPlay = true };
        board.You.AutoHand = new() { new SimHandCard { Id = 21, Name = CardId.MakeItSo.Name, AutoPlayedBy = new[] { key }, Plays = { itsPlay } } };
        board.You.PileAutoPlays = new SimPileAutoPlays(new[] { key }) { FromHand = true };
        var skill = Skill();
        skill.Body.Add(new AutoPlayCardsAction(key, SimPile.Hand, AutoPlayWay.Each, Count: 0));
        var after = Assert.Single(Played(board, skill));
        Assert.Null(after.Unmodelled);
        Assert.True(Returned(after, CardId.MakeItSo));
        Assert.Equal(0, Discarded(after, CardId.MakeItSo));
        Assert.Single(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand);
    }

    /// <summary>A copy of Make It So upgraded: another profile of the same class.</summary>
    private static SimDrawCard Upgraded(CardId card) => new(card.Name + "+1") { Listens = card.Name };

    private static readonly SimDrawGroup[] BothDiscarded = { new(Copy(CardId.MakeItSo), Count: 1), new(Copy(CardId.RightHandHand), Count: 1) };

    [Fact]
    public void AFullHandTakesTheFirstOfYourDiscardPileInItsOrder()
    {
        // Your third Skill of 2 energy: a Make It So and a Right Hand Hand in your discard pile both come back in one Late pass, with room for one. The hook
        // tells the discard pile's cards from its first (CombatState.IterateHookListeners over PlayerCombatState.AllPiles), whatever their class: the first
        // one discarded comes back, the other stays.
        var makeItSoFirst = Assert.Single(Played(Board(hand: 10, skills: 2, discard: BothDiscarded, discardOrder: new[] { Copy(CardId.MakeItSo), Copy(CardId.RightHandHand) }), Skill(energy: 2)));
        Assert.Null(makeItSoFirst.Unmodelled);
        Assert.True(Returned(makeItSoFirst, CardId.MakeItSo));
        Assert.False(Returned(makeItSoFirst, CardId.RightHandHand));
        Assert.Equal(10, makeItSoFirst.You.HandCount);
        Assert.Equal(1, Discarded(makeItSoFirst, CardId.RightHandHand));
        Assert.Equal(new[] { CardId.RightHandHand.Name }, makeItSoFirst.You.Draw!.KnownDiscardOrder()!.Select(card => card.Listens));
        var rightHandHandFirst = Assert.Single(Played(Board(hand: 10, skills: 2, discard: BothDiscarded, discardOrder: new[] { Copy(CardId.RightHandHand), Copy(CardId.MakeItSo) }), Skill(energy: 2)));
        Assert.Null(rightHandHandFirst.Unmodelled);
        Assert.True(Returned(rightHandHandFirst, CardId.RightHandHand));
        Assert.False(Returned(rightHandHandFirst, CardId.MakeItSo));
        Assert.Equal(1, Discarded(rightHandHandFirst, CardId.MakeItSo));
        // With room for both, each comes back once (the engine's pass runs both classes' copies; the second class's own turn in the hook is passed over).
        var both = Assert.Single(Played(Board(hand: 9, skills: 2, discard: BothDiscarded, discardOrder: new[] { Copy(CardId.RightHandHand), Copy(CardId.MakeItSo) }), Skill(energy: 2)));
        Assert.Equal(8 + 2, both.You.HandCount);
        Assert.Equal(0, Discarded(both, CardId.MakeItSo) + Discarded(both, CardId.RightHandHand));
    }

    [Fact]
    public void WhichOfYourDiscardPileAFullHandLeftOutIsUnknownWhereItsOrderIsntKept()
    {
        // The same pass with the discard pile's order not kept (a pile built without it): which came first isn't known.
        var after = Assert.Single(Played(Board(hand: 10, skills: 2, discard: BothDiscarded), Skill(energy: 2)));
        Assert.Contains("discard pile came first", after.Unmodelled);
        Assert.Equal(10, after.You.HandCount);
        // Copies of one profile need no order: the first comes back, the other stays.
        var same = Assert.Single(Played(Board(hand: 10, skills: 2, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 2) }), Skill()));
        Assert.Null(same.Unmodelled);
        Assert.Equal(1, Discarded(same, CardId.MakeItSo));
    }

    [Fact]
    public void AFullHandTakesYourDrawPileBeforeYourDiscardPileAndThatBeforeYourExhaustPile()
    {
        // AllPiles' order: the draw pile's Make It So before the discard pile's Right Hand Hand, which comes before the exhaust pile's Make It So.
        var drawFirst = Assert.Single(Played(Board(hand: 10, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) },
            discard: new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1) }), Skill(energy: 2)));
        Assert.Null(drawFirst.Unmodelled);
        Assert.True(Returned(drawFirst, CardId.MakeItSo));
        Assert.False(Returned(drawFirst, CardId.RightHandHand));
        Assert.Equal(0, drawFirst.You.Draw!.Count);
        var discardFirst = Assert.Single(Played(Board(hand: 10, skills: 2, discard: new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1) },
            held: new[] { new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Exhaust) }), Skill(energy: 2)));
        Assert.Null(discardFirst.Unmodelled);
        Assert.True(Returned(discardFirst, CardId.RightHandHand));
        Assert.False(Returned(discardFirst, CardId.MakeItSo));
        // The exhaust pile's Make It So had no room: CardPileCmd.Add sends it to the discard pile, after the cards there.
        Assert.Equal(0, discardFirst.You.ExhaustPile);
        Assert.Equal(1, Discarded(discardFirst, CardId.MakeItSo));
    }

    [Fact]
    public void WhichOfYourDrawPileAFullHandLeftOutIsItsHiddenOrder()
    {
        // A Make It So and an upgraded one in your draw pile's unordered rest, room for one: which is nearer the top is hidden, so which comes back is unknown.
        var mixed = Assert.Single(Played(Board(hand: 10, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Upgraded(CardId.MakeItSo), Count: 1) }), Skill()));
        Assert.Contains("hidden order", mixed.Unmodelled);
        // A known top card comes first: the upgraded one placed on top comes back, the other goes to your discard pile.
        var onTop = Board(hand: 10, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        onTop.You.Draw!.Top.Add(Upgraded(CardId.MakeItSo));
        var after = Assert.Single(Played(onTop, Skill()));
        Assert.Null(after.Unmodelled);
        Assert.Equal(0, after.You.Draw!.Count);
        Assert.Equal(new[] { Copy(CardId.MakeItSo).Key }, after.You.Draw.Discard.Where(group => group.Card.Listens != null).Select(group => group.Card.Key));
        Assert.Contains(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand && copy.Card.Key == Upgraded(CardId.MakeItSo).Key);
    }

    [Fact]
    public void YourDiscardPilesOrderFollowsTheCardsThatComeAndGo()
    {
        var makeItSo = Copy(CardId.MakeItSo);
        var rightHandHand = Copy(CardId.RightHandHand);
        var pile = new SimDrawPile { Discard = { new SimDrawGroup(makeItSo, Count: 2), new SimDrawGroup(rightHandHand, Count: 1) }, DiscardOrder = new[] { makeItSo, rightHandHand, makeItSo } };
        // A card discarded goes to the bottom, last in the order; one that isn't followed changes nothing.
        Assert.Equal(new[] { makeItSo, rightHandHand, makeItSo, rightHandHand }, pile.WithDiscarded(rightHandHand).KnownDiscardOrder());
        Assert.Equal(new[] { makeItSo, rightHandHand, makeItSo }, pile.WithDiscarded(Plain).KnownDiscardOrder());
        // A Right Hand Hand taken out (its only copy): the order of the rest stays. A Make It So taken by its profile (a pick, a random auto-play): its two
        // copies aren't next to each other, so which left changes the order: not known.
        Assert.Equal(new[] { makeItSo, makeItSo }, pile.WithoutOneDiscarded(1).KnownDiscardOrder());
        Assert.Null(pile.WithoutOneDiscarded(0).KnownDiscardOrder());
        // Discarded in an order not known (a hand's): known only while they're all one profile.
        Assert.Null(new SimDrawPile().WithDiscarded(makeItSo, orderKnown: false).WithDiscarded(rightHandHand, orderKnown: false).KnownDiscardOrder());
        Assert.Equal(new[] { makeItSo, makeItSo }, new SimDrawPile().WithDiscarded(makeItSo, orderKnown: false).WithDiscarded(makeItSo, orderKnown: false).KnownDiscardOrder());
        // Shuffled into the draw pile: none left.
        Assert.Empty(pile.Shuffled().KnownDiscardOrder()!);
    }

    [Fact]
    public void TheCopyThatComesBackLeavesItsOwnPlaceInYourDiscardPile()
    {
        // Your discard pile: Make It So, Right Hand Hand, Make It So; a Skill of 1 energy, the third: both Make It Sos come back, Right Hand Hand (2 energy) stays.
        var makeItSo = Copy(CardId.MakeItSo);
        var rightHandHand = Copy(CardId.RightHandHand);
        var board = Board(hand: 5, skills: 2, discard: new[] { new SimDrawGroup(makeItSo, Count: 2), new SimDrawGroup(rightHandHand, Count: 1) },
            discardOrder: new[] { makeItSo, rightHandHand, makeItSo });
        var after = Assert.Single(Played(board, Skill()));
        Assert.Null(after.Unmodelled);
        Assert.Equal(4 + 2, after.You.HandCount);
        Assert.Equal(new[] { rightHandHand }, after.You.Draw!.KnownDiscardOrder());
        // With no room (the Skill draws your known top card into the place it left), each Make It So's CardPileCmd.Add to your hand puts it into your discard
        // pile again, at its bottom: they end after Right Hand Hand, in the order they were told.
        var upgraded = Upgraded(CardId.MakeItSo);
        var full = Board(hand: 10, skills: 2, discard: new[] { new SimDrawGroup(makeItSo, Count: 1), new SimDrawGroup(rightHandHand, Count: 1), new SimDrawGroup(upgraded, Count: 1) },
            discardOrder: new[] { makeItSo, rightHandHand, upgraded });
        full.You.Draw!.Top.Add(Plain);
        var stayed = Assert.Single(Played(full, Skill(draws: 1)));
        Assert.Null(stayed.Unmodelled);
        Assert.False(Returned(stayed, CardId.MakeItSo));
        Assert.Equal(new[] { rightHandHand, makeItSo, upgraded }, stayed.You.Draw!.KnownDiscardOrder());
    }

    [Fact]
    public void APassListsEveryClasssCopiesInTheGamesOrderOfTheirCards()
    {
        // CombatState.IterateHookListeners: the hand, the draw pile from its top, the discard pile from its first, the exhaust pile, the play pile; every card
        // in turn, whatever its class. Whistling Arrows doesn't hear AfterCardPlayedLate: it isn't listed.
        var upgraded = Upgraded(CardId.MakeItSo);
        var board = Board(hand: 5, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) },
            discard: new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1), new SimDrawGroup(upgraded, Count: 1), new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1) },
            held: new[] { new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Exhaust), new SimFollowedCopy(Copy(CardId.RightHandHand), SimCopyPile.Hand) },
            discardOrder: new[] { upgraded, Copy(CardId.WhistlingArrows), Copy(CardId.RightHandHand) });
        var listed = SimEngine.PileCopies(board, Who.You, HookName.AfterCardPlayedLate);
        Assert.Equal(new[]
        {
            (CardId.RightHandHand.Name, SimCopyPile.Hand), (CardId.MakeItSo.Name, SimCopyPile.Draw), (upgraded.Key, SimCopyPile.Discard),
            (CardId.RightHandHand.Name, SimCopyPile.Discard), (CardId.MakeItSo.Name, SimCopyPile.Exhaust),
        }, listed.Select(copy => (copy.Copy.Card.Key, copy.Copy.Pile)));
        Assert.DoesNotContain(listed, copy => copy.OrderUnknown);
        // The engine tells the pass once for its owner: the first class it reaches runs every class's copies, the others are passed over.
        var told = new List<string>();
        _ = SimEngine.Hook(board, nameof(SimModel.AfterCardPlayedLate), (model, owner, branch) => { told.Add(model.Name); return new[] { branch }; }).ToList();
        Assert.Single(told);
    }

    [Fact]
    public void TwoDiscardOrdersAreTwoBranches()
    {
        // Piles holding the same cards in another order key apart: a later pass over them can bring back another card.
        var makeItSo = Copy(CardId.MakeItSo);
        var rightHandHand = Copy(CardId.RightHandHand);
        SimState With(params SimDrawCard[] order) => Board(hand: 5, discard: BothDiscarded, discardOrder: order);
        Assert.NotEqual(With(makeItSo, rightHandHand).Key(), With(rightHandHand, makeItSo).Key());
        Assert.Equal(With(makeItSo, rightHandHand).Key(), With(makeItSo, rightHandHand).Key());
    }

    [Fact]
    public void WhistlingArrowsComesBackWhenYouShootAnArrow()
    {
        SimPlay Shot()
        {
            var play = Play("Shot", SimCardType.Attack, energy: 1, tags: SimCardTag.Shoot);
            play.Body.AddRange(new SimAction[] { new ShootAction(), Attack(baseDamage: 4, props: SimProps.Move | SimProps.FromArrow) with { TargetId = 0, NeedsArrow = true }, new ImpaleAction() });
            return play;
        }
        var discard = new[] { new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1) };
        var shot = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 1), Shot()));
        Assert.True(Returned(shot, CardId.WhistlingArrows));
        Assert.Equal(5, shot.You.HandCount);
        // With no arrow to shoot, the shot is empty: it stays.
        var empty = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 0), Shot()));
        Assert.False(Returned(empty, CardId.WhistlingArrows));
        Assert.Equal(4, empty.You.HandCount);
    }

    [Fact]
    public void WhatAnEarlierShotBroughtBackLeavesALaterShotsFullHandKnown()
    {
        // Decision #552. Two shots in one play are two passes of AfterArrowShot: the game tells every copy of the first before the second shot is fired.
        IEnumerable<SimState> Shot(SimState state) => SimEngine.Hook(state, nameof(SimModel.AfterArrowShot), (model, owner, copy) => model.AfterArrowShot(copy, owner, Who.You));
        var upgraded = Upgraded(CardId.WhistlingArrows);
        SimDrawGroup[] Differing() => new[] { new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1), new SimDrawGroup(upgraded, Count: 1) };
        // The first shot: a Whistling Arrows and an upgraded one in your discard pile, its order not kept, with room for both: both come back.
        var board = Board(hand: 3, discard: Differing(), arrows: 1);
        board.ArrowAwayAt = 0;
        var first = Assert.Single(Shot(board).ToList());
        Assert.Null(first.Unmodelled);
        Assert.Equal(5, first.You.HandCount);
        // Before the second shot, two more of them are in your discard pile (its order not kept) and your hand is full: neither has room, whichever is
        // told first, so both stay. The first shot's returns were all in your hand before this shot's pass began: nothing about them is unknown.
        first.You.HandCount = 10;
        first.You.Draw = new SimDrawPile();
        first.You.Draw.Discard.AddRange(Differing());
        first.ArrowAwayAt = 0;
        var second = Assert.Single(Shot(first).ToList());
        Assert.Null(second.Unmodelled);
        Assert.Equal(10, second.You.HandCount);
        Assert.Equal(2, Discarded(second, CardId.WhistlingArrows));
        // Inside one pass it still is: with room for one of the two, which comes back is the discard pile's order, not kept.
        second.You.HandCount = 9;
        second.ArrowAwayAt = 0;
        var third = Assert.Single(Shot(second).ToList());
        Assert.Contains("discard pile came first", third.Unmodelled);
    }

    [Fact]
    public void AShotAtADeadEnemyTellsNoOne()
    {
        // ArrowCmd.ShootArrowAtTarget returns before TryShootArrow when its target is dead: no AfterArrowShot, so Whistling Arrows stays.
        var play = Play("Shot", SimCardType.Attack, energy: 1, tags: SimCardTag.Shoot);
        play.Body.AddRange(new SimAction[] { Attack(baseDamage: 10) with { TargetId = 0 }, new ShootAction() });
        var discard = new[] { new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1) };
        var after = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 1, enemies: new[] { Enemy(id: 0, hp: 5), Enemy(id: 1, hp: 50) }), play));
        Assert.False(Returned(after, CardId.WhistlingArrows));
        Assert.Equal(1, after.You.Arrows);
    }

    [Fact]
    public void ATeammatesCopiesAreTheirsAndYourPlayDoesntAskThem()
    {
        // A teammate's piles aren't followed card by card (no draw pile read): their Make It So is in no pile followed, and your Skill isn't theirs, so
        // its hook stops at its owner's test: nothing unknown.
        var board = Board(hand: 5, skills: 2);
        board.Teammates.Add(new SimPlayer { Hp = 40, Cards = CardSet.Empty.With(CardId.MakeItSo, amount: 1) });
        var after = Assert.Single(Played(board, Skill()));
        Assert.Null(after.Unmodelled);
        Assert.DoesNotContain(after.Fired.Items, entry => entry.Name.StartsWith(SimKeys.ReturnedPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void AReplayedSkillRunsEachPlaysLatePassInTurn()
    {
        // A 2-energy Skill played twice as your second and third Skill: Right Hand Hand comes back on the first play, Make It So on the second.
        var board = Board(hand: 5, skills: 1, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1) });
        var after = Assert.Single(Played(board, Skill(energy: 2, plays: 2)));
        Assert.True(Returned(after, CardId.RightHandHand));
        Assert.True(Returned(after, CardId.MakeItSo));
        Assert.Equal(4 + 2, after.You.HandCount);
        Assert.Null(after.Unmodelled);
    }
}
