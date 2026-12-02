using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The affliction loops read from their code (decision #478): HexPower's and RingingPower's AfterApplied, a loop over every card of their owner's with no
/// affliction (Hex's through its own Afflict method), read as afflicting every card (AfflictCardsStep with no type); TangledPower's AfterApplied, a Where of
/// their Attacks with no test of an affliction (Entangled can't stack, so CardCmd.Afflict's CanAfflict refuses a card with one), and its AfterRemoved, a
/// Where of the Entangled ones each cleared. Ringing and Tangled read whole; a board with Tangled has its hand's costs known.
/// </summary>
[Collection(GameFightCollection.Name)]
public class AfflictionLoopReadTests
{
    private static HookProgram ProgramOf(Type type, HookName hook) =>
        HookReader.Read(type, RuntimeCode.Read).Spec.Hooks.Single(program => program.Hook == hook);

    [Theory]
    [InlineData(typeof(HexPower), SimAffliction.Hexed, null)]
    [InlineData(typeof(RingingPower), SimAffliction.Ringing, null)]
    [InlineData(typeof(TangledPower), SimAffliction.Entangled, SimCardType.Attack)]
    public void AfterAppliedAfflictsItsOwnersCards(Type type, SimAffliction affliction, SimCardType? cardType)
    {
        GameModels.EnsureLoaded();
        var step = Assert.IsType<AfflictCardsStep>(Assert.Single(ProgramOf(type, HookName.AfterApplied).Steps));
        Assert.Equal(affliction, step.Affliction);
        Assert.Equal(cardType, step.Type);
    }

    [Fact]
    public void TangledsAfterRemovedTakesEntangledOff()
    {
        GameModels.EnsureLoaded();
        var step = Assert.IsType<ClearAfflictionsStep>(Assert.Single(ProgramOf(typeof(TangledPower), HookName.AfterRemoved).Steps));
        Assert.Equal(SimAffliction.Entangled, step.Affliction);
    }

    [Theory]
    [InlineData(typeof(RingingPower))]
    [InlineData(typeof(TangledPower))]
    public void ReadsWhole(Type type)
    {
        GameModels.EnsureLoaded();
        var reading = HookReader.Read(type, RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
    }

    [Fact]
    public void ABoardWithTangledHasItsHandsCostsKnown()
    {
        // Tangled's TryModifyEnergyCostInCombat runs now: its board's hand costs are the simulator's (an Entangled Strike costs 1 more), not unknown.
        var fight = new GameFight();
        var strike = fight.Add<StrikeIronclad>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        ModelDb.Power<TangledPower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 1);
        strike.AfflictInternal(ModelDb.Affliction<MegaCrit.Sts2.Core.Models.Afflictions.Entangled>().ToMutable(), amount: 1);
        Assert.Null(SimAdapter.CostPassesNotRun(fight.Combat));
        var start = SimAdapter.Build(fight.Me, fight.Combat, out _);
        Assert.Null(start.CostsUnknown);
        Assert.Equal(2, SimEngine.LiveCost(start, Who.You, cost: 1, SimReaders.CostedFacts(strike)));
    }
}
