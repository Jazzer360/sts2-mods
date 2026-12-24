using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A property whose setter keeps the value given in its backing field and in one of its own values (DynamicVars), each as given and on no condition (Wuppy's
/// CurrentHp: decision #751): a store to it stores both, the same number, where it was a gap ("keeps what it's given ... in several fields").
/// </summary>
public class SetterMirrorReadTests
{
    [Fact]
    public void AStoreToAPropertyKeptInTwoPlacesStoresBoth()
    {
        var reading = HookReader.Read(typeof(MegaCrit.TestRelics.MirroredTally), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        // The value's store is what its BeforeCardPlayed reads (DynamicVars["Tally"]); the property's own, which no hook reads, is left out as any unread store.
        var store = Assert.Single(Assert.Single(reading.Spec.Hooks, program => program.Hook == HookName.AfterCardPlayed).Steps.OfType<StoreFieldStep>());
        Assert.Equal("Var.Tally", store.Field);
        Assert.Equal(3m, Assert.IsType<HookConstant>(store.Value).Value);
        var flash = Assert.IsType<FlashStep>(Assert.Single(Assert.Single(reading.Spec.Hooks, program => program.Hook == HookName.BeforeCardPlayed).Steps));
        Assert.Contains("Var.Tally", flash.When!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WuppysHpChangeReadsItsSetterAndStopsAtItsPet()
    {
        // Wuppy's AfterCurrentHpChanged (CurrentHp = CombatWuppy.CurrentHp): its setter reads now; what's left is its pet's HP, which no step reads (the pet's HP
        // is the simulator's own, SimPlayer.WuppyHp; the relic's counter only shows).
        var reading = HookReader.Read(typeof(MegaCrit.Sts2.Core.Models.Relics.Wuppy), RuntimeCode.Read);
        var gap = Assert.Single(reading.Hooks, hook => hook.Hook == nameof(HookName.AfterCurrentHpChanged)).ReviewedGap;
        Assert.NotNull(gap);
        Assert.DoesNotContain("setter", gap, StringComparison.Ordinal);
        Assert.Contains("CombatWuppy", gap, StringComparison.Ordinal);
    }
}
