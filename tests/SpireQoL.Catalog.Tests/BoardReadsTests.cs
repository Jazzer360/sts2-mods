using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The game's answers kept while a board is read (decision #894: BoardReads), each asked of the game once: the board read is the one read asking every time,
/// for every card, power and relic of the installed game, nothing is kept past the read, and what a changed board costs stays bounded.
/// </summary>
[Collection(GameFightCollection.Name)]
public class BoardReadsTests(ITestOutputHelper output)
{
    /// <summary>You, a teammate with Stampede and enemies, each player with a few cards in hand and piles.</summary>
    private sealed class Board : IDisposable
    {
        public GameFight Fight { get; } = new(teammates: 1);
        public Player Mate => Fight.Teammates[0];
        private readonly IDisposable _inProgress;
        private readonly object? _combatBefore;

        private static readonly System.Reflection.FieldInfo CurrentCombat =
            typeof(Sts2State).GetField("_combat", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;

        public Board(int enemies = 2)
        {
            GameFight.Log.Clear();
            for (var i = 0; i < enemies; i++)
            {
                var enemy = Fight.Combat.CreateCreature(ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
                Fight.Combat.AddCreature(enemy);
                enemy.SetMaxHpInternal(100);
                enemy.SetCurrentHpInternal(100);
            }
            ModelDb.Power<StampedePower>().ToMutable().ApplyInternal(Mate.Creature, amount: 1m);
            _inProgress = Fight.InProgress();
            // The mod's own current fight (Sts2State.Combat): a card's play count is asked in one only.
            _combatBefore = CurrentCombat.GetValue(null);
            CurrentCombat.SetValue(null, Fight.Combat);
        }

        /// <summary>A card of the player's deck, its copy of the fight in one of their piles.</summary>
        public CardModel Deck(Player player, CardModel canonical, PileType pile, bool upgraded = false)
        {
            var card = Fight.Combat.CreateCard(canonical, player);
            if (upgraded) { card.UpgradeInternal(); card.FinalizeUpgradeInternal(); }
            var inDeck = (CardModel)card.MutableClone();
            player.Deck.AddInternal(inDeck);
            card.DeckVersion = inDeck;
            pile.GetPile(player).AddInternal(card);
            return card;
        }

        /// <summary>An Attack, a Skill, an Ethereal card and a card that costs X in each player's hand, some of them in the piles too.</summary>
        public Board WithCards()
        {
            foreach (var player in new[] { Fight.Me, Mate })
            {
                foreach (var pile in new[] { PileType.Hand, PileType.Draw })
                {
                    Deck(player, ModelDb.Card<StrikeIronclad>(), pile);
                    Deck(player, ModelDb.Card<Bash>(), pile, upgraded: true);
                }
                Deck(player, ModelDb.Card<DefendIronclad>(), PileType.Hand);
                Deck(player, ModelDb.Card<Whirlwind>(), PileType.Hand);
                Deck(player, ModelDb.Card<Dazed>(), PileType.Hand);
            }
            return this;
        }

        public SimState Read(bool askEachTime = false)
        {
            BoardReads.AskEachTime = askEachTime;
            try { return SimAdapter.Build(Fight.Me, Fight.Combat, out _); }
            finally { BoardReads.AskEachTime = false; }
        }

        /// <summary>Where the board read with the answers kept differs from the one read asking each time; null: nowhere.</summary>
        public string? Difference()
        {
            var (kept, asked) = (Read(), Read(askEachTime: true));
            return kept.FullKey() == asked.FullKey() && kept.ToJson() == asked.ToJson() ? null : Combat.BoardProbe.Diff(asked, kept);
        }

        /// <summary>Each card of your hand built as its predictions are: once at each enemy it can be aimed at, all from one board (CardPredictions.StartSim).</summary>
        public List<string> HandsPlays(bool askEachTime = false)
        {
            BoardReads.AskEachTime = askEachTime;
            try
            {
                SimAdapter.Build(Fight.Me, Fight.Combat, out var ids);
                return HandsPlays(ids).Select(play => System.Text.Json.JsonSerializer.Serialize(play, SimJson.Options)).ToList();
            }
            finally { BoardReads.AskEachTime = false; }
        }

        public List<SimPlay> HandsPlays(Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> ids) =>
            (from card in PileType.Hand.GetPile(Fight.Me).Cards
             from target in card.TargetType == TargetType.AnyEnemy ? Fight.Combat.Enemies.Where(BoardReads.Hittable).Select(enemy => ids[enemy]).ToList() : new List<int> { Who.None }
             select SimAdapter.Play(card, Fight.Me, Fight.Combat, ids, target)).ToList();

        /// <summary>Where a play of your hand built in one frame's run, its answers shared by the board and every play, differs from the one asking each time; null: nowhere.</summary>
        public string? HandDifference()
        {
            var shared = new List<string>();
            OverlayHost.AsFrameRun(() => shared = HandsPlays());
            var asked = HandsPlays(askEachTime: true);
            Assert.Equal(asked.Count, shared.Count);
            var at = Enumerable.Range(start: 0, asked.Count).FirstOrDefault(play => asked[play] != shared[play], defaultValue: -1);
            return at < 0 ? null : $"play {at}: {asked[at]}\nshared: {shared[at]}";
        }

        public void Dispose()
        {
            CurrentCombat.SetValue(null, _combatBefore);
            _inProgress.Dispose();
            GameFight.Log.Clear();
        }
    }

    [Fact]
    public void EveryCardsBoardIsTheOneReadAskingEachTime()
    {
        GameModels.EnsureLoaded();
        var told = new List<string>();
        foreach (var canonical in ModelDb.AllCards)
        {
            using var board = new Board();
            foreach (var player in new[] { board.Fight.Me, board.Mate })
            {
                board.Deck(player, canonical, PileType.Hand);
                if (canonical.MaxUpgradeLevel > 0) board.Deck(player, canonical, PileType.Draw, upgraded: true);
                board.Deck(player, ModelDb.Card<StrikeIronclad>(), PileType.Hand);
            }
            if ((board.Difference() ?? board.HandDifference()) is { } difference) told.Add($"{canonical.GetType().Name}: {difference}");
        }
        Assert.True(told.Count == 0, string.Join("\n", told));
    }

    [Fact]
    public void EveryPowersAndRelicsBoardIsTheOneReadAskingEachTime()
    {
        // The listeners with code of their own on a hook what's kept goes through: a cost, a keyword, a play count, a hit count, an enemy that can't be hit,
        // the damage and block terms.
        GameModels.EnsureLoaded();
        var hooks = new[]
        {
            "TryModifyKeywordsInCombat", "TryModifyEnergyCostInCombat", "TryModifyEnergyCostInCombatLate", "TryModifyStarCost", "ShouldAllowHitting", "ShouldEtherealTrigger", "ModifyCardPlayCount",
            "ModifyAttackHitCount", "ModifyDamageAdditive", "ModifyDamageMultiplicative", "ModifyDamageMultiplicativeLate", "ModifyDamageCap", "ModifyBlockAdditive", "ModifyBlockMultiplicative",
        };
        bool Answers(AbstractModel model) => hooks.Any(hook => BoardReads.Answers(model.GetType(), hook));
        var told = new List<string>();
        var (given, refused) = (0, new List<string>());
        void Hold(string name, Action<Board> give)
        {
            using var board = new Board().WithCards();
            try { give(board); }
            catch { refused.Add(name); return; } // one that can't be given outside the game's own way
            given++;
            if ((board.Difference() ?? board.HandDifference()) is { } difference) told.Add($"{name}: {difference}");
        }
        // Not a power that names itself with code of its own (Wuppy's Loyalty, by the save's pet): there's no save outside the game.
        foreach (var power in ModelDb.All.OfType<PowerModel>().Where(power => Answers(power) && power.GetType().GetProperty(nameof(PowerModel.Title))!.DeclaringType == typeof(PowerModel)))
        {
            Hold($"{power.GetType().Name} on the players", board =>
            {
                foreach (var player in new[] { board.Fight.Me, board.Mate }) ((PowerModel)power.ToMutable()).ApplyInternal(player.Creature, amount: 2m);
            });
            Hold($"{power.GetType().Name} on an enemy", board => ((PowerModel)power.ToMutable()).ApplyInternal(board.Fight.Combat.Enemies[0], amount: 2m));
        }
        foreach (var relic in ModelDb.AllRelics.Where(Answers))
            Hold(relic.GetType().Name, board => { foreach (var player in new[] { board.Fight.Me, board.Mate }) player.AddRelicInternal(relic.ToMutable()); });
        output.WriteLine($"{given} boards; not given: {string.Join(", ", refused)}");
        Assert.True(told.Count == 0, string.Join("\n", told));
        Assert.True(given > 100 && refused.Count == 0, $"{given} given, {refused.Count} not");
    }

    [Fact]
    public void NothingIsKeptPastTheRead()
    {
        using var board = new Board();
        var strike = board.Deck(board.Fight.Me, ModelDb.Card<StrikeIronclad>(), PileType.Hand);
        int Cost() => Assert.Single(board.Read().You.AutoHand ?? new()).Cost;
        ModelDb.Power<StampedePower>().ToMutable().ApplyInternal(board.Fight.Me.Creature, amount: 1m);
        Assert.Equal(1, Cost());
        strike.EnergyCost.SetThisCombat(3);
        Assert.Equal(3, Cost());
        var before = board.Read();
        board.Fight.Combat.Enemies[0].SetCurrentHpInternal(0);
        Assert.NotEqual(before.FullKey(), board.Read().FullKey());
        // A read that throws leaves none open behind it.
        Assert.Throws<InvalidOperationException>(() => { using (BoardReads.Open()) BoardReads.Once<CardModel, int>("Thrown", strike, _ => throw new InvalidOperationException()); });
        var asked = 0;
        for (var i = 0; i < 2; i++) BoardReads.Once("Asked", strike, _ => ++asked);
        Assert.Equal(2, asked);
        using (BoardReads.Open())
            for (var i = 0; i < 2; i++)
                using (BoardReads.Open()) BoardReads.Once("Asked", strike, _ => ++asked); // a play built within a board's read: the board's goes on
        Assert.Equal(3, asked);
    }

    [Fact]
    public void AFramesRunSharesItsAnswersAndKeepsNoneForTheNext()
    {
        using var board = new Board();
        var strike = board.Deck(board.Fight.Me, ModelDb.Card<StrikeIronclad>(), PileType.Hand);
        var asked = 0;
        void Ask() => BoardReads.Once("Asked", strike, _ => ++asked);
        OverlayHost.AsFrameRun(() =>
        {
            Ask();
            using (BoardReads.Open()) Ask(); // a board's read in it shares the run's, and its end doesn't end them
            Ask();
        });
        Assert.Equal(1, asked);
        Ask();
        Ask();
        Assert.Equal(3, asked); // between runs (a game callback): the game each time
        OverlayHost.AsFrameRun(Ask);
        Assert.Equal(4, asked);
        Assert.Throws<InvalidOperationException>(() => OverlayHost.AsFrameRun(() => { Ask(); throw new InvalidOperationException(); }));
        using (BoardReads.Open()) Ask();
        Assert.Equal(6, asked); // nor does a run that threw leave its own
    }

    [Fact]
    public void AnAnswerThatMissedAMemberIsNeverKept()
    {
        // A member a game update renamed is a guess, and each play built from it is unknown (Sts2State.TrackReads): kept, the first play alone would say so.
        using var board = new Board();
        var strike = board.Deck(board.Fight.Me, ModelDb.Card<StrikeIronclad>(), PileType.Hand);
        var member = "_noSuchMember"; // not a literal at the read: it names no member of the game's
        using (BoardReads.Open())
            for (var play = 0; play < 2; play++)
            {
                using var reads = Sts2State.TrackReads();
                Assert.Equal(7, BoardReads.Once("Missed", strike, card => Sts2State.Private(card, member, fallback: 7)));
                Assert.Single(reads.Unread);
            }
    }

    [Fact]
    public void AHandsPlaysAskTheGameOnce()
    {
        // Ten cards at three enemies, in one frame's run as the predictions build them, against a scope of its own for each play (before decision #899).
        using var board = new Board(enemies: 3).WithCards();
        for (var i = 0; i < 5; i++) board.Deck(board.Fight.Me, i % 2 == 0 ? ModelDb.Card<StrikeIronclad>() : ModelDb.Card<Uppercut>(), PileType.Hand);
        SimAdapter.Build(board.Fight.Me, board.Fight.Combat, out var ids);
        void Shared() => OverlayHost.AsFrameRun(() => board.HandsPlays(ids));
        void Apart() => board.HandsPlays(ids);
        var (shared, apart) = (PerFrameMemoryTests.BytesPerCall(Shared, calls: 5), PerFrameMemoryTests.BytesPerCall(Apart, calls: 5));
        double Median(Action build)
        {
            var times = new List<double>();
            for (var i = 0; i < 300; i++)
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                build();
                times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            return times.Order().ElementAt(150);
        }
        output.WriteLine($"{board.HandsPlays(ids).Count} plays: {shared:N0} bytes in one run, {Median(Shared):0.000} ms; {apart:N0} in a scope each, {Median(Apart):0.000} ms");
        Assert.True(shared < apart * 0.9, $"{shared:N0} bytes in one run, {apart:N0} in a scope each");
    }

    [Fact]
    public void ATeammatesStampedeAddsLittleToEachChangedBoard()
    {
        // A co-op board (decision #894): ten kinds of Attack they could hold, three enemies. Counted in bytes, the same on every machine: each time the
        // game's listeners are listed again is one list of every card, power and relic more.
        using var board = new Board(enemies: 3);
        var attacks = new CardModel[]
        {
            ModelDb.Card<StrikeIronclad>(), ModelDb.Card<Bash>(), ModelDb.Card<PommelStrike>(), ModelDb.Card<TwinStrike>(), ModelDb.Card<Uppercut>(),
        };
        foreach (var upgraded in new[] { false, true })
            foreach (var attack in attacks) board.Deck(board.Mate, attack, upgraded ? PileType.Hand : PileType.Draw, upgraded);
        for (var i = 0; i < 20; i++) board.Deck(board.Fight.Me, ModelDb.Card<DefendIronclad>(), i < 5 ? PileType.Hand : PileType.Draw);
        long Allocated(Action read)
        {
            for (var i = 0; i < 3; i++) read(); // what's worked out once a launch
            var before = GC.GetAllocatedBytesForCurrentThread();
            read();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        void Changed()
        {
            var full = board.Read();
            full.FullKey();
            full.WithoutTeammateHands().FullKey();
        }
        var bytes = Allocated(Changed);
        output.WriteLine($"{bytes:N0} bytes; {Allocated(() => board.Read()):N0} the board's read, {Allocated(() => board.Read(askEachTime: true)):N0} asking each time");
        Assert.True(bytes < 1_100_000, $"{bytes:N0} bytes for one changed board; 874,352 when written, 3.5 MB with every question asked of the game each time");
    }
}
