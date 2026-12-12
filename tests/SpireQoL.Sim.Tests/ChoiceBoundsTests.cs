using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The least and the most of a sum over branches where the player picks among some of them (SimOutcome.ChoiceBounds, decision #437): each
/// option's branches summed on their own, the option that gives the least (or the most) taken, times the options. Branches here are a low and a
/// high amount with the picks they made, as a chance's known-and-happens weight and its possible weight are.
/// </summary>
public class ChoiceBoundsTests
{
    private sealed record Branch(double Low, double High, params SimChoice[] Choices);

    private static (double Low, double High) Bounds(params Branch[] branches) =>
        SimOutcome.ChoiceBounds(branches, branch => branch.Choices, branch => branch.Low, branch => branch.High);

    private static SimChoice Pick(long point, int option, int options) => new(point, option, options);

    [Fact]
    public void WithNoPickEachBoundIsItsSum()
    {
        var (least, most) = Bounds(new Branch(Low: 0.25, High: 0.5), new Branch(Low: 0.125, High: 0.25));
        Assert.Equal(0.375, least, precision: 9);
        Assert.Equal(0.75, most, precision: 9);
    }

    [Fact]
    public void APickTakesItsWorstOptionForTheLeastAndItsBestForTheMost()
    {
        // Two options, each holding half the pick's weight: one where it happens (0.5), one where it doesn't (0).
        var (least, most) = Bounds(new Branch(Low: 0.5, High: 0.5, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0, High: 0, Pick(point: 1, option: 1, options: 2)));
        Assert.Equal(0, least, precision: 9);
        Assert.Equal(1, most, precision: 9);
    }

    [Fact]
    public void AnOptionIsTakenForAllItsShareTimesTheOptions()
    {
        // Three options of a third each: picking the second always gives 3 × 0.2.
        var (least, most) = Bounds(new Branch(Low: 0.3, High: 0.3, Pick(point: 1, option: 0, options: 3)),
            new Branch(Low: 0.2, High: 0.2, Pick(point: 1, option: 1, options: 3)),
            new Branch(Low: 0.25, High: 0.25, Pick(point: 1, option: 2, options: 3)));
        Assert.Equal(0.6, least, precision: 9);
        Assert.Equal(0.9, most, precision: 9);
    }

    [Fact]
    public void AnOptionsBranchesAreSummedBeforeTheOptionsAreCompared()
    {
        // The first option's two branches give 0.2 + 0.15 = 0.35 in all, more than the second's 0.3, though each is less.
        var (least, most) = Bounds(new Branch(Low: 0.2, High: 0.2, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0.15, High: 0.15, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0.3, High: 0.3, Pick(point: 1, option: 1, options: 2)));
        Assert.Equal(0.6, least, precision: 9);
        Assert.Equal(0.7, most, precision: 9);
    }

    [Fact]
    public void TheLeastAndTheMostMayComeFromDifferentOptions()
    {
        // The first option's low is the least, the second option's high the most: each bound takes its own option, not one shared.
        var (least, most) = Bounds(new Branch(Low: 0.1, High: 0.3, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0.2, High: 0.45, Pick(point: 1, option: 1, options: 2)));
        Assert.Equal(0.2, least, precision: 9);
        Assert.Equal(0.9, most, precision: 9);
    }

    [Fact]
    public void BranchesWithNoPickAddWhatTheyHoldBesideAPick()
    {
        // A roll's first half makes no pick (0.25 known, 0.5 possible); its second half picks between 0.1 and 0.2 of a quarter each.
        var (least, most) = Bounds(new Branch(Low: 0.25, High: 0.5),
            new Branch(Low: 0.1, High: 0.1, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0.2, High: 0.2, Pick(point: 1, option: 1, options: 2)));
        Assert.Equal(0.25 + 0.2, least, precision: 9);
        Assert.Equal(0.5 + 0.4, most, precision: 9);
    }

    [Fact]
    public void PicksAtDifferentPointsAreEachBoundedAndAdded()
    {
        // A roll then a pick on each side of it, at points of their own: each pick's worst (and best) option, added.
        var (least, most) = Bounds(new Branch(Low: 0.1, High: 0.1, Pick(point: 1, option: 0, options: 2)),
            new Branch(Low: 0.15, High: 0.15, Pick(point: 1, option: 1, options: 2)),
            new Branch(Low: 0.05, High: 0.05, Pick(point: 2, option: 0, options: 2)),
            new Branch(Low: 0.2, High: 0.2, Pick(point: 2, option: 1, options: 2)));
        Assert.Equal(2 * 0.1 + 2 * 0.05, least, precision: 9);
        Assert.Equal(2 * 0.15 + 2 * 0.2, most, precision: 9);
    }

    [Fact]
    public void APickAfterAPickIsBoundedInsideItsOption()
    {
        // The first option leads to a second pick (0.05 or 0.2 of a quarter each); the second option holds 0.15 of a half.
        var first = Pick(point: 1, option: 0, options: 2);
        var (least, most) = Bounds(new Branch(Low: 0.05, High: 0.05, first, Pick(point: 2, option: 0, options: 2)),
            new Branch(Low: 0.2, High: 0.2, first, Pick(point: 2, option: 1, options: 2)),
            new Branch(Low: 0.15, High: 0.15, Pick(point: 1, option: 1, options: 2)));
        // The first option is at least 2 × 0.05 and at most 2 × 0.2 of its half; the pick before takes 2 × the least (0.1) and 2 × the most (0.4).
        Assert.Equal(2 * Math.Min(2 * 0.05, 0.15), least, precision: 9);
        Assert.Equal(2 * Math.Max(2 * 0.2, 0.15), most, precision: 9);
    }
}
