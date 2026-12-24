using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a projection's skipped commands set off (decision #867; decompile v0.115.0, main the same), read from the game's code (ReadModels/skip-listeners.json
/// and the read models' Tells): a projection goes past Toasty Mittens' pick and its exhaust (CardSelectCmd.FromHand, CardCmd.Exhaust: decision #866),
/// but CardCmd.Exhaust awaits Hook.AfterCardExhausted. Charon's Ashes hears it (CharonsAshes.AfterCardExhausted: card.Owner == base.Owner → CreatureCmd.Damage
/// to every enemy, which a projection follows: a hit's hooks), so the forecast audit's projection (SimState.ListenersOfSkipsUnknown) is unknown there;
/// Feel No Pain hears it too, and its block (CreatureCmd.GainBlock) tells AfterBlockGained in turn, where Juggernaut deals damage. The Intent
/// Forecast's own projection doesn't ask, so what it shows doesn't change.
/// </summary>
public class SkippedCommandListenerTests
{
    private static SimState Board(bool audit = true)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 60;
        state.You.Relics = state.You.Relics.With(RelicId.ToastyMittens, 0);
        state.Forecasting = true;
        state.ListenersOfSkipsUnknown = audit;
        return state;
    }

    private static SimState ToastyMittensActs(SimState state) =>
        Assert.Single(SimModels.Get(RelicId.ToastyMittens.Name)!.AfterPlayerTurnStart(state, owner: Who.You, player: Who.You));

    [Fact]
    public void NoListenerOfTheExhaustLeavesItKnown()
    {
        var after = ToastyMittensActs(Board());
        Assert.Null(after.Unmodelled);
        Assert.Equal(1, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void CharonsAshesHearingTheExhaustLeavesItUnknown()
    {
        var state = Board();
        state.You.Relics = state.You.Relics.With(RelicId.CharonsAshes, 0);
        var after = ToastyMittensActs(state);
        Assert.NotNull(after.Unmodelled);
        Assert.Contains(RelicId.CharonsAshes.Name, after.Unmodelled, StringComparison.Ordinal);
        Assert.Contains("AfterCardExhausted", after.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void ADrawIsntHeardByAListenerOfCardsMovedIntoTheDeck()
    {
        // DarkstonePeriapt.AfterCardChangedPiles acts only where the card moved is now in its owner's deck (card.Pile.Type == PileType.Deck), as Book of Five
        // Rings', Lucky Fysh's and Bing Bong's do (decision #878). The hand's draw a projection leaves out moves cards from the draw pile into the hand: none of
        // them hears it, and the audit's projection is known. Nor Toasty Mittens' exhaust, which tells AfterCardChangedPiles of a card moved into the
        // exhaust pile (decision #905: the pile its command names).
        var state = Fight();
        state.You.Relics = RelicSet.Empty.With(RelicId.DarkstonePeriapt, 0).With(RelicId.BookOfFiveRings, 0).With(RelicId.LuckyFysh, 0).With(RelicId.BingBong, 0);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        Assert.Equal(new[] { 6 }, audited.Lands);
        var drawn = Board();
        drawn.You.Relics = drawn.You.Relics.With(RelicId.DarkstonePeriapt, 0);
        SimEngine.SkipHeard(drawn, SimModels.DrawTells, Who.You, "a draw a projection leaves out", powerTold: null, draws: 2, aDraw: true);
        Assert.Null(drawn.Unmodelled);
        var exhausted = Board();
        exhausted.You.Relics = exhausted.You.Relics.With(RelicId.DarkstonePeriapt, 0);
        Assert.Null(ToastyMittensActs(exhausted).Unmodelled);
    }

    [Fact]
    public void ACommandThatMayPutACardInTheDeckIsHeardByItsListeners()
    {
        // A source whose pile isn't told apart from the deck (notIntoTheDeck false): Darkstone Periapt, whose own code there isn't read, leaves it unknown.
        var moved = Board();
        moved.You.Relics = RelicSet.Empty.With(RelicId.DarkstonePeriapt, 0);
        SimEngine.SkipHeard(moved, new[] { "AfterCardChangedPiles" }, Who.You, "a card moved", powerTold: null);
        Assert.Contains(RelicId.DarkstonePeriapt.Name, moved.Unmodelled, StringComparison.Ordinal);
        var elsewhere = Board();
        elsewhere.You.Relics = RelicSet.Empty.With(RelicId.DarkstonePeriapt, 0);
        SimEngine.SkipHeard(elsewhere, new[] { "AfterCardChangedPiles" }, Who.You, "a card moved", powerTold: null, notIntoTheDeck: true);
        Assert.Null(elsewhere.Unmodelled);
    }

    [Fact]
    public void TheIntentForecastsOwnProjectionDoesntAsk()
    {
        var state = Board(audit: false);
        state.You.Relics = state.You.Relics.With(RelicId.CharonsAshes, 0);
        Assert.Null(ToastyMittensActs(state).Unmodelled);
    }

    [Fact]
    public void WhatAListenerSetsOffInTurnIsHeardToo()
    {
        // Feel No Pain's block alone is what a projection doesn't follow; Juggernaut hears the AfterBlockGained it tells.
        var state = Board();
        state.You.Powers = PowerSet.Empty.With(PowerId.FeelNoPain, amount: 3);
        Assert.Null(ToastyMittensActs(state).Unmodelled);
        state.You.Powers = state.You.Powers.With(PowerId.Juggernaut, amount: 5);
        var after = ToastyMittensActs(state);
        Assert.Contains(PowerId.Juggernaut.Name, after.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void AListenerOfItsOwnChangesOnlyDoesntHearAnothersCommand()
    {
        // Hibernate's turn's-start code decrements itself (PowerCmd.Decrement(this)), which tells AfterPowerAmountChanged; Anticipate's (a temporary
        // Dexterity) acts only where the power told is itself (power == this).
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.Hibernate, amount: 1).With(PowerId.Anticipate, amount: 2);
        var after = Assert.Single(SimModels.Get(PowerId.Hibernate.Name)!.AfterPlayerTurnStart(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
    }

    /// <summary>
    /// A chain of listeners of the tests' own (the game's classes, what each hears and tells written here): Feel No Pain hears the exhaust and, in turn, a
    /// command tells AfterPowerAmountChanged about <paramref name="powerTold"/> (its PowerTold, decision #882: its own class for a command on itself);
    /// <paramref name="ownChange"/> hears only a change of its own (OnlyItsOwn, decision #875) and may change what a projection follows.
    /// </summary>
    private static Func<string, IReadOnlyList<SkipListener>> OwnChangeChain(PowerId ownChange, string powerTold) => hook => hook switch
    {
        "AfterCardExhausted" => new[] { new SkipListener(PowerId.FeelNoPain.Name, hook) { OwnersOnly = true, Tells = new[] { "AfterPowerAmountChanged" }, PowerTold = powerTold } },
        "AfterPowerAmountChanged" => new[] { new SkipListener(ownChange.Name, hook) { Follows = true, OnlyItsOwn = true } },
        _ => Array.Empty<SkipListener>(),
    };

    private static SimState ExhaustHeardBy(PowerId ownChange, string? powerTold, string? toldInTurn = null)
    {
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.FeelNoPain, amount: 3).With(ownChange, amount: 1);
        SimEngine.SkipHeard(state, new[] { "AfterCardExhausted" }, Who.You, "a skipped exhaust", powerTold,
            listenersOf: OwnChangeChain(ownChange, toldInTurn ?? PowerId.FeelNoPain.Name));
        return state;
    }

    [Fact]
    public void ALaterHopsOwnChangeIsHeardByItsOwnClass()
    {
        // Feel No Pain's own command tells AfterPowerAmountChanged of Feel No Pain: a listener of its own changes that is Feel No Pain hears it, whatever the source was.
        var state = ExhaustHeardBy(PowerId.FeelNoPain, powerTold: null);
        Assert.Contains($"{PowerId.FeelNoPain.Name} hears AfterPowerAmountChanged", state.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void ALaterHopsChangeIsntHeardByAnotherClassEvenTheSources()
    {
        // Anticipate hears only its own change; the one at the second hop is Feel No Pain's, so it isn't Anticipate's even where Anticipate's own code was the source.
        Assert.Null(ExhaustHeardBy(PowerId.Anticipate, powerTold: null).Unmodelled);
        Assert.Null(ExhaustHeardBy(PowerId.Anticipate, powerTold: PowerId.Anticipate.Name).Unmodelled);
    }

    [Fact]
    public void AChangeOfAnotherPowerIsHeardByAListenerOfItsOwnChanges()
    {
        // Decision #882: a teller whose command may change a power other than its own (SkipListening.AnyPower) is heard by Anticipate at that hop, and a
        // change the second hop's command makes to Anticipate itself is too; one it makes to Feel No Pain isn't.
        Assert.Contains($"{PowerId.Anticipate.Name} hears AfterPowerAmountChanged", ExhaustHeardBy(PowerId.Anticipate, powerTold: null, toldInTurn: SkipListening.AnyPower).Unmodelled, StringComparison.Ordinal);
        Assert.Contains($"{PowerId.Anticipate.Name} hears AfterPowerAmountChanged", ExhaustHeardBy(PowerId.Anticipate, powerTold: null, toldInTurn: PowerId.Anticipate.Name).Unmodelled, StringComparison.Ordinal);
        Assert.Null(ExhaustHeardBy(PowerId.Anticipate, powerTold: null, toldInTurn: PowerId.FeelNoPain.Name).Unmodelled);
    }

    [Fact]
    public void ASkippedBodysOwnPowerToldIsWhatAListenerOfItsOwnChangesHears()
    {
        // The source's own command (its PowerTold) tells AfterPowerAmountChanged at the first hop: Anticipate hears its own, and any power's, never another's.
        static SimState Told(string powerTold)
        {
            var state = Board();
            state.You.Relics = RelicSet.Empty;
            state.You.Powers = PowerSet.Empty.With(PowerId.Anticipate, amount: 1);
            SimEngine.SkipHeard(state, new[] { "AfterPowerAmountChanged" }, Who.You, "a skipped decrement", powerTold, listenersOf: OwnChangeChain(PowerId.Anticipate, PowerId.FeelNoPain.Name));
            return state;
        }
        Assert.NotNull(Told(PowerId.Anticipate.Name).Unmodelled);
        Assert.NotNull(Told(SkipListening.AnyPower).Unmodelled);
        Assert.Null(Told(PowerId.Hibernate.Name).Unmodelled);
    }

    private static readonly ProjectedChoice[][] Jabs =
    {
        new[]
        {
            new ProjectedChoice(EnemyId: 0, new[]
            {
                (new ProjectedMove("JAB") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true }, 1.0),
            }),
        },
    };

    private static SimState Fight()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 60;
        return state;
    }

    [Fact]
    public void TheHandsDrawIsntACardEnteringTheFight()
    {
        // CardPileCmd.Add tells AfterCardEnteredCombat only where the card had no pile (`oldPile == null`: a card made for the fight), and the hand's draw
        // moves cards from the draw pile (decision #884), so Hex (HexPower.AfterCardEnteredCombat: afflicts its owner's card entering) doesn't hear it and
        // the audit's projection is known. A card made for the fight that a projection goes past still tells it.
        Assert.DoesNotContain("AfterCardEnteredCombat", SimModels.DrawTells);
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Hex, amount: 1);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        var made = Board();
        made.You.Powers = PowerSet.Empty.With(PowerId.Hex, amount: 1);
        SimEngine.SkipHeard(made, new[] { "AfterCardEnteredCombat" }, Who.You, "a card made for the fight", powerTold: null);
        Assert.Contains($"{PowerId.Hex.Name} hears AfterCardEnteredCombat", made.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void AListenerOfItsOwnersEventsDoesntHearTheOtherSide()
    {
        // Hellraiser tests card.Owner.Creature == base.Owner (HellraiserPower.AfterCardDrawnEarly: auto-plays a Strike drawn): on an enemy, your hand's draw isn't its owner's.
        var state = Fight();
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Hellraiser, amount: 2);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        state.Enemies[0].Powers = PowerSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.Hellraiser, amount: 2);
        Assert.NotNull(SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
    }

    private static string? AuditedUnknown(SimState state) => SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown;

    [Fact]
    public void RampartsBlockOnTheTurretsIsntYourJuggernauts()
    {
        // RampartPower.AfterSideTurnStart gives each Turret Operator block; JuggernautPower.AfterBlockGained acts only where `creature == base.Owner` (decision #911).
        var state = Fight();
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Rampart, amount: 25);
        state.You.Powers = PowerSet.Empty.With(PowerId.Juggernaut, amount: 5);
        Assert.Null(AuditedUnknown(state));
        // An enemy's own would hear it.
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Juggernaut, amount: 5);
        Assert.Contains($"{PowerId.Juggernaut.Name} hears AfterBlockGained", AuditedUnknown(state), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatATeammatesRelicMakesIsTheirsAlone()
    {
        // BlessedAntler.BeforeHandDraw makes Dazed into its owner's draw pile; Smokestack hits every enemy for a Status its own owner makes (decision #911).
        static SimState Antler(bool yours)
        {
            var state = Fight();
            state.TurnNumber = state.RoundNumber = 3;
            state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60 });
            state.Teammates[0].Relics = RelicSet.Empty.With(RelicId.BlessedAntler, 0);
            var holder = yours ? state.You : state.Teammates[0];
            holder.Powers = PowerSet.Empty.With(PowerId.Smokestack, amount: 5);
            return state;
        }
        Assert.Null(AuditedUnknown(Antler(yours: true)));
        Assert.Contains($"{PowerId.Smokestack.Name} hears AfterCardGeneratedForCombat", AuditedUnknown(Antler(yours: false)), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatAListenerSetsOffInTurnIsAboutItsOwnOwner()
    {
        // Your exhaust's block (Feel No Pain, on you) isn't your teammate's Juggernaut's; a teller that may act on anyone (SkipAbout.Anyone) is heard by both.
        static SimState Exhausted(SkipAbout inTurn)
        {
            var state = Board();
            state.You.Relics = RelicSet.Empty;
            state.You.Powers = PowerSet.Empty.With(PowerId.FeelNoPain, amount: 3);
            state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.Juggernaut, amount: 5) });
            SimEngine.SkipHeard(state, new[] { "AfterCardExhausted" }, Who.You, "a skipped exhaust", powerTold: null, about: SkipAbout.ItsOwner, listenersOf: hook => hook switch
            {
                "AfterCardExhausted" => new[] { new SkipListener(PowerId.FeelNoPain.Name, hook) { OwnersOnly = true, Tells = new[] { "AfterBlockGained" }, About = inTurn } },
                "AfterBlockGained" => new[] { new SkipListener(PowerId.Juggernaut.Name, hook) { OwnersOnly = true, Follows = true } },
                _ => Array.Empty<SkipListener>(),
            });
            return state;
        }
        Assert.Null(Exhausted(SkipAbout.ItsOwner).Unmodelled);
        Assert.Null(Exhausted(SkipAbout.ItsOwnerOrEnemies).Unmodelled);
        Assert.NotNull(Exhausted(SkipAbout.Anyone).Unmodelled);
    }

    /// <summary>Cacophony on you with <paramref name="cardsLeft"/> draws to its hit (its one copy's Cards), or none stored (a new one's 33).</summary>
    private static SimState WithCacophony(SimState state, int? cardsLeft, int copy = 1)
    {
        state.You.Powers = state.You.Powers.With(PowerId.Cacophony, state.You.Powers[PowerId.Cacophony] + 4);
        state.You.Fields = state.You.Fields.With($"{PowerId.Cacophony.Name}@{copy}", 4);
        if (cardsLeft is { } left) state.You.Fields = state.You.Fields.With($"{PowerId.Cacophony.Name}@{copy}.Var.Cards", left);
        return state;
    }

    private static ProjectedChoice[][] JabsFor(int turns) => Enumerable.Repeat(Jabs[0], turns).ToArray();

    [Fact]
    public void TheHandsDrawAProjectionLeavesOutIsHeard()
    {
        // Cacophony counts every card drawn and deals damage every 33rd (CacophonyPower.AfterCardDrawn): the hand's draw as your next turn starts tells it,
        // and with 6 draws to go its hit may come in it (a hand draws up to 10: CardPile.MaxCardsInHand).
        var state = WithCacophony(Fight(), cardsLeft: 6);
        var turns = Jabs;
        var audited = SimEngine.Project(state, turns, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.NotNull(audited.Unknown);
        Assert.Contains(PowerId.Cacophony.Name, audited.Unknown, StringComparison.Ordinal);
        var shown = SimEngine.Project(state, turns).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(shown.Unknown == null, shown.Unknown);
        Assert.Equal(new[] { 6 }, shown.Lands);
    }

    [Fact]
    public void CacophonyFarFromItsHitIsFollowedThroughTheHandsDraw()
    {
        // Its code lowers Cards by one a card drawn and deals damage only once it's at 0 (decision #874: ReadModel.CountdownOf): a hand draws at most 10, so
        // with 11 to go (or a new one's 33) the hand's draw can't reach its hit, and the audit's projection is known.
        foreach (int? left in new int?[] { 11, null })
        {
            var audited = SimEngine.Project(WithCacophony(Fight(), left), Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
            Assert.True(audited.Unknown == null, audited.Unknown);
            Assert.Equal(new[] { 6 }, audited.Lands);
        }
        // At 10 to go the hand's draw may be its hit.
        Assert.NotNull(SimEngine.Project(WithCacophony(Fight(), cardsLeft: 10), Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
    }

    [Fact]
    public void CacophonysCountIsLoweredByEachHandsDraw()
    {
        // 25 to go: each turn's hand draw may draw 10, so it's past the first (15 at the least) and the second (5), and the third may be its hit.
        var projection = SimEngine.Project(WithCacophony(Fight(), cardsLeft: 25), JabsFor(turns: 3), listenersOfSkipsUnknown: true);
        Assert.True(projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown == null);
        Assert.True(projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Unknown == null);
        Assert.Contains(PowerId.Cacophony.Name, projection.Of(turn: 2, enemyId: 0, move: "JAB")!.Unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void EachCopyOfCacophonyCountsOnItsOwn()
    {
        // Instanced (decision #196): each copy keeps its own Cards. One far from its hit and one near: the near one may hit.
        var state = WithCacophony(WithCacophony(Fight(), cardsLeft: 30), cardsLeft: 4, copy: 2);
        Assert.NotNull(SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
        state = WithCacophony(WithCacophony(Fight(), cardsLeft: 30), cardsLeft: 12, copy: 2);
        Assert.True(SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown == null);
    }

    [Fact]
    public void ADrawAListenerMakesInTurnIsntCounted()
    {
        // Iteration draws more as a Status is drawn (IterationPower.AfterCardDrawn: CardPileCmd.Draw, a draw of its own, not the hand's): how many draws
        // Cacophony hears then isn't bounded by the hand's draw, so even far from its hit the audit's projection stays unknown.
        var state = WithCacophony(Fight(), cardsLeft: null);
        state.You.Powers = state.You.Powers.With(PowerId.Iteration, amount: 2);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Contains(PowerId.Cacophony.Name, audited.Unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void ACountLoweredByADrawLeftOutIsTheLeastItCanBe()
    {
        // A draw of 3 a projection leaves out (a proc's, in a later turn) lowers 20 to 17 at the least; Cacophony's own code reading it then isn't known.
        var later = Board();
        later.You.Relics = RelicSet.Empty;
        later = WithCacophony(later, cardsLeft: 20);
        later.HandLeftOut = true;
        var drawn = Assert.Single(SimEngine.ProcCardEvent(later, CardEvent.Drawn, count: 3, Who.You));
        Assert.Null(drawn.Unmodelled);
        var key = $"{PowerId.Cacophony.Name}@1.Var.Cards";
        Assert.Equal(17, drawn.You.Fields[key]);
        Assert.Equal(3, drawn.You.Fields.DataOf(key));
        drawn.HandLeftOut = false;
        var counted = Assert.Single(SimModels.Get(PowerId.Cacophony.Name)!.AfterCardEvent(drawn, owner: Who.You, CardEvent.Drawn, player: Who.You));
        Assert.Contains("counted draws a projection leaves out", counted.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void AListenerOfOtherDrawsDoesntHearTheHandsDraw()
    {
        // Speedster deals its damage only for a draw that isn't the hand's (SpeedsterPower.AfterCardDrawn's !fromHandDraw, HookFact.HandDraw: decision #871),
        // so the hand's draw a projection leaves out as your next turn starts leaves it known.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Speedster, amount: 3);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        // Another draw a projection leaves out (a proc's, in a later turn: SimEngine.ProcCardEvent with the hand left out) is one it hears.
        var later = Board();
        later.You.Relics = RelicSet.Empty;
        later.You.Powers = PowerSet.Empty.With(PowerId.Speedster, amount: 3);
        later.HandLeftOut = true;
        var drawn = Assert.Single(SimEngine.ProcCardEvent(later, CardEvent.Drawn, count: 1, Who.You));
        Assert.Contains(PowerId.Speedster.Name, drawn.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void StarsForNextTurnStayGonePastForTheOwnersCall()
    {
        // StarNextTurnPower.AfterEnergyReset reads (PlayerCmd.GainStars for the hook's player its code tested is its owner), but stays gone past (decision #870):
        // followed, Black Hole's damage would be HP a projection doesn't follow, which can add a ? to the Intent Forecast. So the audit's projection is still
        // unknown with Black Hole on the board, and the forecast's own goes past it.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.StarNextTurn, amount: 2).With(PowerId.BlackHole, amount: 3);
        var audited = Assert.Single(SimModels.Get(PowerId.StarNextTurn.Name)!.AfterEnergyReset(state, owner: Who.You, player: Who.You));
        Assert.Contains(PowerId.BlackHole.Name, audited.Unmodelled, StringComparison.Ordinal);
        var shown = Board(audit: false);
        shown.You.Relics = RelicSet.Empty;
        shown.You.Powers = state.You.Powers;
        Assert.False(Assert.Single(SimModels.Get(PowerId.StarNextTurn.Name)!.AfterEnergyReset(shown, owner: Who.You, player: Who.You)).Fired.Has(PowerId.BlackHole.Name));
    }

    [Fact]
    public void EnnuisSadnessCountIsKeptWhileItsBodyIsHeld()
    {
        // Ennui.OnPlay: PowerCmd.Apply<EnnuiPower>, then its IncrementSadnessAmount(): DynamicVars.Cards.BaseValue++, the Sadnesses its BeforeHandDraw makes.
        // That body stays gone past for the owner's call (decision #870), but its model keeps Cards as its state (decision #876): from its canonical 0, one
        // more each play, and the play's outcome is known as before.
        var ennui = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Ennui.Name));
        var held = Assert.IsType<UnknownStep>(Assert.Single(ennui.Spec.Of(HookName.BeforeHandDraw)!.Steps));
        Assert.True(held.ForecastIgnores);
        Assert.Contains("held:", held.Why, StringComparison.Ordinal);
        var field = HookField.VarPrefix + "Cards";
        Assert.Equal(0m, ennui.Spec.Values().OfType<HookField>().First(value => value.Field == field).Canonical);
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new List<int> { 4 } } } };
        var apply = new ApplyPowerAction(PowerId.Ennui, Amount: 1) { To = ApplyPowerAction.Where.You };
        var increment = new SetAppliedPowerVarAction(PowerId.Ennui, Var: "Cards", Value: 1) { Adds = true };
        var once = ScriptBuilder.After(state, ScriptBuilder.Play(ScriptBuilder.Card(CardId.Ennui.Name, SimCardType.Power), target: Who.None, plays: 1, apply, increment)).Single();
        Assert.Equal(1, SimEngine.FieldsOf(once, Who.You)[ennui.FieldKey(field)]);
        var twice = ScriptBuilder.After(once, ScriptBuilder.Play(ScriptBuilder.Card(CardId.Ennui.Name, SimCardType.Power), target: Who.None, plays: 1, apply, increment)).Single();
        Assert.Equal(2, SimEngine.FieldsOf(twice, Who.You)[ennui.FieldKey(field)]);
        Assert.Equal(2, twice.You.Powers[PowerId.Ennui]);
        Assert.Null(twice.Unmodelled);
    }

    /// <summary>
    /// You with <paramref name="relic"/> (Tormentous Collar, Booming Conch) in a fight whose room is (<paramref name="elite"/>) an elite's or not: its two
    /// tests of the run's room (there; its RoomType isn't Elite) decided as the adapter decides them (decision #877), on the fight's first turn (the turn number 1: a simulation's board starts on it at the earliest).
    /// </summary>
    private static SimState WithRoomRelic(SimState state, RelicId relic, bool elite)
    {
        state.TurnNumber = 1;
        var read = Assert.IsType<ReadModel>(SimModels.Get(relic.Name));
        state.You.Relics = state.You.Relics.With(relic, 0);
        var boardTests = read.OwnFields.Where(field => field.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(2, boardTests.Count);
        foreach (var (field, key) in boardTests) state.You.Fields = state.You.Fields.With(key, field.EndsWith("!= Elite", StringComparison.Ordinal) == elite ? 0 : 1);
        return state;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TormentousCollarsWeakIsTheFightsFirstTurnsOnly(bool elite)
    {
        // TormentousCollar.BeforeSideTurnStart: Weak 2 on every hittable enemy where the run's room is an elite's, its owner takes part and its turn number is
        // 1 at most. The room is the fight's for the whole fight (decision #877: a board test), and a projection's next turn is the second at the earliest, so
        // it's followed there and does nothing: the forecast's projection and the audit's are known, the Jab landing its 6 on turn 2.
        foreach (var audit in new[] { false, true })
        {
            var projected = SimEngine.Project(WithRoomRelic(Fight(), RelicId.TormentousCollar, elite), Jabs, listenersOfSkipsUnknown: audit).Of(turn: 0, enemyId: 0, move: "JAB")!;
            Assert.True(projected.Unknown == null, projected.Unknown);
            Assert.Equal(new[] { 6 }, projected.Lands);
        }
        // As the fight's first turn starts (its turn number 1, before any board a simulation starts from), its Weak goes on in an elite fight only.
        var first = WithRoomRelic(Fight(), RelicId.TormentousCollar, elite);
        var started = Assert.Single(SimModels.Get(RelicId.TormentousCollar.Name)!.BeforeSideTurnStart(first, owner: Who.You));
        Assert.Equal(elite ? 2 : 0, started.Enemies[0].Powers[PowerId.Weak]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BoomingConchsEnergyIsTheFightsFirstTurnsOnly(bool elite)
    {
        // BoomingConch.AfterSideTurnStart: 1 energy where its owner takes part, its turn number is 1 at most and the fight's room (combatState.RunState.CurrentRoom,
        // its owner's run's: decision #877) is an elite's. Followed in a projection's next turn, the second at the earliest: no energy, the forecast known.
        foreach (var audit in new[] { false, true })
        {
            var projected = SimEngine.Project(WithRoomRelic(Fight(), RelicId.BoomingConch, elite), Jabs, listenersOfSkipsUnknown: audit).Of(turn: 0, enemyId: 0, move: "JAB")!;
            Assert.True(projected.Unknown == null, projected.Unknown);
            Assert.Equal(new[] { 6 }, projected.Lands);
        }
        var first = WithRoomRelic(Fight(), RelicId.BoomingConch, elite);
        first.You.Energy = 3;
        var started = Assert.Single(SimModels.Get(RelicId.BoomingConch.Name)!.AfterSideTurnStart(first, owner: Who.You));
        Assert.Equal(elite ? 4 : 3, started.You.Energy);
    }

    [Fact]
    public void ShivsMadeAsTheTurnStartsGiveArsenalsStrength()
    {
        // InfiniteBladesPower.BeforeHandDraw: Shiv.CreateInHand(owner, Amount) makes Amount Shivs into its owner's hand, each told to
        // AfterCardGeneratedForCombat with its owner as creator, where ArsenalPower gives its amount of Strength (decision #870): followed, known.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.InfiniteBlades, amount: 2).With(PowerId.Arsenal, amount: 1);
        var after = Assert.Single(SimModels.Get(PowerId.InfiniteBlades.Name)!.BeforeHandDraw(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void EnergyForNextTurnIsGivenAsTheTurnStarts()
    {
        // EnergyNextTurnPower.AfterEnergyReset: player == base.Owner.Player → PlayerCmd.GainEnergy(Amount, player), then it's removed (decision #870): read now,
        // and nothing on the board answers the energy with what a projection follows.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.EnergyNextTurn, amount: 2);
        var after = Assert.Single(SimModels.Get(PowerId.EnergyNextTurn.Name)!.AfterEnergyReset(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
        Assert.False(after.You.Powers.Has(PowerId.EnergyNextTurn));
    }
}
