using SpireQoL.Procs.Programs;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Draws on a condition, read from each card's program and evaluated against the board (decision #182, ProgramEvaluator): the
/// condition holding and not, and a replay's later plays, on fights built from the game's objects. No card is named in the rule; these
/// are the cards whose conditions it was written from.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ConditionalDrawTests
{
    private static Creature Enemy(GameFight gameFight)
    {
        var enemy = gameFight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        return enemy;
    }

    /// <summary>A fight with five cards to draw, so no draw runs short.</summary>
    private static GameFight Fight()
    {
        var gameFight = new GameFight();
        for (var i = 0; i < 5; i++) gameFight.Add<DefendIronclad>(PileType.Draw);
        return gameFight;
    }

    private static void Impale(Creature enemy, Creature applier)
    {
        var impaled = (ImpaledPower)ModelDb.Power<ImpaledPower>().ToMutable();
        impaled.ApplyInternal(enemy, 1);
        impaled.Applier = applier;
    }

    [Fact]
    public void ImpatienceDrawsWithNoAttackInYourHand()
    {
        // Impatience.OnPlay: if no card in your hand is an Attack (itself, a Skill, has left it), draw Cards.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<Impatience>();
        gameFight.Add<DefendIronclad>();
        var cards = card.DynamicVars["Cards"].IntValue;
        Assert.Equal(cards, BoardCounts.CardsDrawn(card, handCount: 2));
        Assert.Equal(cards * 2, BoardCounts.CardsDrawnTotal(card, handCount: 2, plays: 2));
        gameFight.Add<StrikeIronclad>();
        Assert.Equal(0, BoardCounts.CardsDrawn(card, handCount: 3));
    }

    [Fact]
    public void RestlessnessDrawsOnlyAlone()
    {
        // Restlessness.OnPlay: if (!IsOnlyCardInHand) return; then a draw Cards times. The test's direction is kept.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<Restlessness>();
        Assert.Equal(card.DynamicVars["Cards"].IntValue, BoardCounts.CardsDrawn(card, handCount: 1));
        gameFight.Add<DefendIronclad>();
        Assert.Equal(0, BoardCounts.CardsDrawn(card, handCount: 2));
    }

    [Fact]
    public void FtlDrawsWhileFewerThanItsMaxPlaysHaveFinished()
    {
        // Ftl.CanDrawCard counts the plays finished this turn: a replay's earlier plays are finished plays, so with PlayMax 3 the
        // fourth play of four doesn't draw.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<Ftl>();
        Assert.Equal(card.DynamicVars["Cards"].IntValue * 3, BoardCounts.CardsDrawnTotal(card, handCount: 1, plays: 4));
    }

    [Fact]
    public void WrestDrawsOnceWhenYourArrowImpalesItsTarget()
    {
        // Wrest.OnPlay: if your arrow Impales the target, pull them all out (a while on the same test), then draw. A replay's later
        // play finds none of yours left.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<Wrest>();
        Assert.Equal(0, DrawnAt(gameFight, card, enemy, plays: 1));
        Impale(enemy, gameFight.Me.Creature);
        var cards = card.DynamicVars["Cards"].IntValue;
        Assert.Equal(cards, DrawnAt(gameFight, card, enemy, plays: 1));
        // A replay's later play finds none of your arrows left: its test is asked on the board the first play left (the simulator's own
        // test: StepActionTests.WrestDrawsOnlyOnThePlayThatFindsYourArrowsIn; this fight's Impaled holds no arrows to pull out).
        Assert.Equal(cards, BoardCounts.CardsDrawnTotal(card, handCount: 1, plays: 2));
    }

    [Fact]
    public void KiHopDrawsOnEveryPlayWhileAnotherArrowImpalesItsTarget()
    {
        // KiHop.OnPlay takes wasImpaled before its hit (anyone's arrow): one that isn't yours stays whatever you hit.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<KiHop>();
        Assert.Equal(0, BoardCounts.CardsDrawn(card, handCount: 1));
        Impale(enemy, enemy);
        var cards = card.DynamicVars["Cards"].IntValue;
        Assert.Equal(cards, BoardCounts.CardsDrawn(card, handCount: 1));
        Assert.Equal(cards * 2, DrawnAt(gameFight, card, enemy, plays: 2));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void KiHopsLaterPlayFollowsYourHitsOnYourArrow(int hitCounter, int drawingPlays)
    {
        // Your one arrow in it: the first play's hit counts your copy down through Impaled's read model (decision #479), pulling the arrow out at 0, so
        // with 1 hit left only the first of two plays draws; with 2 both do (issue #331).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<KiHop>();
        var impaled = (ImpaledPower)ModelDb.Power<ImpaledPower>().ToMutable();
        impaled.ApplyInternal(enemy, 1);
        impaled.Applier = gameFight.Me.Creature;
        impaled.AddArrow(new MegaCrit.Sts2.Core.Entities.FoolArrows.ArrowSlot(gameFight.Me));
        impaled.HitCounter = hitCounter;
        Assert.Equal(card.DynamicVars["Cards"].IntValue * drawingPlays, BoardCounts.CardsDrawnTotal(card, handCount: 1, plays: 2));
    }

    /// <summary>What the card's plays aimed at <paramref name="enemy"/> draw in its simulation (each play asking its test as it runs), the most over its outcomes.</summary>
    private static int DrawnAt(GameFight gameFight, CardModel card, Creature enemy, int plays)
    {
        for (var i = PileType.Draw.GetPile(gameFight.Me).Cards.Count; i < 10; i++) gameFight.Add<StrikeIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        SimEngine.ApplyPlayTo(start, SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, ids[enemy], plays: plays), out var branches, out _);
        return branches.Max(branch => branch.You.Drawn);
    }
}

/// <summary>
/// The evaluator never reads your draw pile's order (CLAUDE.md, "Only knowable information"): the first of two or more of its cards
/// is unknown; one card alone is the same whatever the order.
/// </summary>
[Collection(GameFightCollection.Name)]
public class DrawPileOrderTests
{
    [Fact]
    public void TheFirstOfYourDrawPileIsUnknownWhenMoreThanOneCouldBeFirst()
    {
        var gameFight = new GameFight();
        var first = gameFight.Add<StrikeIronclad>(PileType.Draw);
        Assert.False(Procs.Programs.ProgramEvaluator.OrderHidden(new object?[] { first }));
        var second = gameFight.Add<DefendIronclad>(PileType.Draw);
        Assert.True(Procs.Programs.ProgramEvaluator.OrderHidden(new object?[] { first, second }));
        // Cards in your hand: their order is on screen.
        var inHand = gameFight.Add<StrikeIronclad>();
        var alsoInHand = gameFight.Add<DefendIronclad>();
        Assert.False(Procs.Programs.ProgramEvaluator.OrderHidden(new object?[] { inHand, alsoInHand }));
    }
}
