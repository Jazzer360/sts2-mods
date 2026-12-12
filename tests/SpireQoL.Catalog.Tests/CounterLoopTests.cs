using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A counter loop's rounds from its counter's start and step (decision #539), wherever a reader works them out from its bound: the card programs'
/// rounds (ProgramEvaluator.Rounds), a death's spawns (SimAdapter.CounterRounds), the card value a loop goes up to (StepValues.LoopBoundKey), the
/// play's translation (a counter it can't tell is unknown where it runs) and the hook reader (a counter not from 0 by one is a gap). Every counter loop
/// of the game's cards counts from 0 by one today; these hold the readers to the counter a game update could change.
/// </summary>
public class CounterLoopTests
{
    private static LoopStep Loop(LoopCounter? counter, Comparison comparison = Comparison.Less, ProgramValue? bound = null) =>
        new(Offset: 0, Over: "?", Body: Array.Empty<ProgramStep>())
        {
            While = ProgramCondition.Of(new ConditionLiteral("Test:0001", new CompareValue(comparison, new NamedValue("i"), bound ?? new CardValue("Repeat")), Holds: true)),
            Counter = counter,
        };

    private static LoopCounter Counter(long start, long step) => new(new ConstantValue(start), new ConstantValue(step));

    [Fact]
    public void ACounterFromZeroByOneGoesRoundItsBound()
    {
        Assert.Equal(5, ProgramEvaluator.CounterRounds(Counter(start: 0, step: 1), bound: 5, inclusive: false));
        Assert.Equal(6, ProgramEvaluator.CounterRounds(Counter(start: 0, step: 1), bound: 5, inclusive: true));
        // No counter read (decimal's own comparison): from 0 by one, as before.
        Assert.Equal(5, ProgramEvaluator.CounterRounds(counter: null, bound: 5, inclusive: false));
        Assert.Equal(0, ProgramEvaluator.CounterRounds(Counter(start: 0, step: 1), bound: -2, inclusive: false));
    }

    [Fact]
    public void ACounterFromElsewhereOrByAnotherStepGoesRoundItsOwnCount()
    {
        Assert.Equal(4, ProgramEvaluator.CounterRounds(Counter(start: 1, step: 1), bound: 5, inclusive: false)); // 1, 2, 3, 4
        Assert.Equal(3, ProgramEvaluator.CounterRounds(Counter(start: 1, step: 2), bound: 6, inclusive: false)); // 1, 3, 5
        Assert.Equal(3, ProgramEvaluator.CounterRounds(Counter(start: 0, step: 2), bound: 4, inclusive: true)); // 0, 2, 4
        Assert.Equal(0, ProgramEvaluator.CounterRounds(Counter(start: 7, step: 1), bound: 5, inclusive: false));
    }

    [Fact]
    public void ACounterItCantTellIsNotFollowed()
    {
        Assert.Null(ProgramEvaluator.CounterRounds(new LoopCounter(new UnknownValue("what a loop's counter starts at"), new ConstantValue(1)), bound: 5, inclusive: false));
        Assert.Null(ProgramEvaluator.CounterRounds(Counter(start: 5, step: -1), bound: 0, inclusive: false));
        Assert.True(ProgramEvaluator.CounterNotFollowed(Loop(new LoopCounter(new ConstantValue(0), new UnknownValue("what a loop's counter goes up by")))));
        Assert.False(ProgramEvaluator.CounterNotFollowed(Loop(Counter(start: 1, step: 1))));
        Assert.False(ProgramEvaluator.CounterNotFollowed(Loop(counter: null)));
        // A loop with no bound of a counter (a foreach, a while over something else) isn't a counter loop to tell.
        Assert.False(ProgramEvaluator.CounterNotFollowed(Loop(new LoopCounter(new UnknownValue("start"), new ConstantValue(1)), comparison: Comparison.Greater)));
    }

    [Fact]
    public void TheCardValueALoopGoesUpToIsItsRoundsOnlyFromZeroByOne()
    {
        Assert.Equal("Repeat", StepValues.LoopBoundKey(Loop(Counter(start: 0, step: 1))));
        Assert.Equal("Repeat", StepValues.LoopBoundKey(Loop(counter: null)));
        Assert.Null(StepValues.LoopBoundKey(Loop(Counter(start: 1, step: 1))));
    }

    [Fact]
    public void EveryCounterLoopOfTheGamesCardsIsFollowed()
    {
        // Both branches: a card whose counter loop the readers can't tell would be unknown where it runs; none is today, so a patch that makes one fails here
        // (and in the card snapshots) before players meet it.
        foreach (var path in new[] { BranchCode.BetaPath, BranchCode.MainPath })
        {
            if (!File.Exists(path)) continue;
            var code = BranchCode.Of(path);
            var counted = 0;
            foreach (var type in code.Cards())
                foreach (var loop in ProgramReader.Read(type, code.Read).All().OfType<LoopStep>().Where(loop => ProgramEvaluator.CounterBound(loop) != null))
                {
                    counted++;
                    Assert.False(ProgramEvaluator.CounterNotFollowed(loop), $"{type.Name}: a counter loop {loop.Counter} the readers can't tell");
                }
            Assert.True(counted > 10, $"{path}: only {counted} counter loops found: the scan reads nothing");
        }
    }
}
