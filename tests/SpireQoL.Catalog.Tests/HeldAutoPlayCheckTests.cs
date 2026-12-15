using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check holds a play that auto-played cards its prediction doesn't follow (which ones was a roll: Havoc, Uproar, The Fool...) to the cards the game
/// shows it played (decision #738): each named as the simulation of the board names it (SimAdapter.MadeAutoPlaysOf: its id in your hand, its profiles, the
/// enemy it was aimed at), the play made again from the game's own board and objects with them held, so its outcome is the play as they went. A source
/// firing with no tab there is excused only where some outcome left set it off (a roll inside their plays), and reported where none did.
/// </summary>
[Collection(GameFightCollection.Name)]
public class HeldAutoPlayCheckTests
{
    private static Creature Enemy(GameFight gameFight)
    {
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        return enemy;
    }

    [Fact]
    public void HavocIsHeldToTheCardItPlayed()
    {
        // Havoc over a Strike and a Defend: shown, either (half each); held to the Defend the game played, its block alone.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var enemy = Enemy(gameFight);
        var havoc = gameFight.Add<Havoc>();
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        var defend = gameFight.Add<DefendIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(havoc, gameFight.Me, gameFight.Combat, ids, targetId: Who.None);
        SimEngine.ApplyPlayTo(start, play, out var shown, out _);
        Assert.Equal(2, shown.Count);
        var made = SimAdapter.MadeAutoPlaysOf(new (MegaCrit.Sts2.Core.Models.CardModel, Creature?)[] { (defend, null) }, ids);
        Assert.NotNull(made);
        Assert.NotEmpty(Assert.Single(made!).Profiles);
        SimEngine.ApplyPlayTo(start.WithMadeAutoPlays(made!), play, out var held, out _);
        var branch = Assert.Single(held);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(100, branch.Enemy(ids[enemy])!.Hp);
        Assert.Equal(5, branch.You.Block);
    }

    [Fact]
    public void UproarsAttackIsHeldToTheEnemyItWasAimedAt()
    {
        // Uproar at the first enemy, its draw pile's Strike at a random one: the game aimed it at the second.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var first = Enemy(gameFight);
        var second = Enemy(gameFight);
        var uproar = gameFight.Add<Uproar>();
        var strike = gameFight.Add<StrikeIronclad>(PileType.Draw);
        gameFight.Add<DefendIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(uproar, gameFight.Me, gameFight.Combat, ids, ids[first]);
        var made = SimAdapter.MadeAutoPlaysOf(new (MegaCrit.Sts2.Core.Models.CardModel, Creature?)[] { (strike, second) }, ids)!;
        Assert.Equal(ids[second], Assert.Single(made).Target);
        SimEngine.ApplyPlayTo(start.WithMadeAutoPlays(made), play, out var held, out _);
        var branch = Assert.Single(held);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(100 - 12, branch.Enemy(ids[first])!.Hp);
        Assert.Equal(100 - 6, branch.Enemy(ids[second])!.Hp);
    }

    [Fact]
    public void ACardTheSimulationNeverPlaysThereIsUnknown()
    {
        // The game shows a card the board doesn't have in its piles (made during the play): no profile names it, so no branch plays it.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        Enemy(gameFight);
        var havoc = gameFight.Add<Havoc>();
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(havoc, gameFight.Me, gameFight.Combat, ids, targetId: Who.None);
        var made = new[] { new SimMadeAutoPlay(HandId: 1, Array.Empty<string>(), Who.None) };
        SimEngine.ApplyPlayTo(start.WithMadeAutoPlays(made), play, out var held, out _);
        Assert.NotEmpty(held);
        Assert.All(held, branch => Assert.Equal(SimEngine.AutoPlayNotFollowed, branch.Unmodelled));
        Assert.Equal(Telemetry.SkipReason.AutoPlayNotFollowed, Diagnostics.ProcAudit.Unmodelled(SimEngine.AutoPlayNotFollowed));
    }

    /// <summary>
    /// A held prediction whose run's searches outlived the frame's wait (decision #880): its finisher, as CardPredictions.FinishAsPicked makes it, answers null
    /// while they run, its tabs once they're over (the prediction no longer pending), and at the last ask stops them and removes itself (still pending).
    /// </summary>
    private static (List<Cards.TabSpec> Tabs, Combat.CardPrediction Prediction) Running(CardModel card, Func<bool> over)
    {
        var prediction = new Combat.CardPrediction { Card = card, SimPending = true };
        var tabs = new List<Cards.TabSpec>();
        prediction.FinishLater = last =>
        {
            if (!over())
            {
                if (last) prediction.FinishLater = null;
                return null;
            }
            prediction.SimPending = false;
            prediction.FinishLater = null;
            return tabs;
        };
        return (new List<Cards.TabSpec>(), prediction);
    }

    [Fact]
    public void AHeldRunStillGoingIsWaitedForAndReadOnceItsOver()
    {
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        var over = false;
        (List<Cards.TabSpec> Tabs, Combat.CardPrediction Prediction)? held = Running(gameFight.Add<Havoc>(), () => over);
        var before = held.Value.Tabs;
        Assert.False(Diagnostics.ProcAudit.HeldReady(ref held, last: false));
        over = true;
        Assert.True(Diagnostics.ProcAudit.HeldReady(ref held, last: false));
        Assert.NotSame(before, held!.Value.Tabs);
        Assert.False(held.Value.Prediction.SimPending);
        Assert.Null(held.Value.Prediction.FinishLater);
    }

    [Fact]
    public void AHeldRunStillGoingAtTheLastAskIsCheckedAsPending()
    {
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        (List<Cards.TabSpec> Tabs, Combat.CardPrediction Prediction)? held = Running(gameFight.Add<Havoc>(), () => false);
        Assert.True(Diagnostics.ProcAudit.HeldReady(ref held, last: true));
        Assert.True(held!.Value.Prediction.SimPending);
        Assert.Null(held.Value.Prediction.FinishLater);
        // None made, or one finished at once: ready.
        (List<Cards.TabSpec> Tabs, Combat.CardPrediction Prediction)? none = null;
        Assert.True(Diagnostics.ProcAudit.HeldReady(ref none, last: false));
    }

    [Fact]
    public void AFiringWithNoTabIsExcusedOnlyWhereARollInsideTheirPlaysDecidedIt()
    {
        Assert.Equal(Diagnostics.ProcAudit.HeldFiring.Reported, Diagnostics.ProcAudit.FiredWithAutoPlaysHeld(someOutcomeSetItOff: false));
        Assert.Equal(Diagnostics.ProcAudit.HeldFiring.RollDecided, Diagnostics.ProcAudit.FiredWithAutoPlaysHeld(someOutcomeSetItOff: true));
        Assert.Equal(Diagnostics.ProcAudit.HeldFiring.Unchecked, Diagnostics.ProcAudit.FiredWithAutoPlaysHeld(someOutcomeSetItOff: null));
    }
}
