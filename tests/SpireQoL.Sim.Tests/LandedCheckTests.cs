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

    /// <summary>A pass's first way sending a hit on someone else back unchanged (`if (target != base.Owner) return amount;`), then its change.</summary>
    private static HookProgram OwnersPass(HookName hook, HookFact guard, HookValue change) => new(hook, Array.Empty<HookStep>())
    {
        Returns = new HookWays(new[]
        {
            new HookWay(new HookNot(new HookTest("guard", new HookFactValue(guard))), new HookFactValue(HookFact.HpLostSoFar)),
            new HookWay(new HookTest("zero", new HookMath(HookOperation.Equal, new HookFactValue(HookFact.HpLostSoFar), new HookConstant(0m))), new HookFactValue(HookFact.HpLostSoFar)),
            new HookWay(new HookConstant(1m), change),
        }),
    };

    [Fact]
    public void MainKeepsTheCheckWhereTheFightsHpLossPassesCantActOnAHitOnYou()
    {
        // Decision #611. Hardened Shell's pass (ModifyHpLostBeforeOstyLate) caps only a hit on its owner: on an enemy, a hit on you is read.
        var hardenedShell = HpLossReaches.Of(new[] { OwnersPass(HookName.ModifyHpLostBeforeOstyLate, HookFact.TargetIsOwner,
            new HookMath(HookOperation.Min, new HookFactValue(HookFact.HpLostSoFar), new HookFactValue(HookFact.Amount))) });
        Assert.Equal(HpLossReach.ItsOwner, hardenedShell);
        Assert.False(LandedCheck.ActsOnAHitOnYou(hardenedShell, ownedByYou: false, ownedByAnEnemy: true));
        // The same pass on you (Buffer, Tungsten Rod): the hit's HP can't be read back on main.
        Assert.True(LandedCheck.ActsOnAHitOnYou(hardenedShell, ownedByYou: true, ownedByAnEnemy: false));
        Assert.Null(LandedCheck.BeforeBlock(blocked: 5, intendedHpLoss: null, hpLost: 6, overkill: 0, hpLossChanged: true));
        // The Boot's: only the hits its owner (or their pet) deals, so yours never acts on an enemy's hit.
        var boot = HpLossReaches.Of(new[] { OwnersPass(HookName.ModifyHpLostAfterOstyLate, HookFact.DealerIsOwner, new HookConstant(5m)) });
        Assert.Equal(HpLossReach.ItsOwnersHits, boot);
        Assert.False(LandedCheck.ActsOnAHitOnYou(boot, ownedByYou: true, ownedByAnEnemy: false));
        // A pass with no owner test acts on any hit; one that changes nothing on none.
        var anyone = HpLossReaches.Of(new[] { new HookProgram(HookName.ModifyHpLostAfterOsty, Array.Empty<HookStep>()) { Returns = new HookConstant(1m) } });
        Assert.Equal(HpLossReach.Anyone, anyone);
        Assert.True(LandedCheck.ActsOnAHitOnYou(anyone, ownedByYou: false, ownedByAnEnemy: true));
        var none = HpLossReaches.Of(new[] { new HookProgram(HookName.ModifyHpLostAfterOsty, Array.Empty<HookStep>()) { Returns = new HookFactValue(HookFact.HpLostSoFar) } });
        Assert.Equal(HpLossReach.None, none);
        // Two passes kept to different owners' hits: either could act.
        Assert.Equal(HpLossReach.Anyone, HpLossReaches.Of(new[]
        {
            OwnersPass(HookName.ModifyHpLostAfterOsty, HookFact.TargetIsOwner, new HookConstant(1m)),
            OwnersPass(HookName.ModifyHpLostAfterOstyLate, HookFact.DealerIsOwner, new HookConstant(5m)),
        }));
    }

    [Fact]
    public void BetaReadsAHitOstyTookPartOfFromItsShare()
    {
        // Decision #612. 12 into your 5 block, Osty took the 7 past it (Die For You: after block); your own result meant only Osty's overkill for your HP.
        Assert.Equal(12, LandedCheck.BeforeBlockWithShares(blocked: 5, intendedHpLoss: 0, new[] { new LandedCheck.Share(LandedCheck.ShareWay.AfterBlock, IntendedHpLoss: 7) }));
        // Osty had 4 HP: its 3 overkill went on to you, still 12 before your block.
        Assert.Equal(12, LandedCheck.BeforeBlockWithShares(blocked: 5, intendedHpLoss: 3, new[] { new LandedCheck.Share(LandedCheck.ShareWay.AfterBlock, IntendedHpLoss: 7) }));
        // No share: your block and your HP's.
        Assert.Equal(12, LandedCheck.BeforeBlockWithShares(blocked: 5, intendedHpLoss: 7, Array.Empty<LandedCheck.Share>()));
    }

    [Fact]
    public void BetaReadsAHitWuppyTookBeforeYourBlockAsTheWholeHit()
    {
        // Wuppy's Loyalty takes it before your block: its IntendedHpLoss is the whole 12; its 2 overkill met your block.
        Assert.Equal(12, LandedCheck.BeforeBlockWithShares(blocked: 2, intendedHpLoss: 0, new[] { new LandedCheck.Share(LandedCheck.ShareWay.BeforeBlock, IntendedHpLoss: 12) }));
        // Wuppy, then Osty past your block: still Wuppy's whole hit.
        Assert.Equal(12, LandedCheck.BeforeBlockWithShares(blocked: 2, intendedHpLoss: 0, new[]
        {
            new LandedCheck.Share(LandedCheck.ShareWay.BeforeBlock, IntendedHpLoss: 12), new LandedCheck.Share(LandedCheck.ShareWay.AfterBlock, IntendedHpLoss: 3),
        }));
        // A share whose redirect hook can't be told, or two of a kind: unknown, the check skipped.
        Assert.Null(LandedCheck.BeforeBlockWithShares(blocked: 5, intendedHpLoss: 0, new[] { new LandedCheck.Share(LandedCheck.ShareWay.Unknown, IntendedHpLoss: 7) }));
        Assert.Null(LandedCheck.BeforeBlockWithShares(blocked: 5, intendedHpLoss: 0, new[]
        {
            new LandedCheck.Share(LandedCheck.ShareWay.AfterBlock, IntendedHpLoss: 7), new LandedCheck.Share(LandedCheck.ShareWay.AfterBlock, IntendedHpLoss: 7),
        }));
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
