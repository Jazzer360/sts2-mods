using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The cards a teammate's hand could hold as another player knows them (decision #892: SimAdapter.UnseenCardsOf), read from the game's own objects: the same
/// for any two hands you couldn't tell apart, every card that may be there among them, and one known not to be only where everyone saw it go.
/// </summary>
[Collection(GameFightCollection.Name)]
public class UnseenCardsTests(ITestOutputHelper output)
{
    /// <summary>A fight with a teammate who has Stampede (and Simpleton where asked), and an enemy.</summary>
    private sealed class Board : IDisposable
    {
        public GameFight Fight { get; } = new(teammates: 1);
        public Player Mate => Fight.Teammates[0];
        public Creature Enemy { get; }
        private readonly IDisposable _inProgress;

        public Board(bool simpleton = false)
        {
            GameFight.Log.Clear();
            Enemy = Fight.Combat.CreateCreature(ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
            Fight.Combat.AddCreature(Enemy);
            Enemy.SetMaxHpInternal(100);
            Enemy.SetCurrentHpInternal(100);
            ModelDb.Power<StampedePower>().ToMutable().ApplyInternal(Mate.Creature, amount: 1m);
            if (simpleton) ModelDb.Power<SimpletonPower>().ToMutable().ApplyInternal(Mate.Creature, amount: 1m);
            _inProgress = Fight.InProgress();
        }

        /// <summary>A card of your teammate's deck, its copy of the fight in one of their piles (none: gone, as a Power played is).</summary>
        public CardModel Deck(CardModel canonical, PileType pile, bool upgraded = false)
        {
            var card = Fight.Combat.CreateCard(canonical, Mate);
            if (upgraded) { card.UpgradeInternal(); card.FinalizeUpgradeInternal(); }
            var inDeck = (CardModel)card.MutableClone();
            Mate.Deck.AddInternal(inDeck);
            card.DeckVersion = inDeck;
            if (pile != PileType.None) pile.GetPile(Mate).AddInternal(card);
            return card;
        }

        public CardModel Deck<T>(PileType pile, bool upgraded = false) where T : CardModel => Deck(ModelDb.Card<T>(), pile, upgraded);

        public void Move(CardModel card, PileType pile)
        {
            card.Pile!.RemoveInternal(card);
            pile.GetPile(Mate).AddInternal(card);
        }

        /// <summary>The log's lines of a card's play, as the game writes them.</summary>
        public void Played(CardModel card, Player player, int roundsAgo = 0)
        {
            var play = new CardPlay { Card = card, Player = player, Target = Enemy, ResultPile = PileType.Discard, Resources = default, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
            var (round, side, history, players) = (Fight.Combat.RoundNumber - roundsAgo, Fight.Combat.CurrentSide, CombatManager.Instance.History, Fight.Combat.Players);
            GameFight.Log.Add(new CardPlayStartedEntry(play, round, side, history, players));
            GameFight.Log.Add(new CardPlayFinishedEntry(play, round, side, history, players));
        }

        public void Drew(CardModel card) =>
            GameFight.Log.Add(new CardDrawnEntry(card, Fight.Combat.RoundNumber, Fight.Combat.CurrentSide, fromHandDraw: true, CombatManager.Instance.History, Fight.Combat.Players));

        public SimState Full() => SimAdapter.Build(Fight.Me, Fight.Combat, out _);
        public SimState Shown() => Full().WithoutTeammateHands();
        public SimUnseenCards Unseen() => Shown().Teammates[0].Unseen!;

        /// <summary>The cards their hand could hold, by name, each with how many.</summary>
        public Dictionary<string, int> MaybeInHand() => Unseen().Cards.Where(card => card.Place == SimUnseenPlace.MaybeInHand).GroupBy(card => card.Card.Name).ToDictionary(group => group.Key, group => group.Sum(card => card.Count));

        public void Dispose()
        {
            _inProgress.Dispose();
            GameFight.Log.Clear();
        }
    }

    [Fact]
    public void WhatsShownIsTheSameWhicheverOfTheirCardsAreInTheirHand()
    {
        // Every card a teammate can have, one at a time, with a Strike and a Defend: in their hand, their draw pile or their discard pile, what's shown is the
        // same to the last number (the whole start state's fingerprint: every card's play, every prediction made from it).
        GameModels.EnsureLoaded();
        var told = new List<string>();
        var unknown = new List<string>();
        var kinds = 0;
        foreach (var canonical in ModelDb.AllCards.Where(card => card.Type is CardType.Attack or CardType.Skill or CardType.Power))
            foreach (var upgraded in new[] { false, true })
            {
                if (upgraded && canonical.MaxUpgradeLevel == 0) continue;
                using var board = new Board(simpleton: true);
                var card = board.Deck(canonical, PileType.Hand, upgraded);
                var strike = board.Deck<StrikeIronclad>(PileType.Draw);
                board.Deck<DefendIronclad>(PileType.Draw);
                var discarded = board.Deck<Bash>(PileType.Discard);
                var inHand = board.Shown();
                board.Move(card, PileType.Draw);
                board.Move(strike, PileType.Hand);
                var inDraw = board.Shown();
                board.Move(card, PileType.Discard);
                board.Move(discarded, PileType.Draw);
                var inDiscard = board.Shown();
                // Among more kinds of card, as many in each pile: which of them are in their hand changes nothing (a test of the hand's cards read off the board).
                var defend = board.Deck<DefendIronclad>(PileType.Hand);
                var inflame = board.Deck<Inflame>(PileType.Draw);
                var anger = board.Deck<Anger>(PileType.Hand);
                board.Deck<Demesne>(PileType.Draw);
                var mixed = board.Shown();
                board.Move(defend, PileType.Draw);
                board.Move(inflame, PileType.Hand);
                board.Move(anger, PileType.Draw);
                board.Move(discarded, PileType.Hand);
                var mixedOtherwise = board.Shown();
                if (mixed.FullKey() != mixedOtherwise.FullKey()) told.Add($"{canonical.GetType().Name}{(upgraded ? "+" : "")} beside other cards: {Combat.BoardProbe.Diff(mixed, mixedOtherwise)}");
                foreach (var (other, place) in new[] { (inDraw, "draw pile"), (inDiscard, "discard pile") })
                    if (inHand.FullKey() != other.FullKey()) told.Add($"{canonical.GetType().Name}{(upgraded ? "+" : "")} in their {place}: {Combat.BoardProbe.Diff(inHand, other)}");
                kinds++;
                if (inHand.Teammates[0].Unseen is not { } unseen) told.Add($"{canonical.GetType().Name}: not read");
                else if (unseen.Unknown != null || unseen.Cards.Any(option => option.Card.Plays.Any(play => play.Body?.OfType<NotModelledAction>().Any(action => action.Reason == SimAdapter.UnseenReadsHiddenCards) == true)))
                    unknown.Add(canonical.GetType().Name);
            }
        output.WriteLine($"{kinds} cards; unknown: {string.Join(", ", unknown.Distinct())}");
        Assert.True(told.Count == 0, $"What's shown tells where a teammate's card is ({told.Count}):\n" + string.Join("\n", told.Take(60)));
    }

    [Fact]
    public void EveryCardOfTheirsNotSeenLeavingTheirHandMayBeInIt()
    {
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        board.Deck<StrikeIronclad>(PileType.Draw);
        board.Deck<Bash>(PileType.Discard); // discarded as a turn ended: nobody showed you
        board.Deck<IronWave>(PileType.Exhaust); // exhausted from the hand: nobody showed you either
        board.Deck<DefendIronclad>(PileType.Hand);
        Assert.Equal(new Dictionary<string, int> { ["StrikeIronclad"] = 2, ["Bash"] = 1, ["IronWave"] = 1 }, board.MaybeInHand());
        Assert.Equal(1, board.Unseen().Others);
        Assert.Null(board.Unseen().Unknown);
    }

    [Fact]
    public void ACardPlayedIsWhereItsPlaySentItUntilItsDrawnAgain()
    {
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        var bash = board.Deck<Bash>(PileType.Discard);
        var wave = board.Deck<IronWave>(PileType.Exhaust);
        board.Played(bash, board.Mate);
        board.Played(wave, board.Mate);
        Assert.Equal(new Dictionary<string, int> { ["StrikeIronclad"] = 1 }, board.MaybeInHand());
        var discarded = Assert.Single(board.Unseen().Cards, card => card.Place == SimUnseenPlace.DiscardPile);
        Assert.Equal("Bash", discarded.Card.Name); // a shuffle and a draw may bring it back
        // Shuffled and drawn, then discarded unplayed: it may be anywhere again.
        board.Drew(bash);
        Assert.Equal(1, board.MaybeInHand()["Bash"]);
    }

    [Fact]
    public void ACardTakenFromTheirDiscardPileMayBeAnyPlayedOne()
    {
        // Headbutt puts a card of the discard pile on the draw pile: which one, only they saw.
        using var board = new Board();
        var bash = board.Deck<Bash>(PileType.Discard);
        var headbutt = board.Deck<Headbutt>(PileType.Discard);
        board.Played(bash, board.Mate);
        Assert.False(board.MaybeInHand().ContainsKey("Bash"));
        board.Played(headbutt, board.Mate);
        Assert.Equal(new Dictionary<string, int> { ["Bash"] = 1 }, board.MaybeInHand().Where(entry => entry.Key == "Bash").ToDictionary(entry => entry.Key, entry => entry.Value));
    }

    [Fact]
    public void AggressionTakesAPlayedAttackBackAsTheirTurnStarts()
    {
        using var board = new Board();
        ModelDb.Power<AggressionPower>().ToMutable().ApplyInternal(board.Mate.Creature, amount: 1m);
        var bash = board.Deck<Bash>(PileType.Discard);
        var wave = board.Deck<IronWave>(PileType.Discard);
        board.Played(bash, board.Mate, roundsAgo: 1);
        board.Played(wave, board.Mate);
        Assert.Equal(new[] { "Bash" }, board.MaybeInHand().Keys); // played this turn, it's still there
    }

    [Fact]
    public void AnUpgradeInTheFightMayBeAnyCards()
    {
        // Armaments: one card of their hand upgraded, which one only they saw. Each may be either.
        using var board = new Board();
        var strike = board.Deck<StrikeIronclad>(PileType.Hand);
        board.Deck<Bash>(PileType.Draw);
        strike.UpgradeInternal();
        strike.FinalizeUpgradeInternal();
        var unseen = board.Unseen();
        Assert.Null(unseen.Unknown);
        Assert.Equal(2, unseen.Cards.Count(card => card.Card.Name == "StrikeIronclad"));
        Assert.Equal(2, unseen.Cards.Count(card => card.Card.Name == "Bash"));
        var damage = unseen.Cards.Where(card => card.Card.Name == "StrikeIronclad").Select(card => card.Card.Plays[0].Card!.Card.Vars["Damage"]).OrderBy(amount => amount);
        Assert.Equal(new[] { 6m, 9m }, damage);
    }

    [Fact]
    public void ACardOnlyTheyKnowOfLeavesThePickUnknown()
    {
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        board.Fight.AddFor<Bludgeon>(board.Mate, PileType.Hand); // made by a roll or a pick (no card of their deck)
        Assert.Equal(SimAdapter.UnseenMadeCard, board.Unseen().Unknown);
        var outcome = SimEngine.Run(board.Shown());
        Assert.True(outcome.AnyUnmodelled);
    }

    [Fact]
    public void ATokenAndAPlayedMadeCardAreKnown()
    {
        using var board = new Board();
        board.Fight.AddFor<Shiv>(board.Mate, PileType.Hand);
        var made = board.Fight.AddFor<Bludgeon>(board.Mate, PileType.Discard);
        board.Played(made, board.Mate);
        Assert.Null(board.Unseen().Unknown);
        Assert.Equal(new Dictionary<string, int> { ["Shiv"] = 1 }, board.MaybeInHand());
    }

    [Fact]
    public void ACardTurnedIntoAnotherUnseenLeavesThePickUnknown()
    {
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        board.Deck<Bash>(PileType.None); // Primal Force: a Giant Rock now, which card only they saw
        board.Fight.AddFor<GiantRock>(board.Mate, PileType.Hand);
        Assert.Equal(SimAdapter.UnseenChangedCard, board.Unseen().Unknown);
    }

    [Fact]
    public void NoneAreReadWithoutAnAutoPlayFromTheirHand()
    {
        var fight = new GameFight(teammates: 1);
        fight.AddFor<StrikeIronclad>(fight.Teammates[0], PileType.Hand);
        Assert.Null(SimAdapter.Build(fight.Me, fight.Combat, out _).Teammates[0].Unseen);
    }

    [Fact]
    public void WithNoCardOfTheirsNearAKillYourDamageIsCertain()
    {
        // The owner's boards, whole: read from the game, what's shown without their hand and with it say the same.
        using var board = new Board();
        foreach (var pile in new[] { PileType.Hand, PileType.Draw, PileType.Draw })
        {
            board.Deck<StrikeIronclad>(pile);
            board.Deck<Bash>(pile);
            board.Deck<DefendIronclad>(pile);
        }
        var shown = SimEngine.Run(board.Shown());
        Assert.False(shown.AnyUnmodelled, string.Join("; ", shown.Branches.Select(branch => branch.Unmodelled).OfType<string>().Distinct()));
        var full = SimEngine.Run(board.Full());
        Assert.Equal((full.TakenMin, full.TakenMax), (shown.TakenMin, shown.TakenMax));
    }

    [Fact]
    public void TheCheckHoldsEveryCardOfTheirHandToTheOnesShown()
    {
        // Every card a teammate can hold, really in their hand: one of those what's shown follows (Diagnostics.UnseenCheck, the forecast check's).
        GameModels.EnsureLoaded();
        var missing = new List<string>();
        foreach (var canonical in ModelDb.AllCards.Where(card => card.Type is CardType.Attack or CardType.Skill or CardType.Power))
        {
            using var board = new Board(simpleton: true);
            board.Deck(canonical, PileType.Hand, upgraded: canonical.MaxUpgradeLevel > 0);
            board.Deck<StrikeIronclad>(PileType.Draw);
            var mate = board.Full().Teammates[0];
            Assert.True(Diagnostics.UnseenCheck.Due(mate));
            if (Diagnostics.UnseenCheck.Missing(mate) is { } card) missing.Add(card.Name);
        }
        Assert.True(missing.Count == 0, string.Join(", ", missing));

        using var other = new Board();
        var strike = other.Deck<StrikeIronclad>(PileType.Hand);
        var full = other.Full();
        Assert.True(Diagnostics.UnseenCheck.OnlyPicksLeftOut(full));
        // One left out (as if it had been taken for a card known to be elsewhere): the check says which.
        full.Teammates[0].Unseen = full.Teammates[0].Unseen! with { Cards = Array.Empty<SimUnseenCard>() };
        Assert.Equal("StrikeIronclad", Diagnostics.UnseenCheck.Missing(full.Teammates[0])!.Name);
        // A Burn of theirs acts from their hand as the turn ends: what's shown leaves it out by design, so it isn't held to what happens.
        other.Fight.AddFor<Burn>(other.Mate, PileType.Hand);
        Assert.False(Diagnostics.UnseenCheck.OnlyPicksLeftOut(other.Full()));
    }

    [Fact]
    public void WhatHappenedIsHeldToWhatWasShown()
    {
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        board.Enemy.SetCurrentHpInternal(6);
        var id = Assert.Single(board.Full().Enemies).Id;
        var shown = SimEngine.Run(board.Shown()); // their one card, a Strike, kills it before it acts
        string? Outside(int taken, bool died, params int[] teammates) => Diagnostics.UnseenCheck.Outside(shown, taken, youDied: false, teammates, new[] { (id, "Axebot", died) });
        Assert.Null(Outside(taken: 0, died: true, 0));
        Assert.Equal("Axebot didn't die before its move, shown 100%", Outside(taken: 0, died: false, 0));
        Assert.Equal("HP lost 5, shown 0", Outside(taken: 5, died: true, 0));
        Assert.Equal("a teammate's HP lost 3, shown 0", Outside(taken: 0, died: true, 3));
        Assert.Equal("you died, and no outcome shown had it", Diagnostics.UnseenCheck.Outside(shown, taken: 80, youDied: true, new[] { 0 }, new[] { (id, "Axebot", false) }));
    }

    [Fact]
    public void AnAttackPickedWithNoEnemyToHitIsBuiltAndLeavesTheirHandUnplayed()
    {
        // Test Subject between two of its lives: no enemy can be hit, and the game's auto-play moves the Attack to its pile without playing it
        // (CardCmd.AutoPlay, MoveToResultPileWithoutPlaying). It was read with no play at all: "its play isn't simulated".
        using var board = new Board();
        board.Deck<StrikeIronclad>(PileType.Hand);
        board.Enemy.SetCurrentHpInternal(0);
        var full = board.Full();
        Assert.NotEmpty(Assert.Single(full.Teammates[0].AutoHand!).Plays);
        var outcome = SimEngine.Run(full);
        Assert.DoesNotContain(outcome.Branches, branch => branch.Unmodelled != null);
    }
}
