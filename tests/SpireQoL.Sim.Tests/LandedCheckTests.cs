using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The intent check's projection held to what its move dealt (decision #610): the hits the Intent Forecast showed as they land, a turn before, against
/// the game's hits on you in that turn's window, each read before your block (CreatureCmd's DamageResult: BlockedDamage plus beta's IntendedHpLoss, or
/// main's HP lost and overkill where nothing could change the HP a hit takes).
/// </summary>
public class LandedCheckTests
{
    [Fact]
    public void BetaReadsAHitBeforeBlockFromWhatItMeantForYourHp()
    {
        // 12 into 5 block: 5 blocked, 7 meant for your HP; Tungsten Rod took 1 of it (6 lost): still 12 before block.
        Assert.Equal(12, LandedCheck.BeforeBlock(blocked: 5, intendedHpLoss: 7, hpLost: 6, overkill: 0, hpLossChanged: true));
        // Buffer stopped all of it.
        Assert.Equal(12, LandedCheck.BeforeBlock(blocked: 5, intendedHpLoss: 7, hpLost: 0, overkill: 0, hpLossChanged: true));
    }

    [Fact]
    public void MainReadsItFromTheHpLostWhereNothingChangesIt()
    {
        Assert.Equal(12, LandedCheck.BeforeBlock(blocked: 5, intendedHpLoss: null, hpLost: 7, overkill: 0, hpLossChanged: false));
        // A hit that kills you takes only the HP you had left: the rest is its overkill.
        Assert.Equal(12, LandedCheck.BeforeBlock(blocked: 0, intendedHpLoss: null, hpLost: 4, overkill: 8, hpLossChanged: false));
        // Something could have changed the HP it took (Tungsten Rod, Intangible, Buffer): main can't tell it back.
        Assert.Null(LandedCheck.BeforeBlock(blocked: 5, intendedHpLoss: null, hpLost: 6, overkill: 0, hpLossChanged: true));
    }

    [Fact]
    public void TheHitsShownAsTheyLandMustBeTheHitsItDealt()
    {
        Assert.Null(LandedCheck.Differs(shown: new[] { 6, 6 }, dealt: new[] { 6, 6 }));
        Assert.Equal("hit 2: 6 shown, 8 landed", LandedCheck.Differs(shown: new[] { 6, 6 }, dealt: new[] { 6, 8 }));
        Assert.Equal("2 hit(s) shown, 3 landed", LandedCheck.Differs(shown: new[] { 6, 6 }, dealt: new[] { 6, 6, 6 }));
        // A move shown hitting you for nothing that hit you.
        Assert.Equal("0 hit(s) shown, 1 landed", LandedCheck.Differs(shown: Array.Empty<int>(), dealt: new[] { 9 }));
    }
}
