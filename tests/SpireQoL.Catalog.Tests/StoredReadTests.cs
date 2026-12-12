using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A local's store is read once, from its own depth, and kept: each later read of the local where that store is the one it gets gives the same value
/// (decisions #774, #784). That holds where the store's value is what the code before the store works out, whatever comes between the store and the read
/// (decision #787). Held two ways: every model read with each store read again at every read gives the same readings, and each way the code between could
/// change what the value reads has its own case here, read as the code has it.
/// </summary>
public class StoredReadTests(ITestOutputHelper output)
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>Every model read whole again, every way, as well as its ways that used a kept read: one in this many, by its place among the models.</summary>
    private const int ReadWholeAgainEvery = 25;

    /// <summary>
    /// Every model's code, read every way, reads the same with each local's store kept and with each read again at every read of the local. Only the ways
    /// where a read used a kept store or merge (ReadingContext.KeptReadsUsed moved) are read again: in any other, each store kept was read exactly as one read
    /// again is and never used again, so the two read alike (decision #789). That claim is held too: one model in <see cref="ReadWholeAgainEvery"/> is read
    /// again every way, its ways that used nothing kept with the rest. Each way is read again on its own, the longest first (as long as the kept reading
    /// took), so the few long ones (the abstract models' descriptions and saves) start at once, side by side.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryModelReadsTheSameWithEachStoreReadAgainAtEveryRead(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var readings = ReaderCutTests.Readings(branch);
        var ways = readings.SelectMany((model, index) => model.Ways.Select((way, place) => (Model: model, Place: place, Kept: way, Whole: index % ReadWholeAgainEvery == 0)))
            .Where(way => way.Kept.UsedAKeptRead || way.Whole).OrderByDescending(way => way.Kept.Took).ToList();
        var differ = ReaderCutTests.InParallel(ways, way =>
        {
            var again = ReaderCutTests.ReadEveryWay(way.Model.Type, code, new ReadingContext { ReadsEveryStoreAgain = true }, only: place => place == way.Place)[way.Place];
            return again.Text == way.Kept.Text ? null : $"{way.Model.Type.Name}: kept {way.Kept.Text}\n  read again {again.Text}";
        }).OfType<string>().ToList();
        var whole = ways.Count(way => !way.Kept.UsedAKeptRead);
        output.WriteLine($"{branch}: {ways.Count} of {readings.Sum(model => model.Ways.Count)} ways read again ({whole} that used nothing kept)");
        Assert.True(differ.Count == 0, $"{branch}: {differ.Count} readings differ with each store read again:\n{string.Join("\n", differ.Take(10))}");
        // The kept reads are counted: a count that never moved would read nothing again and hold nothing.
        Assert.True(ways.Count > whole && whole > 0, $"{branch}: {ways.Count - whole} ways that used a kept read, {whole} that didn't, read again");
    }

    /// <summary>
    /// Every model's code, read every way, reads the same with each helper's value kept and with each helper's code read again at every call (decision
    /// #799). Only the ways where a call used a kept helper (ReadingContext.KeptHelpersUsed moved) are read again, each on its own: in any other, no call
    /// got a helper's value without reading it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryModelReadsTheSameWithEachHelperReadAgainAtEveryCall(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var readings = ReaderCutTests.Readings(branch);
        var ways = readings.SelectMany(model => model.Ways.Select((way, place) => (Model: model, Place: place, Kept: way)))
            .Where(way => way.Kept.UsedAKeptHelper).OrderByDescending(way => way.Kept.Took).ToList();
        var differ = ReaderCutTests.InParallel(ways, way =>
        {
            var again = ReaderCutTests.ReadEveryWay(way.Model.Type, code, new ReadingContext { ReadsEveryHelperAgain = true }, only: place => place == way.Place)[way.Place];
            return again.Text == way.Kept.Text ? null : $"{way.Model.Type.Name}: kept {way.Kept.Text}\n  read again {again.Text}";
        }).OfType<string>().ToList();
        output.WriteLine($"{branch}: {ways.Count} of {readings.Sum(model => model.Ways.Count)} ways read again");
        Assert.True(differ.Count == 0, $"{branch}: {differ.Count} readings differ with each helper read again:\n{string.Join("\n", differ.Take(10))}");
        // The kept helpers are counted: a count that never moved would read nothing again and hold nothing.
        Assert.True(ways.Count > 0, $"{branch}: no way used a kept helper");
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

    // ---- the state machine's and a closure's fields: a local kept across awaits, a local a lambda captures (decision #790)

    /// <summary>A relic whose code is read, never run: each method's gold losses are what the reader is asked about, their amounts the values read.</summary>
    private sealed class FieldStoringRelic : MegaCrit.Sts2.Core.Models.RelicModel
    {
        public override MegaCrit.Sts2.Core.Entities.Relics.RelicRarity Rarity => MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Common;

#pragma warning disable IDE0059, CA1806, S1854, CA1305 // each case is the shape of code the reader is held to: its stores are what's read
        /// <summary>A local kept across awaits (read after one), set first through its address (an out argument), read, then stored once.</summary>
        public async Task ReadBeforeItsOneStore(string text, decimal amount)
        {
            decimal.TryParse(text, out var number);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(1m, Owner);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
            number = amount;
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
        }

        /// <summary>A local kept across awaits stored once from another, which is stored once after it (first set through its address).</summary>
        public async Task KeptFromALocalStoredAfterIt(string text, decimal other)
        {
            decimal.TryParse(text, out var count);
            var kept = count + 1;
            count = other;
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(kept, Owner);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(count, Owner);
        }

        /// <summary>A local kept across awaits stored once, then filled through its address (an out argument) before it's read.</summary>
        public async Task OutAfterItsOneStore(string text, decimal amount)
        {
            var number = amount;
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(1m, Owner);
            decimal.TryParse(text, out number);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
        }

        /// <summary>A local kept across awaits stored twice, read between its stores.</summary>
        public async Task ReadBetweenItsTwoStores(decimal amount, decimal other)
        {
            var count = amount;
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(count, Owner);
            count = other;
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(count, Owner);
        }
#pragma warning restore IDE0059, CA1806, S1854, CA1305
    }

    /// <summary>The amount of each gold loss <paramref name="method"/>'s code makes, in order.</summary>
    private static List<ProgramValue> GoldLost(string method) =>
        ProgramReader.Read(typeof(FieldStoringRelic), RuntimeCode.Read, method).All().OfType<CommandStep>()
            .Where(command => command.Command.Name == "LoseGold").Select(command => Unstored(command.Values[0])).ToList();

    private static bool Reads(ProgramValue value, string name) => value.Parts().Any(part => part is NamedValue named && named.Name == name || part is ParameterValue parameter && parameter.Name == name);

    /// <summary>
    /// A state machine's field (a local kept across awaits) read before its one store: what the call that filled it gave, never the store made after the
    /// read. Before, the one store was what every read got, wherever the read was.
    /// </summary>
    [Fact]
    public void AFieldReadBeforeItsOneStoreIsntThatStore()
    {
        var lost = GoldLost(nameof(FieldStoringRelic.ReadBeforeItsOneStore));
        Assert.Equal(3, lost.Count);
        Assert.False(Reads(lost[1], "amount"), lost[1].ToString());
        Assert.True(Reads(lost[2], "amount"), lost[2].ToString());
    }

    /// <summary>
    /// A state machine's field stored once from another field, which is changed after that store (its one store, after it set through its address): the
    /// other field as it was at the store, never as its later store leaves it; read after its store, as that store set it.
    /// </summary>
    [Fact]
    public void AFieldStoredFromOneChangedAfterItIsReadAsItWasThere()
    {
        var lost = GoldLost(nameof(FieldStoringRelic.KeptFromALocalStoredAfterIt));
        Assert.Equal(2, lost.Count);
        Assert.False(Reads(lost[0], "other"), lost[0].ToString());
        Assert.True(Reads(lost[1], "other"), lost[1].ToString());
    }

    /// <summary>A state machine's field stored twice, read between its stores: the store before the read, never the one after (held: FieldLastStored asks only the stores before the read).</summary>
    [Fact]
    public void AFieldReadBetweenItsTwoStoresIsTheOneBefore()
    {
        var lost = GoldLost(nameof(FieldStoringRelic.ReadBetweenItsTwoStores));
        Assert.Equal(2, lost.Count);
        Assert.True(Reads(lost[0], "amount") && !Reads(lost[0], "other"), lost[0].ToString());
        Assert.True(Reads(lost[1], "other") && !Reads(lost[1], "amount"), lost[1].ToString());
    }

#pragma warning disable IDE0059, S1854 // the lambda's shape is what's read: the captured local read, then stored once
    private static Func<int> CapturedThenStoredInTheLambda(int amount)
    {
        var scale = amount;
        return () =>
        {
            var before = scale;
            scale = 7;
            return before;
        };
    }
#pragma warning restore IDE0059, S1854

    /// <summary>
    /// A local a lambda captures, read in the lambda before the lambda's one store of it (Fiend Fire's BeforeDamage, scale += 0.1f, read first to size its
    /// VFX): the local as the lambda was given it, never the store made after the read. Before, the read got that store (7 here; Fiend Fire's read itself).
    /// </summary>
    [Fact]
    public void ACapturedLocalReadBeforeTheLambdasOneStoreIsntThatStore()
    {
        var closure = typeof(StoredReadTests).GetNestedTypes(BindingFlags.NonPublic).Single(type => type.Name.StartsWith("<>c__DisplayClass", StringComparison.Ordinal)
            && type.GetFields().Any(field => field.Name == "scale"));
        var lambda = closure.GetMethods(Own).Single(method => method.Name.Contains(nameof(CapturedThenStoredInTheLambda), StringComparison.Ordinal));
        var value = Unstored(ProgramReader.ReadReturnedValue(typeof(StoredReadTests), lambda, RuntimeCode.Read) ?? throw new InvalidOperationException("not read"));
        Assert.False(value is ConstantValue { Value: 7 }, value.ToString());
        Assert.True(Reads(value, "scale"), value.ToString());
    }

    // ---- a local or field passed by its address (out, ref) to a call after its store (decision #793)

#pragma warning disable IDE0059, CA1806, S1854, CA1305 // each case is the shape of code the reader is held to: its stores and address passes are what's read
    private static int OutAfterItsOneStore(string text)
    {
        var number = 0;
        int.TryParse(text, out number);
        return number;
    }

    private static void Bump(ref int count) => count++;

    private static int RefAfterItsOneStore(int amount)
    {
        var count = amount;
        Bump(ref count);
        return count;
    }

    private static int OutOnOneWayAfterItsOneStore(string text, bool parse)
    {
        var number = 7;
        if (parse) int.TryParse(text, out number);
        return number;
    }

    private static int OutAfterItsLastStore(string text, int amount)
    {
        var number = 0;
        number = amount;
        int.TryParse(text, out number);
        return number;
    }

    private static int OutInALoopWithItsRead(string text, int amount)
    {
        var number = amount;
        var total = 0;
        for (var i = 0; i < 3; i++)
        {
            total = number;
            int.TryParse(text, out number);
        }
        return total;
    }
#pragma warning restore IDE0059, CA1806, S1854, CA1305

    /// <summary>
    /// A local stored once, then filled through its address (an out argument) before it's read: the read is what the call gave back (an OutValue of the
    /// call), never the store before it. Before, the one store was what the read got (0 here).
    /// </summary>
    [Fact]
    public void ALocalFilledThroughItsAddressAfterItsOneStoreIsWhatTheCallGave()
    {
        var value = Unstored(Returned(nameof(OutAfterItsOneStore)));
        Assert.True(value is OutValue { Call: QueryValue { Name: "TryParse" } }, value.ToString());
    }

    /// <summary>The same through a ref argument: what the call left there, never the store before it (amount).</summary>
    [Fact]
    public void ALocalPassedByRefAfterItsOneStoreIsWhatTheCallLeft()
    {
        var value = Unstored(Returned(nameof(RefAfterItsOneStore)));
        Assert.True(value is OutValue { Call: QueryValue { Name: nameof(Bump) } }, value.ToString());
    }

    /// <summary>
    /// Filled through its address on one way only: what the call gave on that way, the store (7) on the other, merged where they meet as a local's stores
    /// are; never the store on every way.
    /// </summary>
    [Fact]
    public void ALocalFilledThroughItsAddressOnOneWayIsEachWaysValue()
    {
        var value = Unstored(Returned(nameof(OutOnOneWayAfterItsOneStore)));
        var ways = Assert.IsType<LocalWaysValue>(value);
        Assert.Equal(2, ways.Ways.Count);
        Assert.Contains(ways.Ways, way => way.Value is ConstantValue { Value: 7 } && !way.When.IsAlways);
        Assert.Contains(ways.Ways, way => way.Value is OutValue { Call: QueryValue { Name: "TryParse" } } && !way.When.IsAlways);
    }

    /// <summary>A local stored twice, its last store read in straight code (decision #784), then filled through its address: what the call gave.</summary>
    [Fact]
    public void ALocalFilledThroughItsAddressAfterItsLastStoreIsWhatTheCallGave()
    {
        var value = Unstored(Returned(nameof(OutAfterItsLastStore)));
        Assert.True(value is OutValue { Call: QueryValue { Name: "TryParse" } }, value.ToString());
    }

    /// <summary>
    /// Filled through its address in a loop the read is in, after the read: the first round reads the store (amount), every later one what the call gave
    /// the round before, so the read is neither alone: not read (unknown). Before, every round read the store.
    /// </summary>
    [Fact]
    public void ALocalFilledThroughItsAddressInALoopWithItsReadIsntItsStore()
    {
        var value = ProgramReader.ReadReturnedValue(typeof(StoredReadTests), typeof(StoredReadTests).GetMethod(nameof(OutInALoopWithItsRead), Own)!, RuntimeCode.Read);
        Assert.True(value == null || !value.Parts().Any(part => part is ParameterValue { Name: "amount" }), value?.ToString());
    }

    /// <summary>
    /// A state machine's field (a local kept across awaits) stored once, then filled through its address before it's read: what the call gave, never the
    /// store before it (amount).
    /// </summary>
    [Fact]
    public void AFieldFilledThroughItsAddressAfterItsOneStoreIsntThatStore()
    {
        var lost = GoldLost(nameof(FieldStoringRelic.OutAfterItsOneStore));
        Assert.Equal(2, lost.Count);
        Assert.True(lost[1] is OutValue { Call: QueryValue { Name: "TryParse" } }, lost[1].ToString());
    }

    // ---- where the read is, for a local filled through its address (PassedOut) and a closure's field a lambda reads (Captured) (decision #794)

    /// <summary>A relic whose code is read, never run: a local filled through its address only after the loop that reads it, and a ForEach's captured local.</summary>
    private sealed class PositionRelic : MegaCrit.Sts2.Core.Models.RelicModel
    {
        public override MegaCrit.Sts2.Core.Entities.Relics.RelicRarity Rarity => MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Common;

        internal sealed class Counter
        {
            public int Count { get; set; }
        }

#pragma warning disable IDE0059, CA1806, S1854, CA1305, CA2012 // each case is the shape of code the reader is held to: its stores and address passes are what's read
        /// <summary>A local read in a loop, then stored there on one way, filled through its address once, after the loop.</summary>
        public void OutAfterTheLoopThatReadsIt(int[] items, string text)
        {
            var number = 1m;
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
            decimal.TryParse(text, out number);
        }

        /// <summary>The same kept across awaits (a state machine's field).</summary>
        public async Task KeptOutAfterTheLoopThatReadsIt(int[] items, string text)
        {
            var number = 1m;
            foreach (var item in items)
            {
                await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
            decimal.TryParse(text, out number);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(1m, Owner);
        }

        /// <summary>A captured local filled through its address, read by a ForEach's lambda, then stored once after the ForEach.</summary>
        public static void StoredOnceAfterTheForEach(List<Counter> counters, string text)
        {
            int count;
            int.TryParse(text, out count);
            counters.ForEach(counter => counter.Count = count);
            count = 5;
        }

        /// <summary>A local filled through its address before a loop, read in the loop, then stored there on one way after the read.</summary>
        public void StoredLaterInTheRoundAfterAnOut(int[] items, string text)
        {
            decimal.TryParse(text, out var number);
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
        }

        /// <summary>The same kept across awaits (a state machine's field filled by ldflda).</summary>
        public async Task KeptStoredLaterInTheRoundAfterAnOut(int[] items, string text)
        {
            decimal.TryParse(text, out var number);
            await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(1m, Owner);
            foreach (var item in items)
            {
                await MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
        }

        /// <summary>A local stored before a loop, read in the loop, then stored there on one way after the read.</summary>
        public void StoredBeforeAndLaterInTheRound(int[] items)
        {
            var number = 1m;
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
        }
        /// <summary>A local set to its default in place, read in a loop, then stored there on one way after the read.</summary>
        public void DefaultStoredLaterInTheRound(int[] items)
        {
            decimal number = default;
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
        }

        /// <summary>A local built in place before a loop (ldloca; call .ctor: no store), read in the loop, then stored there once, on one way after the read.</summary>
        public void BuiltThenStoredLaterInTheRound(int[] items, int start)
        {
            var number = new decimal(start);
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
                if (item > 0) number = item;
            }
        }

        /// <summary>An amount of the tests' own, its field set on its own (no store of the whole: ldloca; a value; stfld).</summary>
        internal struct Amount
        {
            public decimal Value;
        }

        /// <summary>A local whose field is set before a loop (Amount amount; amount.Value = start: no store of the local), read in the loop, then stored there once after the read.</summary>
        public void FieldSetThenStoredLaterInTheRound(Amount[] items, decimal start)
        {
            Amount amount;
            amount.Value = start;
            foreach (var item in items)
            {
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(amount.Value, Owner);
                if (item.Value > 0) amount = item;
            }
        }

        /// <summary>A local stored once in a loop's condition (while ((number = ...) &gt; 0)), read in the body: the condition runs before every round.</summary>
        public void StoredInTheLoopsCondition(Queue<decimal> amounts)
        {
            decimal number;
            while ((number = amounts.Dequeue()) > 0)
                _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
        }

        /// <summary>A local built in place, then stored once on one way, read after (no loop).</summary>
        public void BuiltThenStoredOnAWay(int start, int other)
        {
            var number = new decimal(start);
            if (other > start) number = other;
            _ = MegaCrit.Sts2.Core.Commands.PlayerCmd.LoseGold(number, Owner);
        }
#pragma warning restore IDE0059, CA1806, S1854, CA1305, CA2012
    }

    private static List<ProgramValue> GoldLostBy(string method) =>
        ProgramReader.Read(typeof(PositionRelic), RuntimeCode.Read, method).All().OfType<CommandStep>()
            .Where(command => command.Command.Name == "LoseGold").Select(command => Unstored(command.Values[0])).ToList();

    /// <summary>
    /// A local whose stores don't tell the value read in a loop (stored after the read on one way), filled through its address once, after the loop: the read in the loop
    /// is never what that call gave (it's made after the loop). Before, the one address pass was what a read got wherever it was (PassedOut).
    /// </summary>
    [Fact]
    public void ALocalReadBeforeTheCallThatFillsItIsntWhatTheCallGave()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.OutAfterTheLoopThatReadsIt)));
        Assert.DoesNotContain(lost.Parts(), part => part is OutValue);
    }

    /// <summary>The same for a local kept across awaits (the state machine's field filled through its address by ldflda).</summary>
    [Fact]
    public void AKeptLocalReadBeforeTheCallThatFillsItIsntWhatTheCallGave()
    {
        var lost = GoldLostBy(nameof(PositionRelic.KeptOutAfterTheLoopThatReadsIt));
        Assert.Equal(2, lost.Count);
        Assert.DoesNotContain(lost[0].Parts(), part => part is OutValue);
    }

    /// <summary>
    /// A local a ForEach's lambda captures, stored once after the ForEach: the lambda's store reads the local as the code had it when the ForEach ran
    /// (what TryParse gave), never the store after it (5). Before, a closure's field stored once was what the lambda read wherever its store was (Captured).
    /// </summary>
    [Fact]
    public void ACapturedLocalStoredAfterTheForEachIsntThatStore()
    {
        var program = ProgramReader.Read(typeof(PositionRelic), RuntimeCode.Read, nameof(PositionRelic.StoredOnceAfterTheForEach));
        var loop = Assert.Single(program.All().OfType<LoopStep>());
        var store = Assert.Single(loop.Body.OfType<StoreStep>());
        Assert.False(Unstored(store.Value) is ConstantValue { Value: 5 }, store.Value.ToString());
    }

    // ---- a store later in the round of a loop the read is in: an earlier round's value, never this round's (decision #797)

    /// <summary>
    /// A local filled through its address before a loop, read in the loop and stored there after the read on one way: the first round reads what the call
    /// gave, a later one what an earlier round stored, so the read is neither alone: unknown. Before, every round read what the call gave.
    /// </summary>
    [Fact]
    public void ALocalStoredLaterInTheRoundIsntWhatTheCallBeforeTheLoopGave()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.StoredLaterInTheRoundAfterAnOut)));
        Assert.Contains(lost.Parts(), part => part is UnknownValue);
        Assert.False(lost is OutValue, lost.ToString());
    }

    /// <summary>The same for a local kept across awaits (a state machine's field filled through its address by ldflda).</summary>
    [Fact]
    public void AKeptLocalStoredLaterInTheRoundIsntWhatTheCallBeforeTheLoopGave()
    {
        var lost = GoldLostBy(nameof(PositionRelic.KeptStoredLaterInTheRoundAfterAnOut));
        Assert.Equal(2, lost.Count);
        Assert.Contains(lost[1].Parts(), part => part is UnknownValue);
        Assert.False(lost[1] is OutValue, lost[1].ToString());
    }

    /// <summary>
    /// A local set to its default in place, read in a loop and stored there after the read on one way: 0 in the first round, an earlier round's item in
    /// a later one: unknown, never this round's item nor 0 alone.
    /// </summary>
    [Fact]
    public void ADefaultStoredLaterInTheRoundIsntThisRoundsItem()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.DefaultStoredLaterInTheRound)));
        Assert.Contains(lost.Parts(), part => part is UnknownValue);
        Assert.False(lost is ConstantValue, lost.ToString());
    }
    /// <summary>The same for a local stored before the loop (held: a round's read with no store of its own before it isn't followed, LastStored).</summary>
    [Fact]
    public void AStoredLocalStoredLaterInTheRoundIsntThisRoundsItem()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.StoredBeforeAndLaterInTheRound)));
        Assert.Contains(lost.Parts(), part => part is UnknownValue);
        Assert.False(lost is ConstantValue, lost.ToString());
    }

    /// <summary>
    /// A local built in place before a loop (new decimal(start): ldloca; call .ctor, no store), read in the loop and stored there once, after the read:
    /// the first round reads what it was built as, a later one an earlier round's item: unknown, never this round's item.
    /// </summary>
    [Fact]
    public void ABuiltLocalStoredLaterInTheRoundIsntThisRoundsItem()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.BuiltThenStoredLaterInTheRound)));
        output.WriteLine(lost.ToString());
        Assert.Contains(lost.Parts(), part => part is UnknownValue);
        Assert.DoesNotContain(lost.Parts(), part => part is QueryValue { Name: "Item" });
    }

    /// <summary>
    /// A local whose field alone is set before a loop (no store of the local the reader counts), read in the loop and stored there once, after the read: the
    /// first round reads the field as set, a later one an earlier round's item: unknown, never this round's item.
    /// </summary>
    [Fact]
    public void AFieldSetLocalStoredLaterInTheRoundIsntThisRoundsItem()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.FieldSetThenStoredLaterInTheRound)));
        output.WriteLine(lost.ToString());
        Assert.Contains(lost.Parts(), part => part is UnknownValue);
        Assert.DoesNotContain(lost.Parts(), part => part is QueryValue { Name: "Item" });
    }

    /// <summary>A local stored once in a loop's condition, read in the body: the condition's store, made before every round's read (the loop is entered at it).</summary>
    [Fact]
    public void ALocalStoredInTheLoopsConditionIsThatStore()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.StoredInTheLoopsCondition)));
        output.WriteLine(lost.ToString());
        Assert.True(lost is QueryValue { Name: "Dequeue" }, lost.ToString());
    }

    /// <summary>
    /// A local built in place, then stored on one way: that store on its way (other), what it was built as on the other (the constructor of start). Never
    /// the store alone on every way.
    /// </summary>
    [Fact]
    public void ABuiltLocalStoredOnAWayIsEachWaysValue()
    {
        var lost = Assert.Single(GoldLostBy(nameof(PositionRelic.BuiltThenStoredOnAWay)));
        output.WriteLine(lost.ToString());
        var ways = Assert.IsType<LocalWaysValue>(lost);
        Assert.Equal(2, ways.Ways.Count);
        Assert.Contains(ways.Ways, way => Reads(Unstored(way.Value), "other") && !way.When.IsAlways);
        Assert.Contains(ways.Ways, way => Unstored(way.Value) is QueryValue { Name: ".ctor" } built && Reads(built, "start") && !way.When.IsAlways);
    }
    // ---- a local set to its type's default in place (ldloca; initobj T: decimal x = default), a store of that default (decision #796)

    private static decimal DefaultThenStoredOnAWay(int amount)
    {
        decimal total = default;
        if (amount > 0) total = amount;
        return total;
    }

    /// <summary>
    /// A decimal set to its default in place (ldloca; initobj) and stored again on one way: that store on its way, 0 on the other, merged where they meet.
    /// Before, the default wasn't a store, so the local was stored once and read as the amount on every way.
    /// </summary>
    [Fact]
    public void ADefaultSetInPlaceIsAStoreOfZero()
    {
        var ways = Assert.IsType<LocalWaysValue>(Unstored(Returned(nameof(DefaultThenStoredOnAWay))));
        Assert.Equal(2, ways.Ways.Count);
        Assert.Contains(ways.Ways, way => Unstored(way.Value) is ConstantValue { Value: 0 } && !way.When.IsAlways);
        Assert.Contains(ways.Ways, way => Unstored(way.Value).Parts().Any(part => part is ParameterValue { Name: "amount" }) && !way.When.IsAlways);
    }

#pragma warning disable CA1806, CA1305 // the shape is what's read: a default, then filled through its address on one way
    private static decimal DefaultThenFilledOnAWay(string text, bool parse)
    {
        decimal number = default;
        if (parse) decimal.TryParse(text, out number);
        return number;
    }
#pragma warning restore CA1806, CA1305

    /// <summary>
    /// The same default, then filled through its address on one way (out number): what the call gave on that way, 0 on the other. Before, the local's two
    /// addresses (its default's and the call's) left it unknown.
    /// </summary>
    [Fact]
    public void ADefaultSetInPlaceThenFilledOnAWayIsEachWaysValue()
    {
        var ways = Assert.IsType<LocalWaysValue>(Unstored(Returned(nameof(DefaultThenFilledOnAWay))));
        Assert.Equal(2, ways.Ways.Count);
        Assert.Contains(ways.Ways, way => way.Value is ConstantValue { Value: 0 } && !way.When.IsAlways);
        Assert.Contains(ways.Ways, way => way.Value is OutValue { Call: QueryValue { Name: "TryParse" } } && !way.When.IsAlways);
    }

    private static decimal DefaultThenSummedInALoop(int[] items)
    {
        decimal total = default;
        foreach (var item in items) total += item;
        return total;
    }

    /// <summary>
    /// A default set in place, then added to in a loop the read comes after: the loop's to read, its sum from that default (0 + every round's item), never
    /// one round's store, nor a value the default store makes unknown.
    /// </summary>
    [Fact]
    public void ADefaultSummedInALoopIsTheLoopsSum()
    {
        var value = Unstored(Returned(nameof(DefaultThenSummedInALoop)));
        Assert.Contains(value.Parts(), part => part is LoopSumValue);
        Assert.Contains(value.Parts(), part => part is ConstantValue { Value: 0 });
        Assert.DoesNotContain(value.Parts(), part => part is UnknownValue);
    }

    // ---- a struct built in place, then given properties by its own setters (decision #798)

    private static MegaCrit.Sts2.Core.CardSelection.CardSelectorPrefs CancelablePick(MegaCrit.Sts2.Core.Localization.LocString prompt) =>
        new(prompt, 1) { Cancelable = true, PretendCardsCanBePlayed = true };

    private static MegaCrit.Sts2.Core.CardSelection.CardSelectorPrefs PickShownAsPlayable(MegaCrit.Sts2.Core.Localization.LocString prompt) =>
        new(prompt, 1) { PretendCardsCanBePlayed = true };

    /// <summary>
    /// A CardSelectorPrefs made, then given properties (an object initializer: ldloca; call .ctor; ldloca; a value; call set_Cancelable): the
    /// constructor with each property's value. A pick from your deck you can cancel isn't read as how many it takes (CardEffects.Selector); a fight's
    /// pick, whose screen never reads Cancelable, is (decision #802). Before, the setters weren't read: the pick was the constructor's alone, exactly
    /// one card.
    /// </summary>
    [Fact]
    public void ASelectorsPropertiesSetAfterItsMadeAreReadWithIt()
    {
        var value = Assert.IsType<FieldsSetValue>(Unstored(Returned(nameof(CancelablePick))));
        Assert.True(value.Of is QueryValue { Name: ".ctor", Type: "CardSelectorPrefs" }, value.Of.ToString());
        Assert.Contains(value.Fields, set => set is { Field: "Cancelable", Value: ConstantValue { Value: 1 } });
        Assert.Contains(value.Fields, set => set.Field == "PretendCardsCanBePlayed");
        Assert.Null(CardEffects.Selector(value, command: "CardSelectCmd." + nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckForUpgrade)));
        Assert.Null(CardEffects.Selector(value, command: "OtherCmd.Pick"));
        Assert.True(CardEffects.Selector(value, command: "CardSelectCmd." + nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromHand)) is { Arguments: [_, ConstantValue { Value: 1 }] },
            value.ToString());
    }

    /// <summary>A selector given only what it shows (Decisions, Decisions' PretendCardsCanBePlayed): the pick it makes, one card.</summary>
    [Fact]
    public void ASelectorGivenOnlyWhatItShowsIsItsPick()
    {
        var value = Assert.IsType<FieldsSetValue>(Unstored(Returned(nameof(PickShownAsPlayable))));
        Assert.True(CardEffects.Selector(value, command: "CardSelectCmd." + nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromHand)) is { Arguments: [_, ConstantValue { Value: 1 }] },
            value.ToString());
    }

    /// <summary>A struct of the tests' own: a constructor, a property, a method that changes it.</summary>
    private struct Tally
    {
        public Tally(int start) => Count = start;

        public int Count { get; set; }

        public void Add(int amount) => Count += amount;
    }

    private static Tally AddedToAfterItsMade(int amount)
    {
        var tally = new Tally(1);
        tally.Add(amount);
        return tally;
    }

    private static Tally SetOnOneWay(bool more)
    {
        var tally = new Tally(1);
        if (more) tally.Count = 2;
        return tally;
    }

    /// <summary>A struct its own method changes after it's made (tally.Add): not followed, so unknown, never the constructor's alone.</summary>
    [Fact]
    public void AStructItsOwnMethodChangesIsntItsConstructor()
    {
        var value = ProgramReader.ReadReturnedValue(typeof(StoredReadTests), typeof(StoredReadTests).GetMethod(nameof(AddedToAfterItsMade), Own)!, RuntimeCode.Read);
        Assert.True(value == null || value.Parts().Any(part => part is UnknownValue), value?.ToString());
    }

    /// <summary>A struct given a property on one way only: unknown, never the constructor's alone.</summary>
    [Fact]
    public void AStructsPropertySetOnOneWayIsntItsConstructor()
    {
        var value = ProgramReader.ReadReturnedValue(typeof(StoredReadTests), typeof(StoredReadTests).GetMethod(nameof(SetOnOneWay), Own)!, RuntimeCode.Read);
        Assert.True(value == null || value.Parts().Any(part => part is UnknownValue), value?.ToString());
    }
    /// <summary>A value as kept in a local or not (a StoredValue's value).</summary>
    private static ProgramValue Unstored(ProgramValue value) => value is StoredValue stored ? Unstored(stored.Value) : value;
}
