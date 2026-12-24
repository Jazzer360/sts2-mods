using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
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
            if (board.Difference() is { } difference) told.Add($"{canonical.GetType().Name}: {difference}");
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
            if (board.Difference() is { } difference) told.Add($"{name}: {difference}");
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
