using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Cards;
using SpireQoL.Procs;
using Sts2Mods.Core.Game;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #173: what runs every frame on a board where nothing changed makes no garbage (each frame's few kilobytes, at the game's
/// frame rate, set off a collection every second or so). Measured on the game's own objects, after a first call warms up.
/// </summary>
[Collection(GameFightCollection.Name)]
public class PerFrameMemoryTests
{
    /// <summary>
    /// The fewest bytes a call over three rounds: garbage the call makes lands in every round, a one-off of the runtime's in one (a
    /// method compiled again at a higher tier while Harmony's patching hook is in the process: another test patches a game method).
    /// </summary>
    internal static long BytesPerCall(Action call, int calls = 200)
    {
        call();
        var fewest = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < calls; i++) call();
            fewest = Math.Min(fewest, (GC.GetAllocatedBytesForCurrentThread() - start) / calls);
        }
        return fewest;
    }

    [Fact]
    public void FreeCardsWatchingYourHandMakesNothing()
    {
        var gameFight = new GameFight();
        for (var i = 0; i < 8; i++) gameFight.Add<StrikeIronclad>();
        var hand = Sts2State.Hand(gameFight.Me);
        var perCall = BytesPerCall(() => FreeCards.Observe(gameFight.Me, hand));
        Assert.True(perCall == 0, $"{perCall} bytes a frame");
    }

    [Fact]
    public void TheFramesWaitWithNothingNewToWaitForMakesNothing()
    {
        // The 2026-12-08 dev review (decision #678): through a long search every frame asks for the same searches, each already waited for once;
        // listing the ones to wait for made a list every frame.
        var state = new SpireQoL.Sim.SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        var job = SpireQoL.Sim.SimJob.Start(SpireQoL.Sim.SimSearch.Of(state), "frame wait test");
        // Up to a minute: the search queues behind the other tests' on the shared workers (as PendingForecastTests' do), and a hang still fails.
        Assert.True(SpireQoL.Sim.SimJob.WaitAll(new[] { job.Ready }, milliseconds: 60_000), "the search never finished");
        var jobs = new List<SpireQoL.Sim.SimJob> { job };
        SpireQoL.Combat.SimWait.All(jobs, ownBudget: true);
        var perCall = BytesPerCall(() => SpireQoL.Combat.SimWait.All(jobs, ownBudget: true));
        Assert.True(perCall == 0, $"{perCall} bytes a frame");
    }

    [Fact]
    public void TheRestSitesBossCheckAsksWhatChangedWithoutGarbage()
    {
        // A dev review: at the fire, the boss start's prediction (Pantograph, Bath Robes) was worked out again every frame, 1.7 KB each; it's
        // worked out again only when its key (your HP and relics) changes, and reading the key makes nothing.
        var gameFight = new GameFight();
        var perCall = BytesPerCall(() => SpireQoL.Features.RestPreviewFeature.PlayerKey(gameFight.Me));
        Assert.True(perCall == 0, $"{perCall} bytes a frame");
    }

    [Fact]
    public void ReadingAPrivateMemberMakesNothing()
    {
        // Sts2State.Private: the member is found once per type and name (it made three Traverse objects and a name every call).
        var gameFight = new GameFight();
        var card = gameFight.Add<StrikeIronclad>();
        var perCall = BytesPerCall(() => Sts2State.Private<object?>(card.EnergyCost, "_localModifiers", fallback: null));
        Assert.True(perCall == 0, $"{perCall} bytes a read");
    }

    [Fact]
    public void CardDecorationsAreKeptBetweenFrames()
    {
        // CardDecorFrame: a card's decor comes back from the frame before, and last frame's tabs keep their list while they're the
        // same (one made only when they change, never changed in place: the audits keep what they read).
        var gameFight = new GameFight();
        var card = gameFight.Add<StrikeIronclad>();
        var frame = new CardDecorFrame();
        void Frame(string key)
        {
            frame.SeenInHand(card);
            frame.For(card).AddTab(new TabSpec(key, Icon: null));
            frame.Clear();
        }
        Frame("proc:A");
        var before = frame.Previous[card];
        Frame("proc:A");
        Assert.Same(before, frame.Previous[card]);
        Frame("proc:B");
        Assert.NotSame(before, frame.Previous[card]);
        Assert.Equal("proc:A", before[0].Key); // the list read before is as it was
        var spec = new TabSpec("proc:B", Icon: null);
        var perFrame = BytesPerCall(() =>
        {
            frame.SeenInHand(card);
            frame.For(card).AddTab(spec);
            frame.Clear();
        });
        Assert.True(perFrame == 0, $"{perFrame} bytes a frame");
    }

    [Fact]
    public void AskingWhetherATabIsOnMakesNothing()
    {
        // Every tab shown asks every frame (CardDecor's filter): its group's key ("proc:*") was built as two strings each time.
        var settings = new QolSettings();
        var perCall = BytesPerCall(() => settings.TabEnabled("proc:ThornsPower"));
        Assert.True(perCall == 0, $"{perCall} bytes a tab");
    }

    [Fact]
    public void APotionsAimIsReadWithoutGarbage()
    {
        // A dev review: while a potion was aimed (or its Drink selected) the preview read its aim every frame, and a lambda capturing the target made its
        // closure on each read: 24 bytes a frame for Incoming Damage, the Death Skull and Play Preview each. Each aim, enemy, you and teammate, reads the
        // same as the teammates' own order.
        var gameFight = new GameFight(teammates: 2);
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Toadpole>().ToMutable(),
            MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        var ids = new Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> { [enemy] = 1 };
        var teammates = SpireQoL.Sim.SimAdapter.Teammates(gameFight.Me, gameFight.Combat);
        Assert.Equal(2, teammates.Count);
        Assert.Equal(1, SpireQoL.Sim.SimAdapter.AimOf(enemy, gameFight.Me, gameFight.Combat, ids));
        Assert.Equal(SpireQoL.Sim.Who.You, SpireQoL.Sim.SimAdapter.AimOf(gameFight.Me.Creature, gameFight.Me, gameFight.Combat, ids));
        for (var i = 0; i < teammates.Count; i++)
            Assert.Equal(SpireQoL.Sim.Who.Teammate(i), SpireQoL.Sim.SimAdapter.AimOf(teammates[i].Creature, gameFight.Me, gameFight.Combat, ids));
        Assert.Equal(SpireQoL.Sim.Who.None, SpireQoL.Sim.SimAdapter.AimOf(target: null, gameFight.Me, gameFight.Combat, ids));
        var last = teammates[^1].Creature;
        var perCall = BytesPerCall(() =>
        {
            SpireQoL.Sim.SimAdapter.AimOf(enemy, gameFight.Me, gameFight.Combat, ids);
            SpireQoL.Sim.SimAdapter.AimOf(last, gameFight.Me, gameFight.Combat, ids);
        });
        Assert.True(perCall == 0, $"{perCall} bytes a read");
    }
}
