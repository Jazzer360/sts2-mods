using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Where the program reader cuts a model's code short (decision #779), held on both branches: a read that comes back into itself (the cycle guard) and
/// one past the depth limit, each an unknown with its own reason. Every model's code is read every way the readers read a model (each of its methods'
/// steps, what each returns, each out parameter, its questions to the fight's log, a card's multipliers), each model with its own count (ReadingContext), and a
/// model cut short anywhere is one reviewed here with why: a new cut fails, where it would have read as an unknown with no reason.
/// </summary>
public class ReaderCutTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>
    /// The models whose reading is cut, by name: how many of their methods each kind cuts (Cycles: the cycle guard; PastTheDepth: the depth limit), the
    /// branch it's cut on when only one, and why. None feeds a reading: raised to 64, the limit changed no snapshot. The collections filled element by element
    /// (the pools' GenerateAll*, the acts' encounters, Neow's options, Darv's relic sets) read whole at one depth (decision #784), and so does an object
    /// given its properties as it's made (CardModel.OnPlayWrapper's card play, decision #788). None is cut today: Fiend Fire's cycle (its BeforeDamage lambda read
    /// its scale, then scale += 0.1f, the read getting that store, which reads the field) went with a closure field's store asked only where it can come
    /// before the read (decision #790). A new cut fails here; one that's right to keep is added with why.
    /// </summary>
    private static readonly Dictionary<string, (int Cycles, int PastTheDepth, string? OnlyOn, string Why)> Reviewed = new(StringComparer.Ordinal)
    {
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EachModelIsCutOnlyWhereReviewed(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var models = Readings(branch);
        var cut = models.Select(model => (model.Type.Name, model.Context)).Where(model => model.Context.CutCount > 0).ToList();
        var differ = new List<string>();
        foreach (var (name, context) in cut)
        {
            var sites = string.Join(", ", context.Sites());
            if (!Reviewed.TryGetValue(name, out var reviewed) || (reviewed.OnlyOn ?? branch) != branch) differ.Add($"{name}: cut, not reviewed on {branch} ({sites})");
            else if (reviewed.Cycles != context.Cycles.Count || reviewed.PastTheDepth != context.PastTheDepth.Count)
                differ.Add($"{name}: {context.Cycles.Count} cycles and {context.PastTheDepth.Count} past the depth limit, reviewed {reviewed.Cycles} and {reviewed.PastTheDepth} ({sites})");
        }
        var names = models.Select(model => model.Type.Name).ToHashSet(StringComparer.Ordinal);
        var cutNames = cut.Select(model => model.Name).ToHashSet(StringComparer.Ordinal);
        differ.AddRange(Reviewed.Where(pair => names.Contains(pair.Key) && !cutNames.Contains(pair.Key) && (pair.Value.OnlyOn ?? branch) == branch)
            .Select(pair => $"{pair.Key}: reviewed, but nothing cuts it now (take it off)"));
        Assert.True(differ.Count == 0, $"{branch}: the reader's cuts aren't the reviewed ones:\n{string.Join("\n", differ)}");
    }

    /// <summary>
    /// Ruined Helmet's out modifiedAmount (set to amount, then *= 2 on the way to its last return) reads with no cut: the read of its *= 2 asked every store
    /// to the parameter, the *= 2's own among them, and read it back into itself (the cycle guard's cut, the depth limit's before it). A store after the read
    /// is asked only round a loop they're both in (decision #779).
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void RuinedHelmetsDoubledAmountReadsWithNoCut(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var helmet = code.Models().Single(type => type.Name == "RuinedHelmet");
        var hook = helmet.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Single(method => method.Name == "TryModifyPowerAmountReceived");
        var context = new ReadingContext();
        var ways = ProgramReader.ReadOutWays(helmet, hook, "modifiedAmount", code.Read, context);
        Assert.Equal(0, context.CutCount);
        Assert.NotNull(ways);
        Assert.DoesNotContain(ways!.Ways, way => way.Value.Parts().Any(part => part is UnknownValue));
        Assert.Contains(ways.Ways, way => way.Value.Parts().Any(part => part is ConstantValue { Value: 2 }));
    }

    /// <summary>
    /// Fiend Fire's OnPlay reads with no cut: its BeforeDamage lambda reads its captured scale (to size its VFX), then scale += 0.1f, the lambda's one store of
    /// it; the read got that store, whose value reads the field, and the cycle guard stopped it. A store after the read isn't what the read gets (decision
    /// #790), so the read is the local as the lambda was given it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void FiendFiresVfxLambdaReadsWithNoCut(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var context = new ReadingContext();
        ProgramReader.Read(code.Models().Single(type => type.Name == "FiendFire"), code.Read, "OnPlay", context);
        Assert.Equal(0, context.CutCount);
    }

    /// <summary>
    /// A helper of the game's a reading calls again and again (a card's description, CardModel.GetDescriptionForPile, gets each of its keywords' text from
    /// CardKeywordExtensions.GetCardText, which gets GetLocKeyPrefix and GetTitle) has its code read once in the reading, each call binding its parameters
    /// to what it passes (decision #799). Before, each call read it again: eleven times each.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void AHelperCalledAgainAndAgainIsReadOnceInAReading(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var asked = 0;
        List<CodeOp> Counting(MethodBase method)
        {
            if (method.Name == "GetCardText") Interlocked.Increment(ref asked);
            return code.Read(method);
        }
        var context = new ReadingContext();
        ProgramReader.Read(code.Models().Single(type => type.Name == "CardModel"), Counting, "GetDescriptionForPile", context);
        // Once for what it returns, and at most once more for whether it asks the fight's log (kept for the whole run once asked).
        Assert.True(asked is >= 1 and <= 2, $"{branch}: GetCardText's code asked for {asked} times");
        Assert.True(context.KeptHelpersUsed > 0, $"{branch}: no call used a helper kept");
    }
    /// <summary>
    /// A collection filled as it's made reads whole, each item at one depth (decision #784): an array initializer of ninety cards (Ironclad's pool, each
    /// item ModelDb.Card&lt;T&gt;()), a list filled by Add and AddRange as it's made (Neow's options) and a list filled through its span with a counter
    /// counted up in straight code (Darv's relic sets: span[num2] = ..., num2++ eleven times), none cut, every item read.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void ACollectionFilledAsItsMadeReadsWholeAtOneDepth(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var pool = code.Models().Single(type => type.Name == "IroncladCardPool");
        var context = new ReadingContext();
        var cards = ProgramReader.ReadReturnedWays(pool, pool.GetMethods(declared).Single(method => method.Name == "GenerateAllCards"), code.Read, context);
        Assert.Equal(0, context.CutCount);
        var array = Assert.IsType<ArrayValue>(Assert.Single(cards.Ways).Value);
        Assert.True(array.Items.Count > 80, $"{array.Items.Count} cards");
        Assert.All(array.Items, item => Assert.True(item is QueryValue { Name: "Card" }, item.ToString()));
        var neow = code.Models().Single(type => type.Name == "Neow");
        var options = ProgramReader.ReadReturnedWays(neow, neow.GetMethods(declared).Single(method => method.Name == "get_AllPossibleOptions"), code.Read, context);
        Assert.Equal(0, context.CutCount);
        var fills = Assert.Single(options.Ways).Value.Parts().OfType<QueryValue>().Count(query => query.Name is "Add" or "AddRange");
        Assert.True(fills >= 7, $"{fills} fills of Neow's options");
        Assert.DoesNotContain(Assert.Single(options.Ways).Value.Parts(), part => part is UnknownValue);
        ProgramReader.HistoryQueries(code.Models().Single(type => type.Name == "Darv"), code.Read, context);
        Assert.Equal(0, context.CutCount);
    }

    /// <summary>
    /// An object given its properties as it's made reads whole, each setter at one depth (decision #788): CardModel.OnPlayWrapper's new CardPlay { Card,
    /// Player, Target, ResultPile, Resources, IsAutoPlay, PlayIndex, PlayCount } went one read deeper per property, past the depth limit; now it's read with
    /// no cut, every property set read.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void AnObjectGivenItsPropertiesAsItsMadeReadsWholeAtOneDepth(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var card = code.Models().Single(type => type.Name == "CardModel");
        var context = new ReadingContext();
        var wrapper = ProgramReader.Read(card, code.Read, "OnPlayWrapper", context);
        Assert.Equal(0, context.CutCount);
        var set = wrapper.Commands.SelectMany(command => command.Values).SelectMany(value => value.Parts()).OfType<QueryValue>().Select(query => query.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var property in new[] { "Card", "Player", "Target", "ResultPile", "Resources", "IsAutoPlay", "PlayIndex", "PlayCount" })
            Assert.Contains("set_" + property, set);
    }

    /// <summary>
    /// One way a model's code is read: its text (null where it wasn't read), whether a read in it got a store's value kept from an earlier read
    /// (ReadingContext.KeptReadsUsed moved), whether a call in it got a helper's value kept from an earlier call (KeptHelpersUsed moved), and how long it
    /// took.
    /// </summary>
    internal sealed record WayRead(string? Text, bool UsedAKeptRead, bool UsedAKeptHelper, TimeSpan Took);

    /// <summary>A model of a branch read every way, with its context (its cuts).</summary>
    internal sealed record ModelReadings(Type Type, ReadingContext Context, List<WayRead> Ways);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<IReadOnlyList<ModelReadings>>> ReadingsOf = new(StringComparer.Ordinal);

    /// <summary>
    /// Every model of a branch (but the test cards) read every way, with its cuts and its readings' text: read once per test run, for these tests and
    /// StoredReadTests. The models are handed out one at a time (InParallel): the abstract models (CardModel, RelicModel...) take longest and sit side by
    /// side in the list, so cut into ranges they'd be read one after another.
    /// </summary>
    internal static IReadOnlyList<ModelReadings> Readings(string branch) => ReadingsOf.GetOrAdd(branch, key => new(() =>
    {
        var code = BranchCode.Of(PathOf(key));
        var models = code.Models().Where(type => type.Namespace is not "MegaCrit.Sts2.Core.Models.Cards.Mocks").ToList();
        return InParallel(models, type =>
        {
            var context = new ReadingContext();
            return new ModelReadings(type, context, ReadEveryWay(type, code, context));
        });
    })).Value;

    /// <summary>
    /// Each item made into a result on the thread pool, the items handed out one at a time in the order given (never in ranges, so a run of long ones
    /// isn't left to one thread), the results in that order.
    /// </summary>
    internal static List<TResult> InParallel<TItem, TResult>(IReadOnlyList<TItem> items, Func<TItem, TResult> make)
    {
        var results = new TResult[items.Count];
        System.Collections.Concurrent.Partitioner.Create(Enumerable.Range(0, items.Count), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering)
            .AsParallel().ForAll(index => results[index] = make(items[index]));
        return results.ToList();
    }

    /// <summary>
    /// A model's code read every way the readers read a model (each of its methods' steps, what each returns, each out parameter, its questions to the fight's
    /// log, a card's multipliers), each reading's text in order: what <paramref name="context"/> counts, and what StoredReadTests compares. Only the ways
    /// <paramref name="only"/> holds for (by their place in that order) are read, the rest left with no text; every way when it's null.
    /// </summary>
    internal static List<WayRead> ReadEveryWay(Type type, BranchCode code, ReadingContext context, Func<int, bool>? only = null)
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var ways = new List<WayRead>();
        void Try(string way, Func<string> read)
        {
            if (only != null && !only(ways.Count))
            {
                ways.Add(new WayRead(Text: null, UsedAKeptRead: false, UsedAKeptHelper: false, TimeSpan.Zero));
                return;
            }
            var kept = context.KeptReadsUsed;
            var keptHelpers = context.KeptHelpersUsed;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string text;
            try { text = way + ": " + read(); }
            catch (Exception exception) { text = way + ": not read (" + exception.GetType().Name + ")"; /* the cuts it made so far still count */ }
            ways.Add(new WayRead(text, context.KeptReadsUsed != kept, context.KeptHelpersUsed != keptHelpers, clock.Elapsed));
        }
        static string Steps(ModelProgram program) =>
            string.Join("; ", program.All().Select(step => step is CommandStep command ? $"{command} ({string.Join(", ", command.Values)})" : step.ToString()));
        var methods = type.GetMethods(declared).Where(method => !method.IsAbstract).ToList();
        foreach (var name in methods.Select(method => method.Name).Distinct(StringComparer.Ordinal))
            Try(name, () => Steps(ProgramReader.Read(type, code.Read, name, context)));
        foreach (var method in methods)
        {
            if (method.ReturnType.FullName != "System.Void" && !method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal))
                Try(method + " returns", () => ProgramReader.ReadReturnedWays(type, method, code.Read, context).ToString()!);
            foreach (var parameter in method.GetParameters().Where(parameter => parameter.ParameterType.IsByRef && parameter.Name != null))
                Try(method + " out " + parameter.Name, () => ProgramReader.ReadOutWays(type, method, parameter.Name!, code.Read, context)?.ToString() ?? "none");
        }
        Try("history", () => string.Join("; ", ProgramReader.HistoryQueries(type, code.Read, context).Select(query => query.Method + " " + query.Query)));
        if (GameTypes.Derives(type, "CardModel"))
            Try("multipliers", () => string.Join("; ", ProgramReader.CalculatedMultipliers(type, code.Read, context).Select(pair => pair.Key + " " + pair.Value)));
        return ways;
    }
}
