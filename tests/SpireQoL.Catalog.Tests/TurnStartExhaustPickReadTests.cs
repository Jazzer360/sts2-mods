using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using UnknownStep = SpireQoL.Sim.UnknownStep;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A pick of a card from its owner's hand to exhaust, in a body only a projection runs (the players' next turn's start: decision #866), read from the
/// installed game's code: ToastyMittens.AfterPlayerTurnStart's CardSelectCmd.FromHand(choiceContext, player, new CardSelectorPrefs(prompt, 1), null, this),
/// then a loop of CardCmd.Exhaust(item), then its Strength. The pick and its exhaust change only what a projection leaves out (the hand, decision #306;
/// CardCmd, decision #308), so they're one UnknownStep a projection goes past, and the Strength after them reads as it would alone.
/// </summary>
public class TurnStartExhaustPickReadTests
{
    [Fact]
    public void ToastyMittensReadsWholeWithItsStrengthAfterAPickAProjectionGoesPast()
    {
        var reading = HookReader.Read(typeof(ToastyMittens), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.AfterPlayerTurnStart);
        var pick = Assert.Single(program.Steps.OfType<UnknownStep>());
        Assert.True(pick.ForecastIgnores, string.Join(" / ", program.Steps));
        var strength = Assert.Single(program.Steps.OfType<ApplyPowerStep>());
        Assert.Equal("StrengthPower", strength.Power);
        Assert.True(program.Steps.ToList().IndexOf(pick) < program.Steps.ToList().IndexOf(strength), "the pick is before the Strength");
    }
}
