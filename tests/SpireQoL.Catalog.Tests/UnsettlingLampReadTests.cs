using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Unsettling Lamp read from its code (decision #494): its BeforePowerAmountChanged keeps the card a power application names as its cardSource
/// (HookFact.PowerCardSource) where the power is a shown debuff for its amount on an enemy without Artifact applied by its owner, and keeps the power's
/// class (KeepPowerStep); its ModifyPowerAmountGivenMultiplicative doubles every debuff that card gives but one whose class a temporary power it doubled
/// applies inside (its HasDoubledTemporaryPowerSource, over the game's ITemporaryPower classes); its AfterCardPlayed of that card flashes and uses it up.
/// </summary>
public class UnsettlingLampReadTests
{
    [Fact]
    public void UnsettlingLampReadsWholeOnTheInstalledGame()
    {
        var reading = HookReader.Read(typeof(UnsettlingLamp), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Hooks.Where(hook => !hook.Read).Select(hook => $"{hook.Hook}: {hook.Gap}")));
        var bind = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.BeforePowerAmountChanged);
        Assert.Contains(bind.Steps, step => step is StoreFieldStep { Field: "TriggeringCard", Value: HookFactValue { Fact: HookFact.PowerCardSource } });
        var kept = Assert.Single(bind.Steps.OfType<KeepPowerStep>());
        Assert.Equal("DoubledPowers", kept.List);
        // The classes its HasDoubledTemporaryPowerSource tests: the game's temporary powers (Piercing Wail's Strength down among them).
        Assert.Contains(PowerId.PiercingWail.Name, kept.Read);
        var facts = bind.Steps.SelectMany(step => new ModelSpec(reading.Spec.Name, reading.Spec.Kind, new[] { new HookProgram(HookName.BeforePowerAmountChanged, new[] { step }) }).Values())
            .OfType<HookFactValue>().Select(fact => fact.Fact).ToHashSet();
        Assert.Superset(new HashSet<HookFact> { HookFact.PowerCardSource, HookFact.ApplierIsOwner, HookFact.SameSide, HookFact.PowerVisible, HookFact.PowerDebuffAtAmount, HookFact.CreatureHasPower }, facts);
        var doubles = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.ModifyPowerAmountGivenMultiplicative);
        Assert.NotNull(doubles.Returns);
        // Its term changing an amount is it acting (TermActs): its proc tab, a trigger.
        Assert.Equal(TabKind.Trigger, reading.Spec.Tab);
        Assert.True(reading.Spec.TermActs);
    }
}
