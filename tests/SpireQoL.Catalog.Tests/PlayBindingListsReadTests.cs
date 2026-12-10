using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The simulator keeps what a model binds to a card play in progress under the model and the play alone (ReadModel.BoundKey: decision #267) and counts the
/// plays it has bound over all of them (HookFact.BoundCount: decision #713). A class whose code binds plays into two of its own collections would have them
/// mixed, so it reads as a gap, named (decision #716); Encore's one list reads whole.
/// </summary>
public class PlayBindingListsReadTests
{
    [Fact]
    public void AClassBindingPlaysIntoTwoListsIsAGap()
    {
        var reading = HookReader.Read(typeof(MegaCrit.TestRelics.TwoListEncore), RuntimeCode.Read);
        Assert.False(reading.Whole);
        Assert.Contains(reading.Gaps, gap => gap.Contains("2 of its own collections (cardsBeingPlayed, cardsSeen)", StringComparison.Ordinal));
    }

    [Fact]
    public void EncoresOneListReadsWhole()
    {
        var path = BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var reading = code.HookReading(code.Assembly.GetType("MegaCrit.Sts2.Core.Models.Powers.EncorePower", throwOnError: true)!);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
    }
}
