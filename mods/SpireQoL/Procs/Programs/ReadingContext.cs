namespace SpireQoL.Procs.Programs;

/// <summary>
/// One reading's own context, made where the reading starts (at each ProgramReader entry point, which takes one as an optional argument) and handed to
/// every reader and flow it makes, so nothing is shared between readings (decision #107). It holds what the reading cut short (decision #779): a read of a
/// value that came back into itself, which the cycle guard stops at once, and a read past the depth limit (16 nested reads), each counted by the method
/// whose code it was reading (the catalog tests hold each model's cuts, ReaderCutTests, so a new cut fails a test where it would have passed as an
/// unknown with no reason); how many reads used a store kept from an earlier one (decision #789); and the check's switch that reads every store again
/// (decision #787). Named ReadCuts until it held more than the cuts (decision #791).
/// </summary>
public sealed class ReadingContext
{
    /// <summary>The unknown a read that came back into itself gives (the cycle guard's cut).</summary>
    public const string IntoItself = "value read into itself";

    /// <summary>The unknown a read past the depth limit gives.</summary>
    public const string PastTheDepthLimit = "value past the depth limit";

    /// <summary>
    /// Each local's store (and each merge of its stores) read again at every read of the local, never kept: the check that a store's value is the same
    /// wherever the local is read (decisions #774, #776, #784, #787: StoredReadTests reads every model both ways). Off in every reading but that check.
    /// </summary>
    public bool ReadsEveryStoreAgain { get; init; }

    /// <summary>
    /// How many reads got a local's store (or a merge of its stores) kept from an earlier read in the same flow, rather than reading it. A reading where
    /// this stays 0 reads the same with every store read again: nothing kept was used, and a store kept is read exactly as one read again is (from its
    /// own depth, with the same guard). So the check that reads again (StoredReadTests) reads again only the readings where it moved.
    /// </summary>
    public int KeptReadsUsed { get; private set; }

    internal void KeptReadUsed() => KeptReadsUsed++;

    private readonly Dictionary<string, int> _cycles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _pastTheDepthLimit = new(StringComparer.Ordinal);

    /// <summary>The reads the cycle guard stopped, by the method whose code was read ("RuinedHelmet.TryModifyPowerAmountReceived").</summary>
    public IReadOnlyDictionary<string, int> Cycles => _cycles;

    /// <summary>The reads the depth limit stopped, by the method whose code was read.</summary>
    public IReadOnlyDictionary<string, int> PastTheDepth => _pastTheDepthLimit;

    /// <summary>How many reads were cut, of either kind.</summary>
    public int CutCount => _cycles.Values.Sum() + _pastTheDepthLimit.Values.Sum();

    internal void Cycle(string site) => _cycles[site] = _cycles.GetValueOrDefault(site) + 1;

    internal void PastTheLimit(string site) => _pastTheDepthLimit[site] = _pastTheDepthLimit.GetValueOrDefault(site) + 1;

    /// <summary>What it cut, each method once, by kind ("cycle RuinedHelmet.TryModifyPowerAmountReceived"), in order: what a test holds.</summary>
    public IEnumerable<string> Sites() => _cycles.Keys.Select(site => "cycle " + site).Concat(_pastTheDepthLimit.Keys.Select(site => "depth " + site))
        .OrderBy(site => site, StringComparer.Ordinal);
}
