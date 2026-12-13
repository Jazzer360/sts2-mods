using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models.Cards;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What a card's CardCmd.AutoPlay plays, read from its code (decision #360: SimAdapter.CardAutoPlayOf): the pile, the way it takes the cards, its
/// filter, the fallback and whom each plays at, for every card that auto-plays cards of your piles; and a card you pick then played (Decisions,
/// Decisions) not read, so its play stays unknown (decision #188).
/// </summary>
[Collection(GameFightCollection.Name)]
public class CardAutoPlayReadTests
{
    private static SimAdapter.CardAutoPlayRead? Read<T>() where T : MegaCrit.Sts2.Core.Models.CardModel
    {
        GameModels.EnsureLoaded();
        var reads = SimAdapter.CardAutoPlaysOf(typeof(T));
        return reads.Count == 0 ? null : Assert.Single(reads).Read;
    }

    [Fact]
    public void EachReadsItsPileWayAndTarget()
    {
        Assert.Equal((SimPile.Draw, AutoPlayWay.Random, false), Facts(Read<Uproar>()));
        Assert.Equal((SimPile.Draw, AutoPlayWay.Random, false), Facts(Read<Catastrophe>())); // its card a local its loop sets each round (decision #368)
        Assert.Equal((SimPile.Discard, AutoPlayWay.Shuffled, false), Facts(Read<BeatDown>())); // its two AutoPlays (aimed or not): one read
        Assert.Equal((SimPile.Hand, AutoPlayWay.Random, false), Facts(Read<TheFool>()));
        Assert.Equal((SimPile.Hand, AutoPlayWay.Each, false), Facts(Read<ChoChorus>()));
        Assert.Equal((SimPile.Exhaust, AutoPlayWay.Each, false), Facts(Read<Eidolon>()));
        Assert.Equal((SimPile.Exhaust, AutoPlayWay.Each, true), Facts(Read<KnifeTrap>()));
    }

    private static (SimPile, AutoPlayWay, bool) Facts(SimAdapter.CardAutoPlayRead? read)
    {
        Assert.NotNull(read);
        return (read.Pile, read.Way, read.AtTarget);
    }

    [Fact]
    public void UproarFallsBackOnAnyAttack()
    {
        var read = Read<Uproar>()!;
        Assert.NotNull(read.Filter);
        Assert.NotNull(read.Fallback);
        Assert.NotEqual(read.Filter!.ToString(), read.Fallback!.ToString());
    }

    [Fact]
    public void KnifeTrapUpgradesEachShivFirst()
    {
        GameModels.EnsureLoaded();
        var (_, _, command, upgrade) = Assert.Single(SimAdapter.CardAutoPlaysOf(typeof(KnifeTrap)));
        Assert.NotNull(upgrade);
        // Its upgrade is the auto-play's own (AutoPlayCardsAction.Upgraded), not an upgrade of the exhaust pile.
        Assert.Equal(SimAdapter.UpgradeTarget.AutoPlayed, SimAdapter.UpgradeTargetOf(upgrade!, CardPrograms.Of(typeof(KnifeTrap)))?.Target);
        Assert.Same(command, SimAdapter.UpgradedByAutoPlay(upgrade!, CardPrograms.Of(typeof(KnifeTrap))));
    }

    [Fact]
    public void APickThenPlayedIsntRead()
    {
        GameModels.EnsureLoaded();
        var program = CardPrograms.Of(typeof(DecisionsDecisions));
        var command = program.All().OfType<CommandStep>().Single(step => step.Command.FullName == "CardCmd.AutoPlay");
        Assert.Null(SimAdapter.CardAutoPlayOf(command, program));
        Assert.Contains("decision #188", SimAdapter.AutoPlayNotRead(command));
    }

    [Fact]
    public void UproarPlaysAnAttackOfYourDrawPile()
    {
        // The board: Uproar in hand, a Strike and two Defends to draw. Its play: its attack, then the Strike at the enemy (the only Attack there).
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        var uproar = gameFight.Add<Uproar>();
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        gameFight.Add<DefendIronclad>(PileType.Draw);
        gameFight.Add<DefendIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(uproar, gameFight.Me, gameFight.Combat, ids, ids[enemy]);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        var branch = Assert.Single(branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(100 - 12 - 6, branch.Enemy(ids[enemy])!.Hp);
        Assert.Equal(2, branch.You.Draw!.Count);
        // Uproar's own 2 spent; the Strike it plays costs nothing (CardCmd.AutoPlay spends no resources: decision #361).
        Assert.Equal(1, branch.You.Energy);
    }

    [Fact]
    public void ACopyThatPlaysItselfFromYourExhaustPileLeavesTheListKnifeTrapReads()
    {
        // The board: Knife Trap in hand, Howl from Beyond and a Shiv in your exhaust pile. The list Knife Trap reads holds Howl from Beyond as the one
        // unlisted profile, as its own profile says it is there (decision #743), and as your turn ends it plays itself out of the pile: the list is the Shiv
        // alone, as the pile is. Before: the list kept Howl from Beyond, a card ahead of the pile's count.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        gameFight.Add<KnifeTrap>();
        gameFight.Add<HowlFromBeyond>(PileType.Exhaust);
        gameFight.Add<Shiv>(PileType.Exhaust);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out _);
        var listed = start.You.ExhaustCards!.Cards.Select(card => card.Listed).ToList();
        Assert.Equal(2, listed.Count);
        Assert.Same(SimDrawCard.UnlistedExhausted, listed[0]);
        // The copy is that card of the list, with its own profile (decision #746), not held apart.
        Assert.Same(SimDrawCard.UnlistedExhausted, start.You.ExhaustCards.Cards[0].Pile!.Exhausted);
        Assert.Null(start.You.Copies);
        var branch = Assert.Single(SimEngine.Run(start).Branches);
        Assert.Equal(1, branch.AutoPlayed);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(listed[1].Key, Assert.Single(branch.You.ExhaustCards!.Cards).Listed.Key);
    }

    [Fact]
    public void ACardHavocExhaustedUnplayedIsExhaustedAgainWhenEidolonPlaysIt()
    {
        // The board: Eidolon in hand, two Defys (Ethereal) in your exhaust pile, the second one Havoc exhausted unplayed: its ExhaustOnNextPlay is still set
        // (CardModel.MoveToResultPileWithoutPlaying doesn't clear it, both branches). Eidolon plays both: the first goes to your discard pile, the second is
        // exhausted again (GetResultLocationForCardPlay reads the flag), then Eidolon exhausts itself. Before: the two were one profile, played alike.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        var eidolon = gameFight.Add<Eidolon>();
        gameFight.Add<Defy>(PileType.Exhaust);
        gameFight.Add<Defy>(PileType.Exhaust).ExhaustOnNextPlay = true;
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var listed = start.You.ExhaustCards!.Cards;
        Assert.Equal(2, listed.Count);
        Assert.NotEqual(listed[0].Listed.Key, listed[1].Listed.Key);
        var play = SimAdapter.Play(eidolon, gameFight.Me, gameFight.Combat, ids, Who.None);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        var branch = Assert.Single(branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(2, branch.You.ExhaustPile);
        Assert.Equal(1, branch.You.Draw!.DiscardCount);
        Assert.Equal(12, branch.You.Block);
    }

    [Fact]
    public void AMakeItSoYourWholeHandTakesJoinsEidolonsListAsWhatItIsThere()
    {
        // The board: Eidolon, Make It So and Fiend Fire in hand, an enemy. Eidolon reads your exhaust pile whole, so the adapter gives the followed Make It
        // So in your hand its exhausted profile (decision #735), and Fiend Fire's take of your whole hand lists it as that (decision #746), never as a card
        // whose profile there isn't read (SimExhaustedCard.UnreadListed, which makes Eidolon's read `?`): round 199's question, on the game's own board.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        gameFight.Add<Eidolon>();
        gameFight.Add<MakeItSo>();
        var fiendFire = gameFight.Add<FiendFire>();
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        Assert.True(start.You.ExhaustCards!.Whole);
        var copy = Assert.Single(start.You.Copies!, followed => followed.Pile == SimCopyPile.Hand).Card;
        var exhausted = copy.Exhausted;
        Assert.NotNull(exhausted);
        Assert.NotSame(SimExhaustedCard.UnreadListed, exhausted);
        var play = SimAdapter.Play(fiendFire, gameFight.Me, gameFight.Combat, ids, ids[enemy]);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        Assert.NotEmpty(branches);
        foreach (var branch in branches)
        {
            var listed = Assert.Single(branch.You.ExhaustCards!.Cards, card => ReferenceEquals(card.Pile, copy));
            Assert.Same(exhausted, listed.Listed);
        }
    }

    [Fact]
    public void CatastrophePlaysARandomCardOfYourDrawPileEachRound()
    {
        // The board: Catastrophe in hand (2 cards), a Strike and a Defend to draw. Each round picks again from what's left: both are played, in either
        // order, so every branch has the enemy at 100 - 6, you at 5 block, and the draw pile empty.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        var enemy = gameFight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        var catastrophe = gameFight.Add<Catastrophe>();
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        gameFight.Add<DefendIronclad>(PileType.Draw);
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(catastrophe, gameFight.Me, gameFight.Combat, ids, targetId: Who.None);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        Assert.NotEmpty(branches);
        Assert.All(branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(100 - 6, branch.Enemy(ids[enemy])!.Hp);
            Assert.Equal(5, branch.You.Block);
            Assert.Equal(0, branch.You.Draw!.Count);
        });
    }
}
