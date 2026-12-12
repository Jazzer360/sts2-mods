using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The readers of a simulation's weights hold a pick of yours as a pick, never a roll (decision #446): the ways of picking hold equal shares of their
/// branch's weight (decision #437), which aren't chances. The most likely way the enemy turn goes, the chance of the outcome tip's "N more", the dev
/// dashboard's spread and the draw tab of a card that acts on what it draws each read a pick as the least to the most a way of picking gives.
/// </summary>
public class PickWeightTests
{
    /// <summary>A branch of a pick of <paramref name="options"/> ways at one point, its way <paramref name="option"/>, losing <paramref name="taken"/> HP.</summary>
    private static SimState Way(int option, int options, int taken, double weight, int drawnTally = -1)
    {
        var state = new SimState { Weight = weight, DrawnTally = drawnTally, Choices = new[] { new SimChoice(Point: 1, option, options) } };
        state.You.Hp = 50;
        state.Taken = taken;
        return state;
    }

    private static SimOutcome Of(params SimState[] branches)
    {
        var outcome = new SimOutcome();
        outcome.Branches.AddRange(branches);
        return outcome;
    }

    [Fact]
    public void WaysOfPickingThatEachMakeAnOutcomeCertainTieAndTheWorseShows()
    {
        // Three ways of picking: two lose you 5 HP, one 10. Each outcome is certain for some pick: they tie, and the worse is the most likely shown
        // (before: the two ways' shares, two thirds, made 5 the most likely, a pick weighed as a roll).
        var outcomes = TurnOutcomes.Of(Of(Way(option: 0, options: 3, taken: 5, weight: 1.0 / 3), Way(option: 1, options: 3, taken: 5, weight: 1.0 / 3),
            Way(option: 2, options: 3, taken: 10, weight: 1.0 / 3)), hpIfUnknown: 50);
        Assert.Equal(10, outcomes[0].Taken);
        Assert.Equal(1, outcomes[0].Share, precision: 9);
        Assert.Equal(new SimChance(Low: 0, High: 1, Seen: true), outcomes[0].Chance);
    }

    [Fact]
    public void AnOutcomeSomeWayMakesLikelierComesFirst()
    {
        // One way of picking rolls 10 or 5 evenly, the other loses you 5: 5 is at least half (some way makes it certain), 10 at most half.
        var rolled = Way(option: 0, options: 2, taken: 10, weight: 0.25);
        var outcomes = TurnOutcomes.Of(Of(rolled, Way(option: 0, options: 2, taken: 5, weight: 0.25), Way(option: 1, options: 2, taken: 5, weight: 0.5)), hpIfUnknown: 50);
        Assert.Equal(5, outcomes[0].Taken);
        Assert.Equal(new SimChance(Low: 0.5, High: 1, Seen: true), outcomes[0].Chance);
        Assert.Equal(10, outcomes[1].Taken);
    }

    [Fact]
    public void AnOutcomesBreakdownIsTheLikeliestBranchOfItsWayOfPicking()
    {
        // Two ways of picking: the first rolls 5 or 8 evenly (a hit of 5 or 8), the second picks again among four ways that each lose you 5 to another
        // source. Losing 5 is certain for the second way, half for the first: its breakdown is the second way's (decision #449), the one that makes it as
        // likely as shown, not the first's roll, which only an equal share of a pick made heavier (before: 0.25 against 0.125).
        SimState Rolled(int taken)
        {
            var state = Way(option: 0, options: 2, taken: taken, weight: 0.25);
            state.Blockable.Add(("Hit", taken));
            return state;
        }
        SimState Picked(int option)
        {
            var state = Way(option: 1, options: 2, taken: 5, weight: 0.125);
            state.Choices = new[] { new SimChoice(Point: 1, Option: 1, Options: 2), new SimChoice(Point: 2, option, Options: 4) };
            state.Blockable.Add(("Other", 5));
            return state;
        }
        var outcomes = TurnOutcomes.Of(Of(Rolled(taken: 5), Rolled(taken: 8), Picked(option: 0), Picked(option: 1), Picked(option: 2), Picked(option: 3)), hpIfUnknown: 50);
        var five = Assert.Single(outcomes, outcome => outcome.Taken == 5);
        Assert.Equal(new SimChance(Low: 0.5, High: 1, Seen: true), five.Chance);
        Assert.Equal("Other", Assert.Single(five.Branch.Blockable).Name);
    }

    [Fact]
    public void WithNoPickTheSharesOrderAsBefore()
    {
        var plain = new SimState { Weight = 0.75 };
        plain.Taken = 5;
        var worse = new SimState { Weight = 0.25 };
        worse.Taken = 10;
        var outcome = Of(plain, worse);
        var outcomes = TurnOutcomes.Of(outcome, hpIfUnknown: 50);
        Assert.Equal(5, outcomes[0].Taken);
        Assert.Equal(0.75, outcomes[0].Share, precision: 9);
        Assert.Equal(new SimChance(Low: 0.25, High: 0.25, Seen: true), TurnOutcomes.ChanceOfAny(outcome, outcomes.Skip(1).ToList()));
        Assert.Equal((10, 0.25, 0.25, false), TurnOutcomes.TakenSpread(outcome, most: 60)[1]);
    }

    [Fact]
    public void TheRestsChanceIsOverThePicks()
    {
        // Three ways, each a different HP lost: any two of them are none to all of the outcomes as you pick (before: their shares added, two thirds).
        var outcome = Of(Way(option: 0, options: 3, taken: 5, weight: 1.0 / 3), Way(option: 1, options: 3, taken: 6, weight: 1.0 / 3),
            Way(option: 2, options: 3, taken: 7, weight: 1.0 / 3));
        var outcomes = TurnOutcomes.Of(outcome, hpIfUnknown: 50);
        Assert.Equal(new SimChance(Low: 0, High: 1, Seen: true), TurnOutcomes.ChanceOfAny(outcome, outcomes.Skip(1).ToList()));
    }

    [Fact]
    public void TheSpreadOfHpLostIsARangeOverThePicks()
    {
        var spread = TurnOutcomes.TakenSpread(Of(Way(option: 0, options: 2, taken: 5, weight: 0.5), Way(option: 1, options: 2, taken: 9, weight: 0.5)), most: 60);
        Assert.Equal(new[] { (5, 0.0, 1.0, false), (9, 0.0, 1.0, false) }, spread);
    }

    [Fact]
    public void APickBeforeTheDrawDecidesItsTally()
    {
        // Each way of picking draws a different number: the shares aren't a chance.
        Assert.True(DrawnChance.PickDecides(Of(Way(option: 0, options: 2, taken: 0, weight: 0.5, drawnTally: 1), Way(option: 1, options: 2, taken: 0, weight: 0.5, drawnTally: 0))));
    }

    [Fact]
    public void APickAfterTheDrawLeavesItsChance()
    {
        // The draw rolled 1 or 0 evenly, then a pick split each branch: every way of picking gives each tally the same share.
        var outcome = Of(Way(option: 0, options: 2, taken: 0, weight: 0.25, drawnTally: 1), Way(option: 1, options: 2, taken: 0, weight: 0.25, drawnTally: 1),
            Way(option: 0, options: 2, taken: 0, weight: 0.25, drawnTally: 0), Way(option: 1, options: 2, taken: 0, weight: 0.25, drawnTally: 0));
        // The second roll's pick is its own point.
        outcome.Branches[2].Choices = new[] { new SimChoice(Point: 2, Option: 0, Options: 2) };
        outcome.Branches[3].Choices = new[] { new SimChoice(Point: 2, Option: 1, Options: 2) };
        Assert.False(DrawnChance.PickDecides(outcome));
        Assert.False(DrawnChance.PickDecides(Of(new SimState { DrawnTally = 1 })));
    }

    [Fact]
    public void APickAfterADrawWhoseTalliesAreUnevenLeavesItsChance()
    {
        // The draw rolled 1 three times in four, then a pick split each branch: each tally's share is the same whichever way you pick, though the
        // tallies' shares differ from each other (a share is never weighed against another tally's).
        var outcome = Of(Way(option: 0, options: 2, taken: 0, weight: 0.375, drawnTally: 1), Way(option: 1, options: 2, taken: 0, weight: 0.375, drawnTally: 1),
            Way(option: 0, options: 2, taken: 0, weight: 0.125, drawnTally: 0), Way(option: 1, options: 2, taken: 0, weight: 0.125, drawnTally: 0));
        outcome.Branches[2].Choices = new[] { new SimChoice(Point: 2, Option: 0, Options: 2) };
        outcome.Branches[3].Choices = new[] { new SimChoice(Point: 2, Option: 1, Options: 2) };
        Assert.False(DrawnChance.PickDecides(outcome));
    }
}
