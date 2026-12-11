using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A sum a counter loop works out is read as a value (decision #562): what the local held before the loop plus the round's term for each round, the
/// round's counter read in the term, the bound the loop's own compare. PoisonPower.CalculateTotalDamageNextTurn is the game's one today; the shapes it
/// doesn't take are read from methods of this class, compiled as the game's are (optimized).
/// </summary>
public class LoopSumReadingTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void ThePoisonPreviewIsASumOverItsTicks(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var poison = code.Assembly.GetTypes().Single(type => type.Name == "PoisonPower");
        var preview = poison.GetMethods(All).Single(method => method.Name == "CalculateTotalDamageNextTurn");
        var sum = Assert.IsType<LoopSumValue>(ProgramReader.ReadReturnedValue(poison, preview, code.Read));
        Assert.Equal("0", sum.Before.ToString());
        Assert.Equal("0", sum.From.ToString());
        Assert.Equal("Min(this.Amount, this.TriggerCount)", sum.Below.ToString());
        var term = sum.Term is StoredValue stored ? stored.Value : sum.Term;
        // Beta (v0.115.0, decision #761): each tick's HP as a preview of its results at DamagePreviewTiming.Poison (the Sum of their TotalDamage and
        // OverkillDamage), its amount the tick's Hook.ModifyDamage.
        if (branch == "beta")
        {
            var previewSum = Assert.IsType<QueryValue>(term);
            Assert.Equal(("Enumerable", "Sum"), (previewSum.Type, previewSum.Name));
            var results = Assert.IsType<QueryValue>(previewSum.Arguments[0] is StoredValue kept ? kept.Value : previewSum.Arguments[0]);
            Assert.Equal(("CreatureCmd", "GetDamageResultsPreview"), (results.Type, results.Name));
            term = results.Arguments[3] is StoredValue amount ? amount.Value : results.Arguments[3];
        }
        // Each tick: Hook.ModifyDamage of the stacks less the ticks before it, on the owner from no dealer, Unblockable | Unpowered, from no card.
        var tick = Assert.IsType<QueryValue>(term);
        Assert.Equal(("Hook", "ModifyDamage"), (tick.Type, tick.Name));
        Assert.Equal("(this.Amount sub " + LoopSumValue.RoundName + ")", tick.Arguments[4].ToString());
        Assert.Equal("this.Owner", tick.Arguments[2].ToString());
        Assert.Equal("null", tick.Arguments[3].ToString());
    }

    private decimal Amount { get; set; } = 6;

    private decimal FromZeroBelowABound(int ticks)
    {
        var total = 0m;
        for (var i = 0; i < ticks; i++) total += Amount - i;
        return total;
    }

    private int FromOneUpToABound()
    {
        var total = 5;
        for (var i = 1; i <= (int)Amount; i++) total += i * 2;
        return total;
    }

    private static int OnSomeRounds(int rounds)
    {
        var total = 0;
        for (var i = 0; i < rounds; i++)
            if (i % 2 == 0) total += i;
        return total;
    }

    private static int DoWhile(int rounds)
    {
        var total = 0;
        var round = 0;
        do total += round++;
        while (round < rounds);
        return total;
    }

    private static ProgramValue? Returned(string method)
    {
        var read = typeof(LoopSumReadingTests).GetMethod(method, All)!;
        return ProgramReader.ReadReturnedValue(typeof(LoopSumReadingTests), read, RuntimeCode.Read);
    }

    [Fact]
    public void AForFromZeroBelowItsBoundSumsEachRound()
    {
        var sum = Assert.IsType<LoopSumValue>(Returned(nameof(FromZeroBelowABound)));
        Assert.Equal("0", sum.From.ToString());
        Assert.Equal("ticks", sum.Below.ToString());
        Assert.Contains(LoopSumValue.RoundName, sum.Term.ToString(), StringComparison.Ordinal);
        Assert.Contains("Amount", sum.Term.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AForUpToItsBoundGoesRoundOnceMore()
    {
        var sum = Assert.IsType<LoopSumValue>(Returned(nameof(FromOneUpToABound)));
        Assert.Equal("5", sum.Before.ToString());
        Assert.Equal("1", sum.From.ToString());
        Assert.EndsWith("add 1)", sum.Below.ToString(), StringComparison.Ordinal);
        Assert.Equal("(" + LoopSumValue.RoundName + " mul 2)", sum.Term.ToString());
    }

    /// <summary>An add made on some rounds only, or a loop that goes round before its test (a do-while), is no sum over its rounds: never read as one.</summary>
    [Fact]
    public void AnAddOnSomeRoundsOrADoWhileIsNoSum()
    {
        Assert.IsNotType<LoopSumValue>(Returned(nameof(OnSomeRounds)));
        Assert.False(Returned(nameof(DoWhile)) is { } doWhile && doWhile.Parts().Any(part => part is LoopSumValue));
    }
}
