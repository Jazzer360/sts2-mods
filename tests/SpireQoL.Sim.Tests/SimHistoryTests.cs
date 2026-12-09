using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The history ledger (decision #191): the counts of the game's log of the fight the board's cards, relics and powers ask about, seeded once
/// in the start state and counted forward by the simulator's own events as the chain unfolds; this turn's counts start over where the
/// players' turn ends.
/// </summary>
public class SimHistoryTests
{
    /// <summary>Forgotten Ritual's and Evil Eye's question (WasCardExhaustedThisTurn): a card its owner exhausted this turn.</summary>
    private static readonly HistoryQuery ExhaustedThisTurn = new(HistoryKind.CardExhausted, HistoryScope.ThisTurn, HistoryWhose.Owner);

    /// <summary>Midnight's: every card exhausted this fight, anyone's.</summary>
    private static readonly HistoryQuery ExhaustedThisFight = new(HistoryKind.CardExhausted, HistoryScope.ThisFight, HistoryWhose.Anyone);

    /// <summary>Spite's (LostHpThisTurn): damage its owner took this turn that got through (Result.UnblockedDamage &gt; 0).</summary>
    private static readonly HistoryQuery LostHpThisTurn = new(HistoryKind.DamageReceived, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.Unblocked };

    private static SimState Board(int enemyHp = 50, params HistoryQuery[] queries)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = enemyHp } }, History = queries };
        state.You.HandCount = 4;
        return state;
    }

    private static AttackAction Hit(int damage, int hits = 1) =>
        new(hits, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [0] = damage }, Fixed = true });

    private static SimPlay Card(string name, params SimAction[] body)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 0, HandDelta = 0 };
        play.Body.AddRange(body);
        return play;
    }

    private static SimScript Chain(params SimPlay[] plays)
    {
        var script = new SimScript { Name = string.Join(" then ", plays.Select(play => play.Name)) };
        foreach (var play in plays) script.Actions.AddRange(SimScript.Of(play).Actions);
        return script;
    }

    private static CountCondition Logged(HistoryQuery query, SimCompare compare = SimCompare.Greater, int than = 0) =>
        new(SimCounted.History, compare, than) { Query = query };

    private static SimPlay ForgottenRitual() =>
        Card("ForgottenRitual", new WhenAction(Logged(ExhaustedThisTurn), new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 3) }));

    private static SimPlay Exhausting() => Card("BurningPact", new CardEventAction(CardEvent.Exhausted, Count: 1) { Indirect = true });

    [Fact]
    public void AnExhaustEarlierInTheChainMakesForgottenRitualsEnergy()
    {
        // Nothing exhausted yet this turn: no energy. A card exhausted by an earlier play of the chain: the ledger counted it, so 3.
        Assert.Equal(0, Assert.Single(SimEngine.Run(Board(queries: ExhaustedThisTurn), ForgottenRitual()).Branches).You.Energy);
        Assert.Equal(3, Assert.Single(SimEngine.Run(Board(queries: ExhaustedThisTurn), Chain(Exhausting(), ForgottenRitual())).Branches).You.Energy);
        // One the game's log already has (seeded from the start state): 3 without an exhaust in the chain.
        var seeded = Board(queries: ExhaustedThisTurn);
        seeded.You.Turn = seeded.You.Turn.With(ExhaustedThisTurn.Key, amount: 1);
        Assert.Equal(3, Assert.Single(SimEngine.Run(seeded, ForgottenRitual()).Branches).You.Energy);
    }

    [Fact]
    public void ATeammatesExhaustIsntYours()
    {
        // Whose: the entry's actor is the owner (e.Actor == base.Owner.Creature). A teammate's exhaust counts in their ledger, not yours.
        var state = Board(queries: ExhaustedThisTurn);
        state.Teammates.Add(new SimPlayer { HandCount = 3 });
        var teammatesExhaust = Card("TheirPact", new CardEventAction(CardEvent.Exhausted, Count: 1) { Indirect = true, Player = Who.Teammate(0) });
        SimEngine.RunScriptTo(state, Chain(teammatesExhaust, ForgottenRitual()), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(0, branch.You.Energy);
        Assert.Equal(1, branch.Teammates[0].Turn[ExhaustedThisTurn.Key]);
    }

    [Fact]
    public void HpLostEarlierInTheTurnMakesSpiteHitMore()
    {
        // Spite: two hits when you lost HP this turn, else one (its hit count's ways, each on the ledger's count).
        SimPlay Spite() => Card("Spite",
            new WhenAction(Logged(LostHpThisTurn), new SimAction[] { Hit(damage: 5, hits: 2) }),
            new WhenAction(new NotCondition(Logged(LostHpThisTurn)), new SimAction[] { Hit(damage: 5) }));
        Assert.Equal(45, Assert.Single(SimEngine.Run(Board(queries: LostHpThisTurn), Spite()).Branches).Enemies[0].Hp);
        // Offering's HP cost first: the ledger counts the HP lost, and Spite hits twice.
        var offering = Card("Offering", new LoseHpAction(Amount: 6));
        var branch = Assert.Single(SimEngine.Run(Board(queries: LostHpThisTurn), Chain(offering, Spite())).Branches);
        Assert.Equal(40, branch.Enemies[0].Hp);
    }

    [Fact]
    public void DamageYourBlockStoppedIsntHpLost()
    {
        // The entry is logged either way, but its UnblockedDamage is 0 when your block took it all: Spite's test doesn't count it. Damage
        // through the block does.
        var anyDamage = new HistoryQuery(HistoryKind.DamageReceived, HistoryScope.ThisTurn, HistoryWhose.Owner);
        var state = Board(queries: new[] { LostHpThisTurn, anyDamage });
        state.You.Block = 10;
        var blocked = Card("Galvanized", new HitYouAction("Galvanic", Amount: 4));
        SimEngine.RunScriptTo(state, SimScript.Of(blocked), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(0, branch.You.Turn[LostHpThisTurn.Key]);
        Assert.Equal(1, branch.You.Turn[anyDamage.Key]);
        var through = Card("Galvanized", new HitYouAction("Galvanic", Amount: 14));
        SimEngine.RunScriptTo(state, SimScript.Of(through), out after, out _);
        Assert.Equal(1, Assert.Single(after).You.Turn[LostHpThisTurn.Key]);
    }

    [Fact]
    public void TheEnemiesTurnStartsTheTurnsCountsOverAndKeepsTheFights()
    {
        // At the end of the simulated turn the players' turn is over: "this turn" is the enemies' now (HappenedThisTurn), so this turn's
        // counts (the ledger's and the plays') start over; the fight's keep what the turn added.
        var state = Board(queries: new[] { ExhaustedThisTurn, ExhaustedThisFight });
        state.You.Turn = state.You.Turn.With(ExhaustedThisTurn.Key, amount: 2).With(SimKeys.Plays(PlayStage.Finished), amount: 3);
        state.You.Fight = state.You.Fight.With(ExhaustedThisFight.Key, amount: 5);
        var outcome = SimEngine.Run(state, Exhausting());
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(0, branch.You.Turn[ExhaustedThisTurn.Key]);
        Assert.Equal(0, branch.You.Turn[SimKeys.Plays(PlayStage.Finished)]);
        Assert.Equal(6, branch.You.Fight[ExhaustedThisFight.Key]);
    }

    [Fact]
    public void AnyonesQueryCountsEveryPlayersEvent()
    {
        // Midnight: CardExhaustedEntry.Count(), no filter: a teammate's exhaust counts in every player's ledger.
        var state = Board(queries: ExhaustedThisFight);
        state.Teammates.Add(new SimPlayer { HandCount = 3 });
        var teammatesExhaust = Card("TheirPact", new CardEventAction(CardEvent.Exhausted, Count: 2) { Indirect = true, Player = Who.Teammate(0) });
        var branch = Assert.Single(SimEngine.Run(state, teammatesExhaust).Branches);
        Assert.Equal(2, branch.You.Fight[ExhaustedThisFight.Key]);
        Assert.Equal(2, branch.Teammates[0].Fight[ExhaustedThisFight.Key]);
    }

    [Fact]
    public void APlaysDetailIsTestedAsTheGameLogsIt()
    {
        // Echo Form's question: plays its owner started this turn that are the first of their series (not a replay's later plays). Feral's:
        // Attacks started for no energy. A replayed 0-cost Attack: two plays, one first in its series, both for no energy.
        var firstInSeries = new HistoryQuery(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.FirstInSeries };
        var freeAttacks = new HistoryQuery(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.ZeroEnergy, CardType = SimCardType.Attack };
        var state = Board(queries: new[] { firstInSeries, freeAttacks });
        var play = Card("Strike", Hit(damage: 1));
        play.Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 0 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 2, AutoPlay: false);
        // The ledger as the play leaves it, before the enemies' turn: the script alone.
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(1, branch.You.Turn[firstInSeries.Key]);
        Assert.Equal(2, branch.You.Turn[freeAttacks.Key]);
        Assert.Equal(2, branch.You.Turn[SimKeys.Plays(PlayStage.Started, SimCardType.Attack)]);
    }

    [Fact]
    public void OstysAttacksAreHis()
    {
        // Rattle's and Flatten's question: attacks Osty made this turn (CreatureAttackedEntry, e.Actor == Owner.Osty). Yours aren't his.
        var ostysAttacks = new HistoryQuery(HistoryKind.CreatureAttacked, HistoryScope.ThisTurn, HistoryWhose.OwnersOsty);
        var yourAttacks = new HistoryQuery(HistoryKind.CreatureAttacked, HistoryScope.ThisTurn, HistoryWhose.Owner);
        var state = Board(queries: new[] { ostysAttacks, yourAttacks });
        state.You.WithOsty(hp: 10);
        var ostyHits = Card("Poke", Hit(damage: 3) with { ByOsty = true }, Hit(damage: 2));
        SimEngine.RunScriptTo(state, SimScript.Of(ostyHits), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(1, branch.You.Turn[ostysAttacks.Key]);
        Assert.Equal(1, branch.You.Turn[yourAttacks.Key]);
    }

    [Fact]
    public void RattleHitsOnceMoreForEachAttackOstyMadeThisTurn()
    {
        // Rattle: Osty attacks with WithHitCount(CalculatedHits on its target): 1 + the attacks Osty made this turn (the log's
        // CreatureAttackedEntry, e.Actor == Owner.Osty). Replayed, its second play counts the first's attack: two hits.
        var ostysAttacks = new HistoryQuery(HistoryKind.CreatureAttacked, HistoryScope.ThisTurn, HistoryWhose.OwnersOsty);
        var state = Board(queries: new[] { ostysAttacks });
        state.You.WithOsty(hp: 10);
        var rattle = Card("Rattle", Hit(damage: 3, hits: 1) with { ByOsty = true, HitsLogged = new LoggedAmount(ostysAttacks, Per: 1, AtStart: 0) });
        rattle.Plays = 2;
        rattle.Card = new SimCardPlay(new SimCard("Rattle", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 2, AutoPlay: false);
        SimEngine.RunScriptTo(state, SimScript.Of(rattle), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(2, branch.You.Turn[ostysAttacks.Key]);
        Assert.Equal(50 - 3 * (1 + 2), branch.Enemies[0].Hp);
    }

    [Fact]
    public void VoltaicChannelsALightningForEachLightningChanneledThisFight()
    {
        // Voltaic.OnPlay: lightningChanneledCount = CalculatedChannels (the Lightning its owner channeled this fight), stored once, then a
        // channel each round. One on the board; replayed, its second play counts the first one's too: two more, three in all.
        var lightning = new HistoryQuery(HistoryKind.OrbChanneled, HistoryScope.ThisFight, HistoryWhose.Owner) { Orb = OrbKind.Lightning };
        var state = Board(queries: new[] { lightning });
        state.You.OrbCapacity = 5;
        var voltaic = Card("Voltaic", new OrbAction(OrbAction.Op.Channel) { Orb = OrbKind.Lightning, Times = 1, TimesLogged = new LoggedAmount(lightning, Per: 1, AtStart: 0) });
        voltaic.Plays = 2;
        voltaic.Card = new SimCardPlay(new SimCard("Voltaic", SimCardType.Skill), Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 2, AutoPlay: false);
        SimEngine.RunScriptTo(state, SimScript.Of(voltaic), out var after, out _);
        Assert.Equal(3, Assert.Single(after).You.Orbs.Count(orb => orb.Kind == OrbKind.Lightning));
    }

    [Fact]
    public void ACountWhoseEventsCardWasntReadIsntKnown()
    {
        // Iteration's question: Status cards drawn this turn. A draw with no draw pile read can't say what it drew: the count isn't known,
        // and a condition on it makes the play unknown (never a guess).
        var statusDrawn = new HistoryQuery(HistoryKind.CardDrawn, HistoryScope.ThisTurn, HistoryWhose.Owner) { CardType = SimCardType.Status };
        var state = Board(queries: statusDrawn);
        var draws = Card("Draws", new CardEventAction(CardEvent.Drawn, Count: 1) { Indirect = true },
            new WhenAction(Logged(statusDrawn), new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 1) }));
        SimEngine.RunScriptTo(state, SimScript.Of(draws), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Null(SimEngine.HistoryCount(branch, Who.You, statusDrawn));
        Assert.Equal(SimEngine.HistoryUnknown, branch.Unmodelled);
    }

    [Fact]
    public void AQuestionTheStartStateDidntSeedIsUnknownNeverZero()
    {
        // Forgotten Ritual's condition on a board whose start state has no seed for it: the play is unknown, its energy not decided either way.
        SimEngine.RunScriptTo(Board(), SimScript.Of(ForgottenRitual()), out var after, out _);
        Assert.Equal(SimEngine.HistoryUnknown, Assert.Single(after).Unmodelled);
    }

    [Fact]
    public void ArrowsAreCountedAsShotsSpendThem()
    {
        // Arrow Stab's test (ArrowCmd.PlayerHasAnyArrows): the arrows you have as the step runs.
        var anyArrows = new CountCondition(SimCounted.ArrowsAvailable, SimCompare.Greater, Than: 0);
        var stab = Card("ArrowStab", new WhenAction(anyArrows, new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 1) }));
        var armed = Board();
        armed.You.Arrows = 1;
        Assert.Equal(1, Assert.Single(SimEngine.Run(armed, stab).Branches).You.Energy);
        Assert.Equal(0, Assert.Single(SimEngine.Run(Board(), stab).Branches).You.Energy);
    }

    [Fact]
    public void ACalculatedValueOnTheLogFollowsTheChain()
    {
        // Finisher: a hit per Attack finished this turn (CalculatedHits). None on the board; replayed, its second play finds the first one
        // finished: one hit.
        var attacksFinished = new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.ThisTurn, HistoryWhose.Owner) { CardType = SimCardType.Attack };
        var finisher = Card("Finisher", Hit(damage: 6, hits: 0) with { HitsLogged = new LoggedAmount(attacksFinished, Per: 1, AtStart: 0) });
        finisher.Plays = 2;
        finisher.Card = new SimCardPlay(new SimCard("Finisher", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 2, AutoPlay: false);
        Assert.Equal(44, Assert.Single(SimEngine.Run(Board(), finisher).Branches).Enemies[0].Hp);
        // Murder: 1 damage, one more for each card drawn this fight (CalculatedDamage): a draw earlier in the play adds one.
        var drawn = new HistoryQuery(HistoryKind.CardDrawn, HistoryScope.ThisFight, HistoryWhose.Owner);
        var murderHit = new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move)
            { BaseOn = new Dictionary<int, decimal> { [0] = 1 }, Fixed = true, Logged = new LoggedAmount(drawn, Per: 1, AtStart: 0) });
        var murder = Card("Murder", new CardEventAction(CardEvent.Drawn, Count: 2) { Indirect = true }, murderHit);
        Assert.Equal(47, Assert.Single(SimEngine.Run(Board(queries: drawn), murder).Branches).Enemies[0].Hp);
    }

    [Fact]
    public void RhythmStrikeHitsOnceMoreForEachMelodyPlayedBeforeItThisTurn()
    {
        // Rhythm Strike and Melodic Shot (beta): CalculatedHits 1 + MelodyCmd.MelodiesThisTurn(owner), read through as one Any of the turn's plays
        // started per melody tag (decision #671): whether a Wah, a Cho and a Ki card were played this turn, 1 each, however many times. A Wah card
        // played twice and a Ki card before it in the chain: 1 + 2 hits, where the board's none gave 1.
        HistoryQuery Started(SimCardTag tag) => new(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { CardTag = tag };
        var melodies = new LoggedAmount(Started(SimCardTag.Wah), Per: 1, AtStart: 0)
        {
            Any = true, Also = new[] { new LoggedTerm(Started(SimCardTag.Cho), Any: true), new LoggedTerm(Started(SimCardTag.Ki), Any: true) },
        };
        SimPlay Melody(string name, SimCardTag tag)
        {
            var play = Card(name);
            play.Card = new SimCardPlay(new SimCard(name, SimCardType.Skill) { Tags = { tag } }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
            return play;
        }
        SimPlay Rhythm()
        {
            var play = Card("RhythmStrike", Hit(damage: 4, hits: 1) with { HitsLogged = melodies });
            play.Card = new SimCardPlay(new SimCard("RhythmStrike", SimCardType.Attack) { Tags = { SimCardTag.Strike } }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
            return play;
        }
        SimEngine.RunScriptTo(Board(), Chain(Melody("Wah1", SimCardTag.Wah), Melody("Wah2", SimCardTag.Wah), Melody("Ki", SimCardTag.Ki), Rhythm()), out var after, out _);
        Assert.Equal(50 - 4 * 3, Assert.Single(after).Enemies[0].Hp);
        SimEngine.RunScriptTo(Board(), SimScript.Of(Rhythm()), out var alone, out _);
        Assert.Equal(50 - 4, Assert.Single(alone).Enemies[0].Hp);
        // A Wah card played before the board counts on it (AtStart 1): a second Wah in the chain adds nothing.
        var seeded = Board();
        seeded.You.Turn = seeded.You.Turn.With(Started(SimCardTag.Wah).Key, amount: 1);
        var onTheBoard = Card("RhythmStrike", Hit(damage: 4, hits: 2) with { HitsLogged = melodies with { AtStart = 1 } });
        onTheBoard.Card = Rhythm().Card;
        SimEngine.RunScriptTo(seeded, Chain(Melody("Wah", SimCardTag.Wah), onTheBoard), out var seededAfter, out _);
        Assert.Equal(50 - 4 * 2, Assert.Single(seededAfter).Enemies[0].Hp);
    }

    [Fact]
    public void RadiateHitsOnceForEachStarGainedBeforeItThisTurn()
    {
        // Radiate: CalculatedHits 0 + the stars its owner gained this turn (Sum of StarsModifiedEntry.Amount where e.Amount > 0: decision #673), the
        // ledger summing each gain's amount. A gain of 2, a card spending 1 star (a change below 0: not counted) and a gain of 1 before it: 3 hits,
        // where the board's none gave none. A gain whose amount isn't read leaves the count unknown: the board's number.
        var starsGained = new HistoryQuery(HistoryKind.StarsModified, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.AmountAboveZero, SumsAmount = true };
        SimPlay Radiate() => Card("Radiate", Hit(damage: 3, hits: 0) with { HitsLogged = new LoggedAmount(starsGained, Per: 1, AtStart: 0) });
        SimPlay Gain(string name, int? stars) => Card(name, new CardEventAction(CardEvent.StarsGained, Count: 1) { Amount = stars });
        var spend = Card("Spend", new CardEventAction(CardEvent.StarsSpent, Count: 1) { FirstPlayOnly = true });
        spend.Card = new SimCardPlay(new SimCard("Spend", SimCardType.Skill) { Stars = 1 }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        SimEngine.RunScriptTo(Board(queries: starsGained), Chain(Gain("Gain2", stars: 2), spend, Gain("Gain1", stars: 1), Radiate()), out var after, out _);
        var branch = Assert.Single(after);
        Assert.Equal(3, branch.You.Turn[starsGained.Key]);
        Assert.Equal(50 - 3 * 3, branch.Enemies[0].Hp);
        SimEngine.RunScriptTo(Board(queries: starsGained), Chain(Gain("Gain2", stars: 2), Gain("Unread", stars: null), Radiate()), out var unread, out _);
        Assert.Null(SimEngine.HistoryCount(Assert.Single(unread), Who.You, starsGained));
        Assert.Equal(50, Assert.Single(unread).Enemies[0].Hp);
        // That fallback is noted for the audits to count (decision #675), nothing shown: no ? on the branch. A count it followed notes nothing.
        Assert.Equal(SimEngine.BoardCountStarsUnread, Assert.Single(unread).BoardCountUsed);
        Assert.Null(Assert.Single(unread).Unmodelled);
        Assert.Null(branch.BoardCountUsed);
    }

    [Fact]
    public void ALoggedCountAfterACardMadeWhoseClassIsntReadNotesTheBoardsNumber()
    {
        // Anguish's damage: the Sadness cards its owner made this fight (CardGeneratedEntry, card is Sadness: a logged amount). A card made whose class isn't
        // read (a roll, a pick, a copy) may be one: the count is unknown and the damage the board's, noted for the audits (decision #675); one whose class is
        // read and isn't Sadness isn't counted, and notes nothing. A question the start state has no seed for notes that.
        var sadnessMade = new HistoryQuery(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { Card = new CardId("Sadness") };
        var anguish = Card("Anguish", new AttackAction(1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [0] = 5 }, Fixed = true,
            Logged = new LoggedAmount(sadnessMade, Per: 3, AtStart: 0) }));
        SimPlay Making(SimCard? made) => Card("Making", new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, Card = made });
        SimState Run(SimState board, params SimPlay[] plays)
        {
            SimEngine.RunScriptTo(board, Chain(plays), out var after, out _);
            return Assert.Single(after);
        }
        var unread = Run(Board(queries: sadnessMade), Making(made: null), anguish);
        Assert.Equal(SimEngine.BoardCountMadeCardUnread, unread.BoardCountUsed);
        Assert.Equal(45, unread.Enemies[0].Hp);
        var read = Run(Board(queries: sadnessMade), Making(new SimCard("Strike", SimCardType.Attack)), anguish);
        Assert.Null(read.BoardCountUsed);
        Assert.Equal(45, read.Enemies[0].Hp);
        var sadness = Run(Board(queries: sadnessMade), Making(new SimCard("Sadness", SimCardType.Status)), anguish);
        Assert.Null(sadness.BoardCountUsed);
        Assert.Equal(42, sadness.Enemies[0].Hp);
        Assert.Equal(SimEngine.BoardCountNotSeeded, Run(Board(), anguish).BoardCountUsed);
    }

    [Fact]
    public void AMadeCardsPoolSettlesWhatEveryCardOfItAnswersTheSameWay()
    {
        // A card made whose class its code doesn't name (a roll, a pick among rolled cards: decision #682) carries the pool it's drawn from. Anguish's
        // count of the Sadness made: after a card of a pool with no Sadness (a colorless pool), none more and nothing noted; of a pool holding a Sadness
        // and other cards, unknown as before (the board's number, noted); of a pool that's only Sadness, one more.
        var sadnessMade = new HistoryQuery(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { Card = new CardId("Sadness") };
        var attacksMade = new HistoryQuery(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { CardType = SimCardType.Attack };
        var anguish = Card("Anguish", new AttackAction(1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [0] = 5 }, Fixed = true,
            Logged = new LoggedAmount(sadnessMade, Per: 3, AtStart: 0) }));
        var colorless = new SimCardPool(new[] { new SimPoolCard("Finesse", SimCardType.Skill, Array.Empty<SimCardTag>()), new SimPoolCard("Panache", SimCardType.Power, Array.Empty<SimCardTag>()) });
        var attacks = new SimCardPool(new[] { new SimPoolCard("Bash", SimCardType.Attack, new[] { SimCardTag.Strike }), new SimPoolCard("Clash", SimCardType.Attack, Array.Empty<SimCardTag>()) });
        var withSadness = new SimCardPool(new[] { new SimPoolCard("Sadness", SimCardType.Status, Array.Empty<SimCardTag>()), new SimPoolCard("Dazed", SimCardType.Status, Array.Empty<SimCardTag>()) });
        var onlySadness = new SimCardPool(new[] { new SimPoolCard("Sadness", SimCardType.Status, Array.Empty<SimCardTag>()) });
        SimPlay Making(SimCardPool pool, bool youMaySkip = false) =>
            Card("Making", new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, Pool = pool, YouMaySkip = youMaySkip });
        SimState Run(SimState board, params SimPlay[] plays)
        {
            SimEngine.RunScriptTo(board, Chain(plays), out var after, out _);
            return Assert.Single(after);
        }
        var none = Run(Board(queries: sadnessMade), Making(colorless), anguish);
        Assert.Null(none.BoardCountUsed);
        Assert.Equal(45, none.Enemies[0].Hp);
        // A pick you may skip (Discovery's, Quasar's) settles it the same way, and isn't taken for one a listener acted on.
        var picked = Run(Board(queries: sadnessMade), Making(colorless, youMaySkip: true), anguish);
        Assert.Null(picked.BoardCountUsed);
        Assert.Null(picked.Unmodelled);
        Assert.Equal(45, picked.Enemies[0].Hp);
        var mixed = Run(Board(queries: sadnessMade), Making(withSadness), anguish);
        Assert.Equal(SimEngine.BoardCountMadeCardUnread, mixed.BoardCountUsed);
        Assert.Equal(45, mixed.Enemies[0].Hp);
        var sadness = Run(Board(queries: sadnessMade), Making(onlySadness), anguish);
        Assert.Null(sadness.BoardCountUsed);
        Assert.Equal(42, sadness.Enemies[0].Hp);
        // A question by type: every card of an Attack pool is an Attack (one counted); a pool of Skills and Powers has none; a mixed one is unknown.
        Assert.Equal(1, SimEngine.HistoryCount(Run(Board(queries: attacksMade), Making(attacks)), Who.You, attacksMade));
        Assert.Equal(0, SimEngine.HistoryCount(Run(Board(queries: attacksMade), Making(colorless)), Who.You, attacksMade));
        var mixedTypes = new SimCardPool(colorless.Cards.Concat(attacks.Cards).ToList());
        Assert.Null(SimEngine.HistoryCount(Run(Board(queries: attacksMade), Making(mixedTypes)), Who.You, attacksMade));
    }

    [Fact]
    public void HelixDrillHitsOnceForEachEnergySpentBeforeItThisTurn()
    {
        // Helix Drill: CalculatedHits 0 + the energy its owner spent this turn (Sum of EnergySpentEntry.Amount: decision #674), less its own play's while it's
        // in progress (beta: that play's Resources.EnergySpent; main: its cost while it's in the play pile). The simulation spends energy one event at a time,
        // each adding 1. A card spending 2 energy, then one spending 1, before it: 3 hits where the board's 0 gave none.
        var energySpent = new HistoryQuery(HistoryKind.EnergySpent, HistoryScope.ThisTurn, HistoryWhose.Owner) { SumsAmount = true };
        SimPlay Spending(string name, int energy)
        {
            var play = Card(name);
            play.Card = new SimCardPlay(new SimCard(name, SimCardType.Skill) { Energy = energy }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
            play.Before.Add(new CardEventAction(CardEvent.EnergySpent, energy));
            return play;
        }
        SimPlay HelixDrill(int cost, OwnPlayEnergy less, bool autoPlay = false)
        {
            var play = Card("HelixDrill", Hit(damage: 3, hits: 0) with { HitsLogged = new LoggedAmount(energySpent, Per: 1, AtStart: 0) { LessOwnPlay = less } });
            play.Card = new SimCardPlay(new SimCard("HelixDrill", SimCardType.Attack) { Energy = cost }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: autoPlay);
            if (cost > 0 && !autoPlay) play.Before.Add(new CardEventAction(CardEvent.EnergySpent, cost));
            return play;
        }
        int HpAfter(params SimPlay[] plays)
        {
            var board = Board(queries: energySpent);
            board.You.Energy = 10;
            SimEngine.RunScriptTo(board, Chain(plays), out var after, out _);
            return Assert.Single(after).Enemies[0].Hp;
        }
        Assert.Equal(50 - 3 * 3, HpAfter(Spending("Two", energy: 2), Spending("One", energy: 1), HelixDrill(cost: 0, OwnPlayEnergy.Spent)));
        // Its cost raised to 1: the energy it spent itself is left out on either branch's reading (3 + 1 spent, 3 hits).
        Assert.Equal(50 - 3 * 3, HpAfter(Spending("Two", energy: 2), Spending("One", energy: 1), HelixDrill(cost: 1, OwnPlayEnergy.Spent)));
        Assert.Equal(50 - 3 * 3, HpAfter(Spending("Two", energy: 2), Spending("One", energy: 1), HelixDrill(cost: 1, OwnPlayEnergy.Cost)));
        // Auto-played at cost 1 (no energy spent): beta's leaves nothing out (3 hits); main's takes its cost off all the same (2 hits).
        Assert.Equal(50 - 3 * 3, HpAfter(Spending("Two", energy: 2), Spending("One", energy: 1), HelixDrill(cost: 1, OwnPlayEnergy.Spent, autoPlay: true)));
        Assert.Equal(50 - 2 * 3, HpAfter(Spending("Two", energy: 2), Spending("One", energy: 1), HelixDrill(cost: 1, OwnPlayEnergy.Cost, autoPlay: true)));
        // Nothing spent before it: the board's none.
        Assert.Equal(50, HpAfter(HelixDrill(cost: 0, OwnPlayEnergy.Spent)));
    }

    [Fact]
    public void TheLedgerKeepsThePlaysNamesAndReportsHoldIt()
    {
        // The plays of the turn by type keep the names replay cases already hold; the ledger and its queries go through a report's JSON.
        Assert.Equal("Finished:Attack", new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.ThisTurn, HistoryWhose.Owner) { CardType = SimCardType.Attack }.Key);
        Assert.Equal("Started#Wah", new HistoryQuery(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { CardTag = SimCardTag.Wah }.Key);
        var state = Board(queries: new[] { ExhaustedThisTurn, LostHpThisTurn, ExhaustedThisFight });
        state.You.Fight = state.You.Fight.With(ExhaustedThisFight.Key, amount: 4);
        var back = SimState.FromJson(state.ToJson());
        Assert.Equal(state.History, back.History);
        Assert.Equal(4, back.You.Fight[ExhaustedThisFight.Key]);
    }
}
