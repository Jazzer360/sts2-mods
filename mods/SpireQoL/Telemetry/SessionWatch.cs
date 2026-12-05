using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using SpireQoL.Sim;
using Sts2Mods.Core.Diagnostics;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Settings;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Telemetry;

/// <summary>
/// Play sessions (decision #108): from starting or continuing a run until it's left (save and quit, back to the menu after a win or
/// a death, abandoning it) or the game closes. During one, the event stream feeds a SessionStats (fights, turns, checks, searches,
/// waits, frame times); at its end, if it had a turn, its summary goes to Sentry as one Info event (ErrorReporter.Summary), which the
/// Sentry sync adds up per mod version in a pinned GitHub issue. Nothing is drawn: it only reads the run, the fight and the turn.
///
/// The summary so far is kept in a file next to the settings, rewritten at each turn and fight: a session the mod never saw end (the
/// game crashed, or closed without running its exit handlers) is sent on the next launch, marked "unseen", so crashes don't drop
/// out of the counts.
/// </summary>
public sealed class SessionWatch : IFeature, IFrameFeature
{
    public string Id => "session-summary";
    public string DisplayName => "Session Summary (log only)";
    public bool EnabledByDefault => true;

    private static volatile SessionStats? _current;

    /// <summary>Where the game is (the dev dashboard's state): in a run or not, the fight, your turn.</summary>
    public static object Where { get; private set; } = new { inRun = false };

    /// <summary>The session's counts so far (the dev dashboard's state), or null outside a session.</summary>
    public static SessionSummary? Live() => _current?.Summary("live", Info());

    private object? _run;
    private object? _combat;
    private int _turn;
    private long _unsettledSince;
    private bool _abandoned, _gameOver, _endSeen, _won;

    /// <summary>RunManager.HasRunEnded: beta only (decision #163); main tells a run's end apart from game over and abandoning only.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool RunEnded(RunManager runManager) => runManager.HasRunEnded;

    private static readonly Func<RunManager, bool>? HasRunEnded = BetaOnly.Gate<Func<RunManager, bool>>(RunEnded);

    /// <summary>RunManager's private State (the run itself: a new object per run), read every frame, so looked up once.
    /// Missing (a game update renamed it): Sts2State.Private reads it, and says so once.</summary>
    private static readonly PropertyInfo? RunStateProperty = typeof(RunManager).GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance);

    private static string PendingPath => Path.Combine(
        Path.GetDirectoryName(JsonSettingsFile<QolSettings>.DefaultPathFor(typeof(ModEntry), ModEntry.Id)) ?? AppContext.BaseDirectory,
        ModEntry.Id + ".session.json");

    public void Apply(Harmony harmony)
    {
    }

    public void Attach(OverlayHost host)
    {
        DevEvents.OnError = ex => ModEntry.Log.Warn($"[session] the event stream's counter threw (later events still count): {ex.Message}");
        DevEvents.Posted += devEvent => _current?.Post(devEvent);
        host.FrameMeasured += (modMs, gapMs) => _current?.Frame(modMs, gapMs, host.FeatureMs);
        if (ErrorReporter.Instance is { } reporter)
            reporter.Sent += (fingerprint, id) => DevEvents.Post(new ReportSent(fingerprint[0] == "mismatch" && fingerprint.Length > 1 ? fingerprint[1] : fingerprint[0], id));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => End("quit", flush: true);
        SendUnseen();
    }

    public void OnFrame(OverlayHost host)
    {
        var runManager = RunManager.Instance;
        var run = runManager is { IsInProgress: true }
            ? RunStateProperty != null ? RunStateProperty.GetValue(runManager) : Sts2State.Private<RunState?>(runManager, "State", fallback: null)
            : null;
        if (!ReferenceEquals(run, _run))
        {
            if (_run != null) End(HowItEnded());
            Where = new { inRun = run != null };
            _run = run;
            if (run != null) Begin();
        }
        if (_current is not { } stats || runManager == null) return;

        if (runManager.IsAbandoned) _abandoned = true;
        if (runManager.IsGameOver) _gameOver = true;
        if (!_endSeen && HasRunEnded?.Invoke(runManager) == true)
        {
            // A win ends the run in the victory room (RunManager.WinRun: OnEnded, then every player killed for the ending, which can
            // land before this look, so "everyone dead" alone said died after a win); a death ends it with everyone dead.
            _endSeen = true;
            _won = (run as RunState)?.CurrentRoom is { IsVictoryRoom: true } || !runManager.IsGameOver;
        }

        var otherCombat = Sts2State.Combat;
        if (!ReferenceEquals(otherCombat, _combat))
        {
            if (_combat != null) DevEvents.Post(new CombatEnded());
            _combat = otherCombat;
            _turn = 0;
            if (otherCombat != null)
            {
                var me = Sts2State.Me;
                var players = otherCombat.Players.ToList();
                DevEvents.Post(new CombatStarted(otherCombat.Encounter?.GetType().Name ?? "?", players.Count,
                    string.Join(", ", players.OrderBy(player => player == me ? 0 : 1).Select(player => player.Character.GetType().Name))));
                SavePending(stats);
            }
        }
        var playerTurn = otherCombat != null && Sts2State.IsPlayerTurn;
        var turn = playerTurn ? Sts2State.TurnNumber : 0;
        if (playerTurn && turn != _turn)
        {
            _turn = turn;
            DevEvents.Post(new TurnStarted(turn));
            SavePending(stats);
        }
        Interlocked.Exchange(ref SimJob.Context, playerTurn ? SearchDone.ContextOf(stats.Combat, turn) : 0);
        // Made again only when it changes (decision #177: an object every frame was garbage on a steady board).
        var where = (InCombat: otherCombat != null, Encounter: otherCombat?.Encounter?.GetType(), stats.Combat, Turn: Sts2State.TurnNumber, PlayerTurn: playerTurn);
        if (DevDashboard.Running && where != _where)
        {
            _where = where;
            Where = new { inRun = true, inCombat = where.InCombat, encounter = where.Encounter?.Name, combat = where.Combat, turn = where.Turn, playerTurn };
        }

        // The progress bar's spells (searches still running on your turn): how long until the board settles.
        var running = playerTurn && SimJob.Progress().Count > 0;
        if (running && _unsettledSince == 0) _unsettledSince = Stopwatch.GetTimestamp();
        else if (!running && _unsettledSince != 0)
        {
            DevEvents.Post(new Unsettled(Stopwatch.GetElapsedTime(_unsettledSince).TotalMilliseconds));
            _unsettledSince = 0;
        }
    }

    private static (bool InCombat, Type? Encounter, int Combat, int Turn, bool PlayerTurn) _where;

    private void Begin()
    {
        _current = new SessionStats(post: DevEvents.Post);
        _combat = null;
        _turn = 0;
        _unsettledSince = 0;
        _abandoned = _gameOver = _endSeen = _won = false;
        ModEntry.Log.Detail("[session] started");
    }

    private string HowItEnded()
        => _abandoned ? "abandoned" : _endSeen ? (_won ? "won" : "died") : _gameOver ? "died" : "menu";

    private static void End(string how, bool flush = false)
    {
        var stats = _current;
        _current = null;
        Interlocked.Exchange(ref SimJob.Context, 0);
        if (stats == null) return;
        try
        {
            if (stats.Turns == 0)
            {
                DeletePending();
                ModEntry.Log.Detail($"[session] ended ({how}) with no fight turns: no summary");
                return;
            }
            var summary = stats.Summary(how, Info());
            ModEntry.Log.Detail($"[session] ended ({how}): {Line(summary)}");
            Send(summary, flush);
            DeletePending();
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[session] couldn't finish the session's summary: {ex.Message}");
        }
    }

    /// <summary>The summary's main counts on one line, for the game log.</summary>
    public static string Line(SessionSummary sessionSummary)
        => $"{sessionSummary.Combats} fights, {sessionSummary.Turns} turns ({sessionSummary.Clean} clean, {sessionSummary.Unchecked} unchecked, {sessionSummary.Capped} capped, {sessionSummary.Mismatched} mismatched); " +
           $"forecasts {sessionSummary.Forecast.Matched}/{sessionSummary.Forecast.Checked} matched, {sessionSummary.Forecast.Skipped} skipped; plays {sessionSummary.Plays.Matched}/{sessionSummary.Plays.Checked} matched, " +
           $"{sessionSummary.Plays.Skipped} checks skipped; {sessionSummary.Searches.Count} searches ({sessionSummary.Searches.Background} in the background, {sessionSummary.Searches.Cancelled} cancelled, " +
           $"slowest {sessionSummary.Searches.Ms.Max} ms); mod frame time p95 {sessionSummary.Frames.ModMs.P95} ms, {sessionSummary.Frames.Slow} slow frames; " +
           FightFramesLine(sessionSummary.FightFrames);

    /// <summary>The fights' frames against the 165 fps budget (decision #407), for the summary's line.</summary>
    private static string FightFramesLine(FightFrameSummary fights)
        => fights.Frames == 0 ? "no fight frames"
            : $"in fights {fights.Fps} fps, {fights.OverBudget} frames over the 165 fps budget ({fights.OverBudgetPerMinute} a minute; longest run {fights.LongestRun}"
              + (fights.LongestRun > 0 ? $", mostly {fights.LongestRunBy}" : "") + ")"
              + (fights.OverBudgetBy.Count > 0 ? "; by " + string.Join(", ", fights.OverBudgetBy.Take(3).Select(entry => $"{entry.Key} {entry.Value}")) : "");

    private static SessionInfo Info()
    {
        var tags = ErrorReporter.Instance?.Tags;
        bool others;
        try { others = OtherMods.Loaded(typeof(ModEntry).Assembly).Count > 0; } catch { others = false; }
        return new SessionInfo(tags?.GetValueOrDefault("mod_version") ?? "?", tags?.GetValueOrDefault("game_version") ?? "?", others);
    }

    private static void Send(SessionSummary sessionSummary, bool flush)
    {
        // The developer's game (decision #108): kept in the dev folder, never sent.
        if (ModEntry.DevMode)
        {
            DevDashboard.SaveSession(sessionSummary);
            return;
        }
        if (ErrorReporter.Instance is not { Enabled: true } reporter) return;
        var tags = new Dictionary<string, string>
        {
            ["ended"] = sessionSummary.Ended,
            ["players"] = sessionSummary.Players.ToString(),
            ["characters"] = sessionSummary.Characters,
            // The session's own versions (a summary sent on a later launch may be from an older build).
            ["mod_version"] = sessionSummary.Mod,
            ["game_version"] = sessionSummary.Game,
        };
        reporter.Summary("Session summary", "session", tags,
            new Dictionary<string, string> { ["summary"] = sessionSummary.ToJson(), ["summary_line"] = Line(sessionSummary) }, flush);
    }

    private static readonly object PendingLock = new();

    /// <summary>The summary so far, in case the game closes without the mod seeing it (written off the game's thread).</summary>
    private static void SavePending(SessionStats stats)
    {
        string json;
        try { json = stats.Summary("unseen", Info()).ToJson(); }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[session] couldn't take the summary so far: {ex.Message}");
            return;
        }
        var path = PendingPath;
        Task.Run(() =>
        {
            try
            {
                // One write at a time: a fight and its first turn save in the same frame, and two writers on one .tmp collide.
                lock (PendingLock)
                {
                    var tmp = path + ".tmp";
                    File.WriteAllText(tmp, json);
                    File.Move(tmp, path, overwrite: true);
                }
            }
            catch (Exception ex)
            {
                ModEntry.Log.Warn($"[session] couldn't keep the summary so far: {ex.Message}");
            }
        });
    }

    private static void DeletePending()
    {
        try { File.Delete(PendingPath); } catch { /* nothing to keep */ }
    }

    /// <summary>A session from an earlier launch that never ended in the mod's sight: sent now, then forgotten.</summary>
    private static void SendUnseen()
    {
        try
        {
            if (!File.Exists(PendingPath)) return;
            var sessionSummary = SessionSummary.FromJson(File.ReadAllText(PendingPath));
            DeletePending();
            if (sessionSummary is not { Turns: > 0 }) return;
            ModEntry.Log.Detail($"[session] the last launch's session wasn't seen ending (a crash, or the game closed early): {Line(sessionSummary)}");
            Send(sessionSummary with { Ended = "unseen" }, flush: false);
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[session] couldn't read the last launch's session: {ex.Message}");
        }
    }
}
