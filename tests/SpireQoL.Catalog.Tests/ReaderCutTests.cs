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
    /// branch it's cut on when only one, and why. None feeds a reading: raised to 64, the limit changed no snapshot (round 212).
    /// </summary>
    private static readonly Dictionary<string, (int Cycles, int PastTheDepth, string? OnlyOn, string Why)> Reviewed = new(StringComparer.Ordinal)
    {
        ["FiendFire"] = (Cycles: 1, PastTheDepth: 0, OnlyOn: null, "its OnPlay's BeforeDamage lambda does scale += 0.1f: the closure field's one store reads the field (the cycle guard; the lambda only scales a VFX)"),
        ["CardModel"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "its OnPlayWrapper's state machine, a chain of values read back each through the last (reads whole by 64)"),
        ["ModelDb"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "AllSharedEvents: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Darv"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "its static constructor: its relic sets filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Neow"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "AllPossibleOptions: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["BadgePool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "CreateAll: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Glory"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllEncounters: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Hive"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllEncounters: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Overgrowth"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllEncounters: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["Underdocks"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllEncounters: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["SharedPotionPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllPotions: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["EventRelicPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllRelics: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["SharedRelicPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllRelics: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["ColorlessCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["CurseCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["DefectCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["EventCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (reads whole by 64)"),
        ["FoolCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: "beta", "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["IroncladCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["NecrobinderCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["RegentCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["SilentCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: null, "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (past 64 too)"),
        ["TokenCardPool"] = (Cycles: 0, PastTheDepth: 1, OnlyOn: "beta", "GenerateAllCards: its collection filled element by element, each read one deeper than the one before (reads whole by 64; main's is shorter)"),
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EachModelIsCutOnlyWhereReviewed(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var models = code.Models().Where(type => type.Namespace is not "MegaCrit.Sts2.Core.Models.Cards.Mocks").ToList();
        var cut = models.AsParallel().AsOrdered().Select(type => (type.Name, Cuts: CutsOf(type, code))).Where(model => model.Cuts.Count > 0).ToList();
        var differ = new List<string>();
        foreach (var (name, cuts) in cut)
        {
            var sites = string.Join(", ", cuts.Sites());
            if (!Reviewed.TryGetValue(name, out var reviewed) || (reviewed.OnlyOn ?? branch) != branch) differ.Add($"{name}: cut, not reviewed on {branch} ({sites})");
            else if (reviewed.Cycles != cuts.Cycles.Count || reviewed.PastTheDepth != cuts.PastTheDepth.Count)
                differ.Add($"{name}: {cuts.Cycles.Count} cycles and {cuts.PastTheDepth.Count} past the depth limit, reviewed {reviewed.Cycles} and {reviewed.PastTheDepth} ({sites})");
        }
        var names = models.Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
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

    /// <summary>A model's code read every way the readers read a model, its cuts counted.</summary>
    private static ReadCuts CutsOf(Type type, BranchCode code)
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var cuts = new ReadCuts();
        void Try(Action read)
        {
            try { read(); }
            catch (Exception) { /* not read this way: the cuts it made so far still count */ }
        }
        var methods = type.GetMethods(declared).Where(method => !method.IsAbstract).ToList();
        foreach (var name in methods.Select(method => method.Name).Distinct(StringComparer.Ordinal))
            Try(() => ProgramReader.Read(type, code.Read, name, cuts));
        foreach (var method in methods)
        {
            if (method.ReturnType.FullName != "System.Void" && !method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal))
                Try(() => ProgramReader.ReadReturnedWays(type, method, code.Read, cuts));
            foreach (var parameter in method.GetParameters().Where(parameter => parameter.ParameterType.IsByRef && parameter.Name != null))
                Try(() => ProgramReader.ReadOutWays(type, method, parameter.Name!, code.Read, cuts));
        }
        Try(() => ProgramReader.HistoryQueries(type, code.Read, cuts));
        if (GameTypes.Derives(type, "CardModel")) Try(() => ProgramReader.CalculatedMultipliers(type, code.Read, cuts));
        return cuts;
    }
}
