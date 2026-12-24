using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Sts2Mods.Core.Ui;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What the mod asks the game more than once while nothing changes, it asks once: a card's keywords, whether it can be played and its cost (BoardReads,
/// decisions #894, #899), and the game's types by name (GameClasses, decision #898).
/// </summary>
[Collection(GameFightCollection.Name)]
public class AskedOnceTests
{
    [Fact]
    public void ACardsKeywordsAreAskedOnceInAFramesRunAndAnewInTheNext()
    {
        var fight = new GameFight();
        var card = fight.Add<StrikeIronclad>();
        // Outside the frame's run (a game callback) the board may have just changed: each ask is the game's.
        Assert.NotSame(BoardReads.Keywords(card), BoardReads.Keywords(card));
        OverlayHost.AsFrameRun(() =>
        {
            var first = BoardReads.Keywords(card);
            Assert.Same(first, BoardReads.Keywords(card));
            Assert.False(BoardReads.Retains(card));
            // Another thread's asks aren't in the game's frame run. A thread of its own: a Task.Run waited for without a timeout on a thread of the pool
            // (the tests') is mostly run by that thread itself as it waits (Task.InternalWait), which is in this run.
            var other = true;
            var thread = new Thread(() => other = OverlayHost.InFrameRun);
            thread.Start();
            thread.Join();
            Assert.False(other);
        });
        card.AddKeyword(CardKeyword.Retain);
        OverlayHost.AsFrameRun(() =>
        {
            Assert.Contains(CardKeyword.Retain, BoardReads.Keywords(card));
            Assert.True(BoardReads.Retains(card));
        });
    }

    /// <summary>
    /// The files that wait for a task without a timeout, with why the thread that waits may run it itself: such a wait on a thread of the pool runs a task
    /// still in that thread's own queue there and then (Task.InternalWait), inside whatever the thread keeps for itself (the board's answers: BoardReads).
    /// The game's thread is none of the pool's, and a wait with a timeout (SimJob.WaitAll) never does.
    /// </summary>
    private static readonly Dictionary<string, string> WaitsWithoutATimeout = new(StringComparer.Ordinal)
    {
        ["mods/SpireQoL/Combat/TurnEndModel.cs"] = "a search's Ready, a TaskCompletionSource's task and over by then: it only rethrows",
        ["mods/SpireQoL/Sim/Models/SimModel.cs"] = "the models' read, which asks nothing of a board",
    };

    [Fact]
    public void NoTaskIsWaitedForWhereTheWaitingThreadMayRunItInAScopeOfItsOwn()
    {
        var found = Lines(new Regex(@"\.GetAwaiter\(\)\.GetResult\(\)|\bTask\.Wait(All|Any)\((?![^)]*milliseconds)", RegexOptions.CultureInvariant), "mods/SpireQoL", "core")
            .Select(line => line.File).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(WaitsWithoutATimeout.Keys.Order(StringComparer.Ordinal), found);
    }

    [Fact]
    public void OneReadOfTheBoardAsksACardOnceAndTheNextReadAsksItAgain()
    {
        var fight = new GameFight();
        var card = fight.Add<StrikeIronclad>();
        using (BoardReads.Open())
        {
            var first = BoardReads.Keywords(card);
            using (BoardReads.Open()) Assert.Same(first, BoardReads.Keywords(card));
            Assert.Same(first, BoardReads.Keywords(card)); // the inner read's end doesn't end the outer's
        }
        card.AddKeyword(CardKeyword.Ethereal);
        using (BoardReads.Open()) Assert.Contains(CardKeyword.Ethereal, BoardReads.Keywords(card));
        Assert.NotSame(BoardReads.Keywords(card), BoardReads.Keywords(card));
    }

    [Fact]
    public void EveryCardsKeywordsAreWhatTheGameAnswers()
    {
        // Two listeners change keywords: Hex's Hexed cards are Ethereal, Phantom Blades' owner's Shivs keep Retain. Asked of those alone, in the
        // fight's order, every card answers as the game does, its single turn's Retain and Sly with it.
        var fight = new GameFight(teammates: 1);
        ModelDb.Power<PhantomBladesPower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 3);
        ModelDb.Power<HexPower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 1);
        var shiv = fight.Add<Shiv>();
        var strike = fight.Add<StrikeIronclad>();
        var hexed = fight.Add<StrikeIronclad>(PileType.Draw);
        hexed.AfflictInternal(ModelDb.Affliction<Hexed>().ToMutable(), amount: 1);
        strike.GiveSingleTurnRetain();
        var sly = fight.Add<StrikeIronclad>();
        sly.GiveSingleTurnSly();
        var cards = new CardModel[] { shiv, strike, hexed, sly, fight.Add<Wound>(), fight.Add<Dredge>(PileType.Discard), ModelDb.Card<Dazed>() };
        Assert.True(BoardReads.Unpatched());
        Assert.True(shiv.ShouldRetainThisTurn);
        Assert.Contains(CardKeyword.Ethereal, hexed.Keywords);
        using (BoardReads.Open())
            foreach (var card in cards)
            {
                Assert.Equal(card.Keywords.Order(), BoardReads.Keywords(card).Order());
                Assert.Equal(card.ShouldRetainThisTurn, BoardReads.Retains(card));
                Assert.Equal(card.IsSlyThisTurn, BoardReads.Sly(card));
            }
    }

    [Fact]
    public void ABoardsReadDoesntListTheFightForEachCard()
    {
        // Three players and 44 of your cards: 516 KB a read while each card's keywords were asked up to nine times, each ask listing every listener of the
        // fight; 122 KB with them asked once, of the listeners that change them.
        var fight = new GameFight(teammates: 2);
        for (var i = 0; i < 4; i++)
        {
            fight.Add<StrikeIronclad>();
            fight.Add<Acrobatics>();
        }
        for (var i = 0; i < 12; i++)
        {
            fight.Add<StrikeIronclad>(PileType.Draw);
            fight.Add<Dredge>(PileType.Draw);
            fight.Add<Wound>(PileType.Discard);
        }
        for (var i = 0; i < 20; i++) SimAdapter.Build(fight.Me, fight.Combat, out _);
        var perRead = PerFrameMemoryTests.BytesPerCall(() => SimAdapter.Build(fight.Me, fight.Combat, out _), calls: 20);
        Assert.True(perRead < 200_000, $"{perRead} bytes a read");
    }

    [Fact]
    public void ACardsPlayAndCostAreTheGamesInEachRun()
    {
        var fight = new GameFight();
        var card = fight.Add<StrikeIronclad>();
        var wound = fight.Add<Wound>();
        OverlayHost.AsFrameRun(() =>
        {
            Assert.True(Procs.CardPlays.CanPlayThisTurn(card));
            Assert.False(Procs.CardPlays.CanPlayThisTurn(wound));
            Assert.Equal(1, Procs.CardPlays.EnergyOf(card));
        });
        card.AddKeyword(CardKeyword.Unplayable);
        card.EnergyCost.SetThisTurn(0);
        OverlayHost.AsFrameRun(() =>
        {
            Assert.False(Procs.CardPlays.CanPlayThisTurn(card));
            Assert.Equal(0, Procs.CardPlays.EnergyOf(card));
        });
    }

    [Fact]
    public void ACardWhoseUpgradeGivesNoRetainIsAnsweredWithoutAskingIt()
    {
        var fight = new GameFight();
        var card = fight.Add<StrikeIronclad>();
        Assert.False(SimAdapter.RetainsOnceUpgraded(card));
        var perCall = PerFrameMemoryTests.BytesPerCall(() => SimAdapter.RetainsOnceUpgraded(card));
        Assert.True(perCall == 0, $"{perCall} bytes an ask");
        // Dredge's upgrade gives it Retain (decision #709): asked twice, the same.
        var dredge = fight.Add<Dredge>();
        Assert.True(SimAdapter.RetainsOnceUpgraded(dredge));
        Assert.True(SimAdapter.RetainsOnceUpgraded(dredge));
        dredge.AddKeyword(CardKeyword.Retain);
        Assert.False(SimAdapter.RetainsOnceUpgraded(dredge));
    }

    [Fact]
    public void AGameClassIsFoundByNameWithoutListingTheGamesTypes()
    {
        // The dev review of 2.2.2: each potion's use looked its power up by scanning every type of the game (87 KB in the large-object heap a scan), on
        // every change of the board.
        var game = typeof(StrengthPower).Assembly;
        Assert.Equal(new[] { typeof(StrengthPower) }, GameClasses.Named(game, nameof(StrengthPower)));
        Assert.Empty(GameClasses.Named(game, "NoSuchClass"));
        Assert.Empty(GameClasses.Named(game, null));
        Assert.Equal(game.GetTypes(), GameClasses.On(game));
        var perCall = PerFrameMemoryTests.BytesPerCall(() => _ = GameClasses.Named(game, nameof(StrengthPower)));
        Assert.True(perCall == 0, $"{perCall} bytes a lookup");
    }

    /// <summary>
    /// The files that may list an assembly's types themselves (Assembly.GetTypes makes a new array of all of them each time), with why: anywhere else the
    /// game's come from GameClasses.
    /// </summary>
    private static readonly Dictionary<string, string> ListsTypes = new(StringComparer.Ordinal)
    {
        ["mods/SpireQoL/Procs/Programs/GameClasses.cs"] = "the list, made once an assembly",
        ["mods/SpireQoL/FirstUse.cs"] = "the mod's own types, once at load",
        ["mods/SpireQoL/Diagnostics/CatalogCheck.cs"] = "the mod's own types, for the tests and the check at load",
        ["mods/SpireQoL/Diagnostics/ModelValueKeyCheck.cs"] = "the mod's own types, for the tests and the check at load",
        ["mods/SpireQoL/Sim/Models/SimModel.cs"] = "the mod's own types, once (the hand-written models); the simulator has no game types",
        ["mods/SpireQoL/Sim/Programs/HookPrograms.cs"] = "the mod's own types, once a kind of value (its JSON); the simulator has no game types",
        ["mods/SpireQoL/Sim/SimJson.cs"] = "the mod's own types, once (its JSON); the simulator has no game types",
        ["core/Game/OtherMods.cs"] = "another mod's types, once at load",
    };

    [Fact]
    public void TheGamesTypesAreListedOnce()
    {
        var found = Lines(new Regex(@"\.GetTypes\(\)", RegexOptions.CultureInvariant), "mods/SpireQoL", "core").Select(line => line.File).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(ListsTypes.Keys.Order(StringComparer.Ordinal), found);
    }

    /// <summary>What reads the board or runs in the frame asks a card's keywords through BoardReads: CardModel.Keywords makes a set and asks every listener of the fight.</summary>
    [Fact]
    public void TheBoardsReadAndTheFrameAskACardsKeywordsOnce()
    {
        var found = Lines(new Regex(@"\w\.(Keywords|ShouldRetainThisTurn|IsSlyThisTurn)\b(?!\s*[=(])", RegexOptions.CultureInvariant), "mods/SpireQoL/Sim/Adapter", "mods/SpireQoL/Combat", "mods/SpireQoL/Features", "mods/SpireQoL/Procs")
            .Where(line => line.File != "mods/SpireQoL/Sim/Adapter/BoardReads.cs").Select(line => $"{line.File}: {line.Text.Trim()}").ToList();
        Assert.True(found.Count == 0, "asked of the game directly (BoardReads.Keywords, Retains, Sly):\n" + string.Join("\n", found));
    }

    private static IEnumerable<(string File, string Text)> Lines(Regex wanted, params string[] folders)
    {
        var root = HookProgramTests.RepoRoot();
        foreach (var folder in folders)
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                var name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (name.Contains("/obj/", StringComparison.Ordinal)) continue;
                foreach (var line in File.ReadLines(file))
                    if (line.TrimStart() is var text && !text.StartsWith("//", StringComparison.Ordinal) && !text.StartsWith('[') && !text.StartsWith('"') && wanted.IsMatch(text.Split(" // ")[0]))
                        yield return (name, text);
            }
    }
}
