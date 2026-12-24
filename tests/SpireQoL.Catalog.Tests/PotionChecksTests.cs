using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Features;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>Potions drunk within a second of each other are each checked, and each held to its own flashes (decision #901: PotionChecks).</summary>
[Collection(GameFightCollection.Name)]
public class PotionChecksTests
{
    private static readonly RelicModel Relic = Model(static () => ModelDb.Relic<ReptileTrinket>());
    private static readonly PotionModel First = Model(static () => ModelDb.Potion<FirePotion>()), Second = Model(static () => ModelDb.Potion<BlockPotion>());

    private static T Model<T>(Func<T> found)
    {
        GameModels.EnsureLoaded();
        return found();
    }

    private static Dictionary<RelicModel, int> Flashes(int count) => new(ReferenceEqualityComparer.Instance) { [Relic] = count };

    private static PotionChecks.Check Of(PotionModel potion, int flashes) => new(potion, Tabs: new List<string>(), Flashes(flashes));

    private static void Frames(PotionChecks checks, int count)
    {
        for (var i = 0; i < count; i++) checks.Wait();
    }

    [Fact]
    public void ASecondPotionWithinTheSecondLeavesTheFirstItsCheck()
    {
        var checks = new PotionChecks();
        checks.Add(Of(First, flashes: 0));
        Frames(checks, count: 30);
        checks.Add(Of(Second, flashes: 1));
        Assert.Null(checks.Due());
        Frames(checks, count: PotionChecks.Frames - 30);
        Assert.Same(First, checks.Due()?.Potion);
        Assert.Null(checks.Due());
        Frames(checks, count: 30);
        Assert.Same(Second, checks.Due()?.Potion);
        Assert.Null(checks.Due());
    }

    [Fact]
    public void WhatTheNextPotionSetsOffIsntTheFirstOnes()
    {
        // The first set nothing off; the second's use began with no flash yet, then the relic flashed once.
        var checks = new PotionChecks();
        checks.Add(Of(First, flashes: 0));
        checks.NextBegins(Flashes(0));
        checks.NextBegins(Flashes(1)); // a third's: the first's ended at the second's
        checks.Add(Of(Second, flashes: 0));
        Frames(checks, PotionChecks.Frames);
        Assert.False(checks.Due()!.Flashed(Relic, now: 1));
        Assert.True(checks.Due()!.Flashed(Relic, now: 1));
    }

    [Fact]
    public void AFlashBeforeTheNextPotionIsTheFirstOnes()
    {
        var checks = new PotionChecks();
        checks.Add(Of(First, flashes: 2));
        checks.NextBegins(Flashes(3));
        Frames(checks, PotionChecks.Frames);
        Assert.True(checks.Due()!.Flashed(Relic, now: 9));
        checks.Add(Of(First, flashes: 3));
        Frames(checks, PotionChecks.Frames);
        Assert.True(checks.Due()!.Flashed(Relic, now: 4)); // none after it: up to now
    }
}
