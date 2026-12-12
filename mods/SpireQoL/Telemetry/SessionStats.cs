using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireQoL.Telemetry;

/// <summary>
/// One play session's counts (decision #108), from the event stream: turns and how each went, the audits' checks and why some were
/// skipped, the simulator's searches, the frame's waits and the mod's frame time. Sent once per session as a summary (SessionWatch),
/// so how often a cap or a mismatch comes up can be weighed against how often it could have.
///
/// A turn is classified when the next fight starts (or when the summary is taken: a check can come a frame or two after its fight
/// ended, for the killing play), worst first (decision #577: the one rule, which the dev dashboard's squares show through
/// <see cref="TurnCounted"/>):
/// <list type="bullet">
/// <item>mismatched: some check of the turn (its plays, or the enemy turn after it) didn't match;</item>
/// <item>capped: some search for the turn's boards stopped at a cap;</item>
/// <item>unchecked: some check was skipped for a gap (decisions #92, #578: SkipReason), or the forecast was never checked though the fight went
/// on. A skip with nothing to check (the fight ended) or one another check holds (what your turn's end pays, held by the enemy turn's
/// check, which decides the turn) is counted with its reason but doesn't make the turn unchecked;</item>
/// <item>clean: everything checked and matched (the fight's last turn has no enemy turn: its plays decide).</item>
/// </list>
/// Thread-safe: searches post from worker threads.
/// </summary>
public sealed class SessionStats
{
    /// <summary>Reason lists keep this many (the most frequent): a summary stays small whatever happens.</summary>
    public const int MaxReasons = 15;
    /// <summary>A frame where the mod took longer than this is slow (OverlayHost's own threshold for logging one).</summary>
    public const double SlowModFrameMs = 30;
    /// <summary>A gap between frames longer than this, with the mod's share small, is the game's own stall.</summary>
    public const double GameStallMs = 50;
    /// <summary>
    /// A fight frame where the mod took longer than this is over the budget of a frame at 165 fps (decision #407): a frame a player at that rate
    /// loses to the mod. Counted in fights only, where the mod's real work is.
    /// </summary>
    public const double BudgetModFrameMs = 6;

    /// <summary>A turn's why keeps this many of each (the first seen): a hover's worth.</summary>
    public const int MaxWhy = 8;

    private sealed class TurnRecord
    {
        public bool ForecastSeen;
        /// <summary>What decides the turn, in words: the mismatches, the caps, the gaps' skip reasons.</summary>
        public readonly List<string> Mismatches = new(), Caps = new(), Gaps = new();
        /// <summary>What was last posted for it (TurnCounted), so a change posts again.</summary>
        public string? PostedKind;
        public string PostedWhy = "";
    }

    private sealed class AuditCounts
    {
        public int Checked, Matched, Skipped;
        public readonly Dictionary<string, int> SkipReasons = new(), Mismatches = new();
    }

    private readonly object _lock = new();
    private readonly DateTime _startedUtc;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly (int Gen0, int Gen1, int Gen2, long Alloc, TimeSpan Pause) _gcAtStart;

    private int _combat; // the current fight's number (1 for the first), 0 before any
    private readonly Dictionary<int, TurnRecord> _turns = new();
    private int _combats, _turnsTotal, _clean, _unchecked, _capped, _mismatched, _players;
    private string _characters = "";
    private readonly AuditCounts _forecast = new(), _plays = new();
    /// <summary>The audits outside the turns (Audits.PerTurn false), by name: counted, never part of a turn's class.</summary>
    private readonly Dictionary<string, AuditCounts> _others = new();
    private readonly Dictionary<string, int> _caps = new(), _reports = new();
    private int _searches, _background, _cancelled;
    private long _copies, _cancelledCopies, _maxHeld;
    private string _slowestSearch = "";
    private readonly Histogram _searchMs = new(), _waitMs = new(), _unsettledMs = new(), _modFrameMs = new();
    private int _waitsMissed, _slowFrames, _gameStalls;
    private bool _inFight;
    private int _fightFrames, _overBudget, _run, _longestRun;
    private double _fightMs;
    private string _longestRunBy = "";
    private readonly Dictionary<string, int> _overBudgetBy = new(), _runBy = new();

    /// <summary>Where a turn's count goes when it changes (TurnCounted): the event stream in the game, a list in the tests.</summary>
    private readonly Action<DevEvent>? _post;

    public SessionStats(DateTime? startedUtc = null, Action<DevEvent>? post = null)
    {
        _post = post;
        _startedUtc = startedUtc ?? DateTime.UtcNow;
        _gcAtStart = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalAllocatedBytes(), GC.GetTotalPauseDuration());
    }

    /// <summary>The current fight's number, for SimJob.Context (0 before the first).</summary>
    public int Combat { get { lock (_lock) return _combat; } }

    /// <summary>Turns seen so far (the summary is sent only when there was one).</summary>
    public int Turns { get { lock (_lock) return _turnsTotal + _turns.Count; } }

    public void Post(DevEvent devEvent)
    {
        List<TurnCounted>? counted = null;
        lock (_lock)
        {
            Take(devEvent);
            if (_post != null && devEvent is TurnStarted or CheckDone or CheckSkipped or SearchDone { Cap: not null }) counted = Recount();
        }
        // Outside the lock: the stream's subscribers (this class among them) run on this thread.
        foreach (var turnCounted in counted ?? Enumerable.Empty<TurnCounted>()) _post!(turnCounted);
    }

    private void Take(DevEvent devEvent)
    {
        switch (devEvent)
        {
            case CombatStarted combatStarted:
                CloseTurns();
                _combat++;
                _combats++;
                _inFight = true;
                EndRun();
                _players = Math.Max(_players, combatStarted.Players);
                if (_characters.Length == 0) _characters = combatStarted.Characters;
                break;
            case CombatEnded:
                _inFight = false;
                EndRun();
                break; // its turns close when the next fight starts: the last play's check may still come
            case TurnStarted turnStarted:
                Turn(turnStarted.Turn);
                break;
            case CheckDone checkDone:
            {
                var auditCounts = Audit(checkDone.Audit);
                auditCounts.Checked++;
                if (!Audits.PerTurn(checkDone.Audit))
                {
                    if (checkDone.Matched) auditCounts.Matched++;
                    else Count(auditCounts.Mismatches, checkDone.Detail ?? "?");
                    break;
                }
                var rec = Turn(checkDone.Turn);
                if (checkDone.Audit == Audits.Forecast) rec.ForecastSeen = true;
                if (checkDone.Matched) auditCounts.Matched++;
                else
                {
                    Keep(rec.Mismatches, $"{(checkDone.Audit == Audits.Forecast ? "enemy turn" : checkDone.Audit)}: {checkDone.Detail ?? "?"}");
                    Count(auditCounts.Mismatches, checkDone.Detail ?? "?");
                }
                break;
            }
            case CheckSkipped checkSkipped:
            {
                var auditCounts = Audit(checkSkipped.Audit);
                auditCounts.Skipped++;
                // Every skip counted with its reason; one with nothing to check or held by another check says so.
                Count(auditCounts.SkipReasons, checkSkipped.Sorted switch
                {
                    SkipGroup.Expected => checkSkipped.Reason + " (expected)",
                    SkipGroup.Held => checkSkipped.Reason + " (held)",
                    _ => checkSkipped.Reason,
                });
                if (!Audits.PerTurn(checkSkipped.Audit)) break;
                var rec = Turn(checkSkipped.Turn);
                if (checkSkipped.Sorted == SkipGroup.Gap) Keep(rec.Gaps, checkSkipped.Reason);
                if (checkSkipped.Audit == Audits.Forecast) rec.ForecastSeen = true;
                break;
            }
            case SearchDone searchDone:
                _searches++;
                _copies += searchDone.Copies;
                if (searchDone.Cancelled)
                {
                    _cancelled++;
                    _cancelledCopies += searchDone.Copies;
                    break;
                }
                if (searchDone.Background) _background++;
                _maxHeld = Math.Max(_maxHeld, searchDone.PeakHeld);
                if (searchDone.Ms > _searchMs.Max) _slowestSearch = searchDone.Label;
                _searchMs.Add(searchDone.Ms);
                if (searchDone.Cap != null)
                {
                    Count(_caps, searchDone.Cap);
                    if (searchDone.Turn > 0 && searchDone.Combat == _combat) Keep(Turn(searchDone.Turn).Caps, $"{searchDone.Label}: {searchDone.Cap}");
                }
                break;
            case FrameWait frameWait:
                _waitMs.Add(frameWait.Ms);
                if (frameWait.Missed) _waitsMissed++;
                break;
            case Unsettled unsettled:
                _unsettledMs.Add(unsettled.Ms);
                break;
            case ReportSent reportSent:
                Count(_reports, reportSent.What);
                break;
        }
    }

    /// <summary>
    /// One frame: the mod's own time in it, the time since the frame before, and each feature's time in it (OverlayHost.FeatureMs: read only for a
    /// fight frame over the budget, for the feature that took most of it; "hook:" entries are the game's hooks, outside the frame's time).
    /// </summary>
    public void Frame(double modMs, double gapMs, IReadOnlyList<(string Id, double Ms)>? features = null)
    {
        lock (_lock)
        {
            _modFrameMs.Add(modMs);
            if (modMs > SlowModFrameMs) _slowFrames++;
            else if (gapMs > GameStallMs) _gameStalls++;
            if (!_inFight) return;
            _fightFrames++;
            _fightMs += gapMs;
            if (modMs <= BudgetModFrameMs)
            {
                EndRun();
                return;
            }
            _overBudget++;
            var costliest = Costliest(features);
            Count(_overBudgetBy, costliest);
            Count(_runBy, costliest);
            if (++_run <= _longestRun) return;
            _longestRun = _run;
            _longestRunBy = _runBy.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).First().Key;
        }
    }

    /// <summary>A run of fight frames over the budget ends.</summary>
    private void EndRun()
    {
        if (_run == 0) return;
        _run = 0;
        _runBy.Clear();
    }

    /// <summary>The feature that took most of a frame ("?" when none was timed).</summary>
    private static string Costliest(IReadOnlyList<(string Id, double Ms)>? features)
    {
        var (costliest, most) = ("?", 0.0);
        // By index: a foreach through the interface boxes an enumerator.
        for (var i = 0; features != null && i < features.Count; i++)
        {
            var (id, milliseconds) = features[i];
            if (milliseconds > most && !id.StartsWith("hook:", StringComparison.Ordinal)) (costliest, most) = (id, milliseconds);
        }
        return costliest;
    }

    private AuditCounts Audit(string name) => name switch
    {
        Audits.Forecast => _forecast,
        Audits.Play => _plays,
        _ => _others.TryGetValue(name, out var auditCounts) ? auditCounts : _others[name] = new AuditCounts(),
    };

    private TurnRecord Turn(int turn)
    {
        // A check with no turn (the fight just ended: no turn number to read) belongs to the fight's latest turn.
        if (turn <= 0 && _turns.Count > 0) turn = _turns.Keys.Max();
        if (!_turns.TryGetValue(turn, out var rec)) _turns[turn] = rec = new TurnRecord();
        return rec;
    }

    private static void Count(Dictionary<string, int> counts, string key) => counts[key] = (counts.TryGetValue(key, out var count) ? count : 0) + 1;

    /// <summary>A list of a turn's whys: each once, the first few.</summary>
    private static void Keep(List<string> whys, string why)
    {
        if (whys.Count < MaxWhy && !whys.Contains(why)) whys.Add(why);
    }

    /// <summary>
    /// A turn whose enemy turn came (a later turn started) with no check of it: nothing said why (an audit switched off, a gap in the
    /// audit itself). A gap, counted so it shows.
    /// </summary>
    private static bool NoCheckCame(TurnRecord turnRecord, bool last) => !turnRecord.ForecastSeen && !last;

    /// <summary>What a turn counts as (see the class summary). <paramref name="last"/>: the fight's last turn so far.</summary>
    private static string Classify(TurnRecord turnRecord, bool last)
        => turnRecord.Mismatches.Count > 0 ? "mismatched"
            : turnRecord.Caps.Count > 0 ? "capped"
            : turnRecord.Gaps.Count > 0 || NoCheckCame(turnRecord, last) ? "unchecked"
            : "clean";

    /// <summary>What made a turn what it counts as, in words: its mismatches, its caps, or its gaps (none for a clean turn).</summary>
    private static List<string> Why(TurnRecord turnRecord, string kind, bool last) => kind switch
    {
        "mismatched" => turnRecord.Mismatches,
        "capped" => turnRecord.Caps,
        "unchecked" => NoCheckCame(turnRecord, last) ? turnRecord.Gaps.Append(SkipReason.NoCheckCame.Text).ToList() : turnRecord.Gaps,
        _ => new List<string>(),
    };

    /// <summary>The current fight's turns whose count changed since it was last posted (TurnCounted), each marked posted.</summary>
    private List<TurnCounted>? Recount()
    {
        if (_turns.Count == 0) return null;
        List<TurnCounted>? changed = null;
        var last = _turns.Keys.Max();
        foreach (var (turn, rec) in _turns)
        {
            var kind = Classify(rec, turn == last);
            var why = Why(rec, kind, turn == last);
            var whyText = string.Join("\n", why);
            if (kind == rec.PostedKind && whyText == rec.PostedWhy) continue;
            (rec.PostedKind, rec.PostedWhy) = (kind, whyText);
            (changed ??= new()).Add(new TurnCounted(turn, kind, why.ToArray()));
        }
        return changed;
    }

    private void Tally(string kind)
    {
        _turnsTotal++;
        switch (kind)
        {
            case "mismatched": _mismatched++; break;
            case "capped": _capped++; break;
            case "unchecked": _unchecked++; break;
            default: _clean++; break;
        }
    }

    private void CloseTurns()
    {
        if (_turns.Count == 0) return;
        var last = _turns.Keys.Max();
        foreach (var (turn, rec) in _turns)
        {
            if (NoCheckCame(rec, turn == last))
            {
                _forecast.Skipped++;
                Count(_forecast.SkipReasons, SkipReason.NoCheckCame.Text);
            }
            Tally(Classify(rec, turn == last));
        }
        _turns.Clear();
    }

    /// <summary>
    /// The session so far: closed fights as classified, the open fight's turns as they stand (its last turn judged on its plays).
    /// Doesn't change the counts: safe to take mid-session (the file kept in case the game closes without saying so).
    /// </summary>
    public SessionSummary Summary(string ended, SessionInfo info)
    {
        lock (_lock)
        {
            int turns = _turnsTotal, clean = _clean, unchecked_ = _unchecked, capped = _capped, mismatched = _mismatched;
            var forecastSkipReasons = new Dictionary<string, int>(_forecast.SkipReasons);
            var forecastSkipped = _forecast.Skipped;
            if (_turns.Count > 0)
            {
                var last = _turns.Keys.Max();
                foreach (var (turn, rec) in _turns)
                {
                    turns++;
                    if (NoCheckCame(rec, turn == last))
                    {
                        forecastSkipped++;
                        Count(forecastSkipReasons, SkipReason.NoCheckCame.Text);
                    }
                    switch (Classify(rec, turn == last))
                    {
                        case "mismatched": mismatched++; break;
                        case "capped": capped++; break;
                        case "unchecked": unchecked_++; break;
                        default: clean++; break;
                    }
                }
            }
            static Dictionary<string, int> Top(Dictionary<string, int> counts)
                => counts.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).Take(MaxReasons)
                    .ToDictionary(entry => entry.Key, entry => entry.Value);
            AuditSummary Audit(AuditCounts auditCounts, int skipped, Dictionary<string, int> reasons)
                => new(auditCounts.Checked, auditCounts.Matched, skipped, Top(reasons), Top(auditCounts.Mismatches));
            var gcSummary = new GcSummary(
                GC.CollectionCount(0) - _gcAtStart.Gen0, GC.CollectionCount(1) - _gcAtStart.Gen1, GC.CollectionCount(2) - _gcAtStart.Gen2,
                Math.Round((GC.GetTotalPauseDuration() - _gcAtStart.Pause).TotalMilliseconds, 1),
                Math.Round((GC.GetTotalAllocatedBytes() - _gcAtStart.Alloc) / 1048576.0, 1));
            return new SessionSummary
            {
                Mod = info.Mod, Game = info.Game, Ended = ended, StartedUtc = _startedUtc,
                Minutes = Math.Round(_clock.Elapsed.TotalMinutes, 1), Players = Math.Max(_players, 1), Characters = _characters,
                Cores = Environment.ProcessorCount, OtherMods = info.OtherMods,
                Combats = _combats, Turns = turns, Clean = clean, Unchecked = unchecked_, Capped = capped, Mismatched = mismatched,
                Forecast = Audit(_forecast, forecastSkipped, forecastSkipReasons),
                Plays = Audit(_plays, _plays.Skipped, _plays.SkipReasons),
                Others = _others.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToDictionary(entry => entry.Key, entry => Audit(entry.Value, entry.Value.Skipped, entry.Value.SkipReasons)),
                Searches = new SearchSummary(_searches, _background, _cancelled, _copies, _cancelledCopies, _maxHeld, _slowestSearch,
                    _searchMs.Summary(), Top(_caps)),
                Waits = new WaitSummary(_waitsMissed, _waitMs.Summary()),
                Unsettled = _unsettledMs.Summary(),
                Frames = new FrameSummary(_slowFrames, _gameStalls, _modFrameMs.Summary()),
                FightFrames = new FightFrameSummary(_fightFrames, Math.Round(_fightMs / 1000, 2), _overBudget, _longestRun, _longestRunBy, Top(_overBudgetBy)),
                GarbageCollection = gcSummary,
                Reports = Top(_reports),
            };
        }
    }
}

/// <summary>What the game side knows about the session, for its summary.</summary>
public sealed record SessionInfo(string Mod, string Game, bool OtherMods);

/// <summary>
/// One session's summary as sent to Sentry (the event's "summary" extra, JSON) and kept on disk until it's sent (decision #108).
/// <see cref="FormatVersion"/> is its format (written "v"): the Sentry sync reads it, so a field's meaning never changes without bumping it.
/// </summary>
public sealed record SessionSummary
{
    public const int Format = 1;
    [JsonPropertyName("v")]
    public int FormatVersion { get; init; } = Format;
    public string Mod { get; init; } = "";
    public string Game { get; init; } = "";
    /// <summary>How it ended: "menu" (save and quit, or back to the menu after a run), "won", "died", "abandoned", "quit" (the game
    /// closed during a run), "unseen" (sent on the next launch: the game closed without the mod seeing it, a crash most likely).</summary>
    public string Ended { get; init; } = "";
    public DateTime StartedUtc { get; init; }
    public double Minutes { get; init; }
    public int Players { get; init; }
    public string Characters { get; init; } = "";
    public int Cores { get; init; }
    public bool OtherMods { get; init; }
    public int Combats { get; init; }
    public int Turns { get; init; }
    public int Clean { get; init; }
    public int Unchecked { get; init; }
    public int Capped { get; init; }
    public int Mismatched { get; init; }
    public AuditSummary Forecast { get; init; } = AuditSummary.Empty;
    public AuditSummary Plays { get; init; } = AuditSummary.Empty;
    /// <summary>The audits outside the turns (intent, potion, reminders, rest), by name.</summary>
    public Dictionary<string, AuditSummary> Others { get; init; } = new();
    public SearchSummary Searches { get; init; } = SearchSummary.Empty;
    public WaitSummary Waits { get; init; } = new(Missed: 0, new(Count: 0, P50: 0, P95: 0, P99: 0, Max: 0));
    public TimingSummary Unsettled { get; init; } = new(Count: 0, P50: 0, P95: 0, P99: 0, Max: 0);
    public FrameSummary Frames { get; init; } = new(Slow: 0, GameStalls: 0, new(Count: 0, P50: 0, P95: 0, P99: 0, Max: 0));
    public FightFrameSummary FightFrames { get; init; } = FightFrameSummary.Empty;
    [JsonPropertyName("gc")]
    public GcSummary GarbageCollection { get; init; } = new(Gen0: 0, Gen1: 0, Gen2: 0, PauseMs: 0, AllocatedMb: 0);
    public Dictionary<string, int> Reports { get; init; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        // Read by people and the Sentry sync, never put into a web page: apostrophes in reasons stay readable.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static SessionSummary? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<SessionSummary>(json, Options); }
        catch (JsonException) { return null; }
    }
}

public sealed record AuditSummary(int Checked, int Matched, int Skipped, Dictionary<string, int> SkipReasons, Dictionary<string, int> Mismatches)
{
    public static AuditSummary Empty => new(Checked: 0, Matched: 0, Skipped: 0, new(), new());
}

/// <summary>Searches that ended (Count includes the cancelled); Ms covers the ones not cancelled.</summary>
public sealed record SearchSummary(int Count, int Background, int Cancelled, long Copies, long CancelledCopies, long MaxHeld,
    string Slowest, TimingSummary Ms, Dictionary<string, int> Caps)
{
    public static SearchSummary Empty => new(Count: 0, Background: 0, Cancelled: 0, Copies: 0, CancelledCopies: 0, MaxHeld: 0, "", new(Count: 0, P50: 0, P95: 0, P99: 0, Max: 0), new());
}

public sealed record WaitSummary(int Missed, TimingSummary Ms);

/// <summary>The mod's own time per frame; Slow: frames over 30 ms; GameStalls: gaps over 50 ms with the mod's share small.</summary>
public sealed record FrameSummary(int Slow, int GameStalls, TimingSummary ModMs);

/// <summary>
/// The frames during fights against a 165 fps frame's budget (decision #407: the mod over SessionStats.BudgetModFrameMs): the fights' frames and
/// seconds (their frame rate: a capped game shows it), the frames over, the longest run of them in a row and the feature that took most of its
/// frames, and how many frames over each feature took most of. Over-budget frames spread thin are a cost on many boards; a long run is a heavy
/// board; one feature's many is where to look.
/// </summary>
public sealed record FightFrameSummary(int Frames, double Seconds, int OverBudget, int LongestRun, string LongestRunBy, Dictionary<string, int> OverBudgetBy)
{
    public static FightFrameSummary Empty => new(Frames: 0, Seconds: 0, OverBudget: 0, LongestRun: 0, "", new());

    /// <summary>The frame rate in fights (0 with no fight frames).</summary>
    [JsonIgnore] public double Fps => Seconds <= 0 ? 0 : Math.Round(Frames / Seconds);

    /// <summary>Frames over the budget per minute of fights.</summary>
    [JsonIgnore] public double OverBudgetPerMinute => Seconds <= 0 ? 0 : Math.Round(OverBudget * 60 / Seconds, 1);
}

/// <summary>Garbage collections during the session (the whole process: the game's too), their pauses, and bytes allocated (MB).</summary>
public sealed record GcSummary(int Gen0, int Gen1, int Gen2, double PauseMs, double AllocatedMb);
