using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The Queen's Chains of Binding on you (decision #891), on the game's own objects: its AfterCardDrawn puts Bound on the first cards you draw each turn, up
/// to its amount by the fight's log; its BeforeCardPlayed keeps that you played a Bound card, an auto-play too; and its ShouldPlay then refuses your other
/// Bound cards, so a Sly one you discard goes to your discard pile unplayed.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ChainsOfBindingTests
{
    private static GameFight Fight(int amount, bool boundCardPlayed)
    {
        var fight = new GameFight();
        fight.Me.PlayerCombatState!.Energy = 2;
        var queen = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(queen);
        queen.SetMaxHpInternal(200);
        queen.SetCurrentHpInternal(200);
        var chains = ModelDb.Power<ChainsOfBindingPower>().ToMutable();
        chains.ApplyInternal(fight.Me.Creature, amount);
        var data = typeof(PowerModel).GetField("_internalData", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chains)!;
        data.GetType().GetField("boundCardPlayed")!.SetValue(data, boundCardPlayed);
        return fight;
    }

    private static T Bind<T>(T card) where T : CardModel
    {
        card.AfflictInternal(ModelDb.Affliction<Bound>().ToMutable(), amount: 3);
        return card;
    }

    /// <summary>The fight's log as <paramref name="bound"/> cards of yours were given Bound this turn (CombatHistory.CardAfflicted), cleared after.</summary>
    private static void WithLogged(GameFight fight, int bound, Action check)
    {
        var log = GameFight.Log;
        log.Clear();
        try
        {
            for (var i = 0; i < bound; i++)
                log.Add(new CardAfflictedEntry(fight.Add<DefendSilent>(PileType.Exhaust), ModelDb.Affliction<Bound>().ToMutable(), fight.Combat.RoundNumber, fight.Combat.CurrentSide,
                    CombatManager.Instance.History, fight.Combat.Players));
            check();
        }
        finally { log.Clear(); }
    }

    private static List<SimState> After(GameFight fight, CardModel card)
    {
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        SimEngine.ApplyPlayTo(start, SimAdapter.Play(card, fight.Me, fight.Combat, ids, targetId: Who.None), out var branches, out var truncated);
        Assert.False(truncated);
        return branches;
    }

    [Fact]
    public void ABoundSlyCardDiscardedOnceABoundCardWasPlayedDoesntPlay()
    {
        // Issues #644 to #649, one play: Acrobatics+, Bound, after a Bound Strangle this turn, discarding a Bound Tactician+. The game refused the Tactician:
        // no energy back, no play counted (Intimidating Helmet's block).
        var fight = Fight(amount: 3, boundCardPlayed: true);
        WithLogged(fight, bound: 3, () =>
        {
            fight.Me.AddRelicInternal(ModelDb.Relic<IntimidatingHelmet>().ToMutable());
            var acrobatics = Bind(fight.Add<Acrobatics>(upgraded: true));
            Bind(fight.Add<Tactician>(upgraded: true));
            for (var i = 0; i < 6; i++) fight.Add<DefendSilent>(PileType.Draw);
            var branches = After(fight, acrobatics);
            Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
            Assert.All(branches, branch => Assert.Equal(1, branch.You.Energy));
            Assert.All(branches, branch => Assert.Equal(0, branch.You.Block));
            // Discarded, it's in your discard pile unplayed.
            Assert.All(branches, branch => Assert.Equal(1 + 4 - 1, branch.You.HandCount));
        });
    }

    [Fact]
    public void TheFirstBoundCardOfTheTurnPlaysEvenItself()
    {
        // No Bound card played yet and Acrobatics itself not Bound: the Tactician discarded plays (2 energy), and uses up the turn's one Bound card. With
        // Acrobatics Bound, playing it did (BeforeCardPlayed runs before its OnPlay), so the Tactician is refused.
        foreach (var bound in new[] { false, true })
        {
            var fight = Fight(amount: 3, boundCardPlayed: false);
            WithLogged(fight, bound: 3, () =>
            {
                var acrobatics = fight.Add<Acrobatics>();
                if (bound) Bind(acrobatics);
                Bind(fight.Add<Tactician>(upgraded: true));
                for (var i = 0; i < 6; i++) fight.Add<DefendSilent>(PileType.Draw);
                var branches = After(fight, acrobatics);
                Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
                Assert.Equal(bound ? new[] { 1 } : new[] { 1, 1 + 2 }, branches.Select(branch => branch.You.Energy).Distinct().Order());
            });
        }
    }

    [Theory]
    [InlineData(1, 0, false)] // the turn's first card given Bound: drawn, it's Bound, so discarded it's refused
    [InlineData(1, 1, true)] // the turn's one already given: drawn as it is, it plays
    public void ASlyCardDrawnWhileTheTurnsBoundIsntSpentIsBoundToo(int amount, int alreadyBound, bool plays)
    {
        var fight = Fight(amount, boundCardPlayed: true);
        WithLogged(fight, alreadyBound, () =>
        {
            var acrobatics = fight.Add<Acrobatics>();
            fight.Add<Tactician>(PileType.Draw, upgraded: true); // the only card there is to draw
            var branches = After(fight, acrobatics);
            Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
            Assert.Equal(plays ? 1 + 2 : 1, Assert.Single(branches).You.Energy);
        });
    }
}
