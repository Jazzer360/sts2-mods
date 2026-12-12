using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Where the program reader cuts a model's code short (decision #779), held on both branches: a read that comes back into itself (the cycle guard) and
/// one past the depth limit, each an unknown with its own reason. Every model's code is read every way the readers read a model (each of its methods'
/// steps, what each returns, each out parameter, its questions to the fight's log, a card's multipliers), each model with its own count (ReadCuts), and a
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
    /// given its properties as it's made (CardModel.OnPlayWrapper's card play, decision #788).
    /// </summary>
    private static readonly Dictionary<string, (int Cycles, int PastTheDepth, string? OnlyOn, string Why)> Reviewed = new(StringComparer.Ordinal)
    {
        ["FiendFire"] = (Cycles: 1, PastTheDepth: 0, OnlyOn: null, "its OnPlay's BeforeDamage lambda does scale += 0.1f: the closure field's one store reads the field (the cycle guard; the lambda only scales a VFX)"),
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EachModelIsCutOnlyWhereReviewed(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var models = Readings(branch);
        var cut = models.Select(model => (model.Type.Name, model.Cuts)).Where(model => model.Cuts.Count > 0).ToList();
        var differ = new List<string>();
        foreach (var (name, cuts) in cut)
        {
            var sites = string.Join(", ", cuts.Sites());
            if (!Reviewed.TryGetValue(name, out var reviewed) || (reviewed.OnlyOn ?? branch) != branch) differ.Add($"{name}: cut, not reviewed on {branch} ({sites})");
            else if (reviewed.Cycles != cuts.Cycles.Count || reviewed.PastTheDepth != cuts.PastTheDepth.Count)
                differ.Add($"{name}: {cuts.Cycles.Count} cycles and {cuts.PastTheDepth.Count} past the depth limit, reviewed {reviewed.Cycles} and {reviewed.PastTheDepth} ({sites})");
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
        var cuts = new ReadCuts();
        var ways = ProgramReader.ReadOutWays(helmet, hook, "modifiedAmount", code.Read, cuts);
        Assert.Equal(0, cuts.Count);
        Assert.NotNull(ways);
        Assert.DoesNotContain(ways!.Ways, way => way.Value.Parts().Any(part => part is UnknownValue));
        Assert.Contains(ways.Ways, way => way.Value.Parts().Any(part => part is ConstantValue { Value: 2 }));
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
        var cuts = new ReadCuts();
        var cards = ProgramReader.ReadReturnedWays(pool, pool.GetMethods(declared).Single(method => method.Name == "GenerateAllCards"), code.Read, cuts);
        Assert.Equal(0, cuts.Count);
        var array = Assert.IsType<ArrayValue>(Assert.Single(cards.Ways).Value);
        Assert.True(array.Items.Count > 80, $"{array.Items.Count} cards");
        Assert.All(array.Items, item => Assert.True(item is QueryValue { Name: "Card" }, item.ToString()));
        var neow = code.Models().Single(type => type.Name == "Neow");
        var options = ProgramReader.ReadReturnedWays(neow, neow.GetMethods(declared).Single(method => method.Name == "get_AllPossibleOptions"), code.Read, cuts);
        Assert.Equal(0, cuts.Count);
        var fills = Assert.Single(options.Ways).Value.Parts().OfType<QueryValue>().Count(query => query.Name is "Add" or "AddRange");
        Assert.True(fills >= 7, $"{fills} fills of Neow's options");
        Assert.DoesNotContain(Assert.Single(options.Ways).Value.Parts(), part => part is UnknownValue);
        ProgramReader.HistoryQueries(code.Models().Single(type => type.Name == "Darv"), code.Read, cuts);
        Assert.Equal(0, cuts.Count);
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
        var cuts = new ReadCuts();
        var wrapper = ProgramReader.Read(card, code.Read, "OnPlayWrapper", cuts);
        Assert.Equal(0, cuts.Count);
        var set = wrapper.Commands.SelectMany(command => command.Values).SelectMany(value => value.Parts()).OfType<QueryValue>().Select(query => query.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var property in new[] { "Card", "Player", "Target", "ResultPile", "Resources", "IsAutoPlay", "PlayIndex", "PlayCount" })
            Assert.Contains("set_" + property, set);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<IReadOnlyList<(Type Type, ReadCuts Cuts, List<string> Texts)>>> ReadingsOf = new(StringComparer.Ordinal);

    /// <summary>
    /// Every model of a branch (but the test cards) read every way, with its cuts and its readings' text: read once per test run, for these tests and
    /// StoredReadTests.
    /// </summary>
    internal static IReadOnlyList<(Type Type, ReadCuts Cuts, List<string> Texts)> Readings(string branch) => ReadingsOf.GetOrAdd(branch, key => new(() =>
    {
        var code = BranchCode.Of(PathOf(key));
        return code.Models().Where(type => type.Namespace is not "MegaCrit.Sts2.Core.Models.Cards.Mocks").AsParallel().AsOrdered().Select(type =>
        {
            var cuts = new ReadCuts();
            return (type, cuts, ReadEveryWay(type, code, cuts));
        }).ToList();
    })).Value;

    /// <summary>
    /// A model's code read every way the readers read a model (each of its methods' steps, what each returns, each out parameter, its questions to the fight's
    /// log, a card's multipliers), each reading's text in order: what <paramref name="cuts"/> counts, and what StoredReadTests compares.
    /// </summary>
    internal static List<string> ReadEveryWay(Type type, BranchCode code, ReadCuts cuts)
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var texts = new List<string>();
        void Try(string way, Func<string> read)
        {
            try { texts.Add(way + ": " + read()); }
            catch (Exception exception) { texts.Add(way + ": not read (" + exception.GetType().Name + ")"); /* the cuts it made so far still count */ }
        }
        static string Steps(ModelProgram program) =>
            string.Join("; ", program.All().Select(step => step is CommandStep command ? $"{command} ({string.Join(", ", command.Values)})" : step.ToString()));
        var methods = type.GetMethods(declared).Where(method => !method.IsAbstract).ToList();
        foreach (var name in methods.Select(method => method.Name).Distinct(StringComparer.Ordinal))
            Try(name, () => Steps(ProgramReader.Read(type, code.Read, name, cuts)));
        foreach (var method in methods)
        {
            if (method.ReturnType.FullName != "System.Void" && !method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal))
                Try(method + " returns", () => ProgramReader.ReadReturnedWays(type, method, code.Read, cuts).ToString()!);
            foreach (var parameter in method.GetParameters().Where(parameter => parameter.ParameterType.IsByRef && parameter.Name != null))
                Try(method + " out " + parameter.Name, () => ProgramReader.ReadOutWays(type, method, parameter.Name!, code.Read, cuts)?.ToString() ?? "none");
        }
        Try("history", () => string.Join("; ", ProgramReader.HistoryQueries(type, code.Read, cuts).Select(query => query.Method + " " + query.Query)));
        if (GameTypes.Derives(type, "CardModel"))
            Try("multipliers", () => string.Join("; ", ProgramReader.CalculatedMultipliers(type, code.Read, cuts).Select(pair => pair.Key + " " + pair.Value)));
        return texts;
    }
}
