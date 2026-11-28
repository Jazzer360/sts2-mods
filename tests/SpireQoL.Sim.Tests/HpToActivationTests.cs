using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Relic Counters' HP to activation rows (decision #433, the owner's rules of 2026-11-28): Red Skull's always, Meat on the Bone's only while the trade
/// pays, each active at or below its threshold, the threshold and the heal read from each relic's code.
/// </summary>
public class HpToActivationTests
{
    [Fact]
    public void RedSkullsThresholdIsItsCodesOnYourMaxHpAsItStands()
    {
        // RedSkull.ModifyStrengthIfNecessary: above it while CurrentHp > MaxHp × HpThreshold / 100 (HookOutcomes.LowHpBound): 20.5 of 41, so 20.
        var state = new SimState { You = { Hp = 30, MaxHp = 41, Relics = RelicSet.Empty.With(RelicId.RedSkull, amount: 0) } };
        var read = Assert.IsType<ReadModel>(SimModels.Get(RelicId.RedSkull.Name));
        Assert.Equal(20, read.LowHpThreshold(state, Who.You));
        state.You.MaxHp = 80;
        Assert.Equal(40, read.LowHpThreshold(state, Who.You));
        Assert.Null(read.LowHpThreshold(state, Who.Teammate(teammateIndex: 0)));
        Assert.Null(Assert.IsType<ReadModel>(SimModels.Get(RelicId.ArtOfWar.Name)).LowHpThreshold(state, Who.You));
    }

    [Fact]
    public void RedSkullsRowAlwaysShowsTheHpLeftToLoseOrThatItsActive()
    {
        Assert.Equal(new HpToActivation.Row(ToLose: 12, Active: false, Label: "lose 12 HP"), HpToActivation.Strength(hp: 32, threshold: 20));
        Assert.Equal(new HpToActivation.Row(ToLose: 1, Active: false, Label: "lose 1 HP"), HpToActivation.Strength(hp: 21, threshold: 20));
        Assert.Equal(new HpToActivation.Row(ToLose: 0, Active: true, Label: "active"), HpToActivation.Strength(hp: 20, threshold: 20));
        Assert.True(HpToActivation.Strength(hp: 5, threshold: 20).Active);
    }

    [Fact]
    public void MeatOnTheBonesThresholdRoundsAsItsCodeDoes()
    {
        // MeatOnTheBone.WillHealOnCombatFinished: (int)(MaxHp × (HpThreshold / 100)), at or below it: 75 × 50 / 100 = 37.5, so 37 (37 heals, 38 doesn't).
        Assert.Equal(37, HpToActivation.HealThreshold(maxHp: 75, hpThresholdPercent: 50m));
        Assert.Equal(40, HpToActivation.HealThreshold(maxHp: 80, hpThresholdPercent: 50m));
    }

    [Fact]
    public void MeatOnTheBonesRowShowsOnlyWhileTheTradePays()
    {
        // 80 max HP, threshold 40, heal 12. At 51: losing 11 to 40 and healing 12 ends the fight on 52, above 51: shown.
        Assert.Equal(new HpToActivation.Row(ToLose: 11, Active: false, Label: "lose 11 HP: heals 12"), HpToActivation.Heal(hp: 51, maxHp: 80, threshold: 40, heal: 12));
        // At 52 it ends on 52: no better than now, no row; at 60 worse.
        Assert.Null(HpToActivation.Heal(hp: 52, maxHp: 80, threshold: 40, heal: 12));
        Assert.Null(HpToActivation.Heal(hp: 60, maxHp: 80, threshold: 40, heal: 12));
        // The heal stops at your max HP: 50 max, threshold 25, heal 30 ends on 50, so at 49 it pays (by 1), at 50 it doesn't.
        Assert.Equal(24, HpToActivation.Heal(hp: 49, maxHp: 50, threshold: 25, heal: 30)!.Value.ToLose);
        Assert.Null(HpToActivation.Heal(hp: 50, maxHp: 50, threshold: 25, heal: 30));
        // At or below the threshold it will heal: active.
        Assert.Equal(new HpToActivation.Row(ToLose: 0, Active: true, Label: "heals 12"), HpToActivation.Heal(hp: 40, maxHp: 80, threshold: 40, heal: 12));
        Assert.True(HpToActivation.Heal(hp: 3, maxHp: 80, threshold: 40, heal: 12)!.Value.Active);
    }
}
