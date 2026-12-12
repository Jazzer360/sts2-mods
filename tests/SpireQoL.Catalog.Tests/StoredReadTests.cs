using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A local's store is read once, from its own depth, and kept: each later read of the local where that store is the one it gets gives the same value
/// (decisions #774, #784). That holds where the store's value is what the code before the store works out, whatever comes between the store and the read
/// (decision #787). Held two ways: every model read with each store read again at every read gives the same readings, and each way the code between could
/// change what the value reads has its own case here, read as the code has it.
/// </summary>
public class StoredReadTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>Every model's code, read every way, reads the same with each local's store kept and with each read again at every read of the local.</summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryModelReadsTheSameWithEachStoreReadAgainAtEveryRead(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var differ = ReaderCutTests.Readings(branch).AsParallel().AsOrdered().SelectMany(model =>
        {
            var again = ReaderCutTests.ReadEveryWay(model.Type, code, new ReadCuts { ReadsEveryStoreAgain = true });
            return model.Texts.Zip(again).Where(pair => pair.First != pair.Second).Select(pair => $"{model.Type.Name}: kept {pair.First}\n  read again {pair.Second}");
        }).ToList();
        Assert.True(differ.Count == 0, $"{branch}: {differ.Count} readings differ with each store read again:\n{string.Join("\n", differ.Take(10))}");
    }

    private const BindingFlags Own = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static ProgramValue Returned(string method) =>
        ProgramReader.ReadReturnedValue(typeof(StoredReadTests), typeof(StoredReadTests).GetMethod(method, Own)!, RuntimeCode.Read)
        ?? throw new InvalidOperationException($"{method}'s value isn't read");

    // ---- a flag stored again between the store that keeps it and the read

#pragma warning disable IDE0059, CA1806, S1854 // each case is the shape of code the reader is held to: its stores are what's read
    private static bool FlagKeptBeforeItsLaterStore(int amount)
    {
        var flag = true;
        var kept = flag;
        if (amount > 0) flag = false;
        return kept;
    }

    /// <summary>
    /// A true-or-false local kept in another before it's stored again (bool kept = flag; then flag = false on a way): kept is the flag as it was, true,
    /// never the flag as its later store leaves it. Before, the flag was read from all its stores wherever it was read, so kept read as "not amount &gt; 0".
    /// </summary>
    [Fact]
    public void AFlagKeptBeforeItsLaterStoreIsTheFlagAsItWas()
    {
        var value = Returned(nameof(FlagKeptBeforeItsLaterStore));
        Assert.Equal(1, Assert.IsType<ConstantValue>(Unstored(value)).Value);
    }

    private static int OutReadBeforeItsOneStore(string text, int amount)
    {
        int.TryParse(text, out var number);
        var before = number;
        number = amount;
        return before + number;
    }

    /// <summary>
    /// A local set first through its address (an out argument) and stored once after a read of it: the read is what the call gave, never the one store
    /// made after it. Before, a local stored once was its store's value wherever it was read.
    /// </summary>
    [Fact]
    public void ALocalReadBeforeItsOneStoreIsntThatStore()
    {
        var value = Returned(nameof(OutReadBeforeItsOneStore));
        var sum = Assert.IsType<ArithmeticValue>(Unstored(value));
        Assert.DoesNotContain(Unstored(sum.Left).Parts(), part => part is ParameterValue { Name: "amount" });
        Assert.Contains(Unstored(sum.Right).Parts(), part => part is ParameterValue { Name: "amount" });
    }

    private static int ArgumentChangedAfterItsKept(int amount, int other)
    {
        var kept = 0;
        kept = amount + 1;
        amount = other;
        return kept * amount;
    }

    /// <summary>
    /// A local stored twice, its last store read in straight code (decision #784), whose value reads an argument the code sets after it: the argument as
    /// it was at the store (amount + 1), and the argument read after its own store as that store set it (other).
    /// </summary>
    [Fact]
    public void AnArgumentSetAfterTheStoreIsReadAsItWasThere()
    {
        var product = Assert.IsType<ArithmeticValue>(Unstored(Returned(nameof(ArgumentChangedAfterItsKept))));
        Assert.Contains(Unstored(product.Left).Parts(), part => part is ParameterValue { Name: "amount" });
        Assert.DoesNotContain(Unstored(product.Left).Parts(), part => part is ParameterValue { Name: "other" });
        Assert.Contains(Unstored(product.Right).Parts(), part => part is ParameterValue { Name: "other" });
    }

    private static int LocalChangedAfterItsKept(int amount, int other)
    {
        var count = amount;
        var kept = 0;
        kept = count + 1;
        count = other;
        return kept * count;
    }

    /// <summary>The same with a local it reads stored again between the store and the read: the local as it was at the store.</summary>
    [Fact]
    public void ALocalStoredAfterTheStoreIsReadAsItWasThere()
    {
        var product = Assert.IsType<ArithmeticValue>(Unstored(Returned(nameof(LocalChangedAfterItsKept))));
        Assert.Contains(Unstored(product.Left).Parts(), part => part is ParameterValue { Name: "amount" });
        Assert.DoesNotContain(Unstored(product.Left).Parts(), part => part is ParameterValue { Name: "other" });
        Assert.Contains(Unstored(product.Right).Parts(), part => part is ParameterValue { Name: "other" });
    }

    private int _held;

    private int FieldChangedAfterItsKept(int other)
    {
        var kept = 0;
        kept = _held;
        _held = other;
        return kept + _held;
    }
#pragma warning restore IDE0059, CA1806, S1854

    /// <summary>
    /// A local stored twice whose last store reads a field the code sets before the local is read: the field itself is read where the value is used (the
    /// reader keeps no field's value), so the read keeps where it was stored (its StoredValue's offset, before the field's store), which the hook reader
    /// reads as the value as it was there (a LetStep: Joss Paper's cardsExhausted), or a gap.
    /// </summary>
    [Fact]
    public void AFieldSetAfterTheStoreKeepsWhereItWasStored()
    {
        var method = typeof(StoredReadTests).GetMethod(nameof(FieldChangedAfterItsKept), Own)!;
        var fieldStore = RuntimeCode.Read(method).Last(instruction => instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && instruction.Member is { Name: nameof(_held) }).Offset;
        var sum = Assert.IsType<ArithmeticValue>(Unstored(Returned(nameof(FieldChangedAfterItsKept))));
        var kept = Assert.IsType<StoredValue>(sum.Left);
        Assert.True(kept.Offset < fieldStore, $"kept at {kept.Offset:X4}, the field stored at {fieldStore:X4}");
    }

    /// <summary>A value as kept in a local or not (a StoredValue's value).</summary>
    private static ProgramValue Unstored(ProgramValue value) => value is StoredValue stored ? Unstored(stored.Value) : value;
}
