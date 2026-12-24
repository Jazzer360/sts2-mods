using Godot;
using Sts2Mods.Core.Features;

namespace Sts2Mods.Core.Ui;

/// <summary>
/// Owns the mod's overlay CanvasLayer and the per-frame loop.
///  - Creates a CanvasLayer under the scene tree root (survives scene changes).
///  - Calls every IFrameFeature each frame; a feature that keeps throwing is turned off.
///  - Handles hotkeys: toggle layout lock, hide all overlays.
/// </summary>
public sealed class OverlayHost
{
    private const int MaxErrorsBeforeDisable = 5;

    private readonly ModLog _log;
    private readonly List<(string Id, IFrameFeature Feature)> _features = new();
    private readonly Dictionary<string, int> _errors = new();
    private readonly List<(string Id, Action Action)> _lateFrame = new();
    private readonly List<MovableWidget> _widgets = new();
    private readonly Dictionary<Key, bool> _keyWasDown = new();

    private Label? _toast;
    private ulong _toastUntilMs;

    public OverlayHost(string modId, ModLog log)
    {
        ModId = modId;
        _log = log;
    }

    public string ModId { get; }
    public ModLog Log => _log;
    public CanvasLayer? Layer { get; private set; }

    /// <summary>When unlocked, widgets can be dragged, scaled and reset.</summary>
    public bool LayoutUnlocked { get; private set; }

    /// <summary>When true, every overlay is hidden (hotkey).</summary>
    public bool HideAll { get; private set; }

    /// <summary>
    /// When this returns true the floating widgets hide, so game screens opened on top of combat
    /// (pause menu, pile views, rewards, map) aren't covered. Card decorations live on the card
    /// nodes themselves, so they already sit underneath those screens.
    /// </summary>
    public Func<bool>? SuppressWhen { get; set; }

    public bool Suppressed { get; private set; }

    /// <summary>
    /// When this returns true while suppressed, the screen on top is a card choice the fight is still behind: widgets that ask for it
    /// (MovableWidget.ShowsOverCardChoice) stay up.
    /// </summary>
    public Func<bool>? CardChoiceWhen { get; set; }

    public bool InCardChoice { get; private set; }

    public Key UnlockLayoutKey { get; set; } = Key.F8;
    public Key HideAllKey { get; set; } = Key.F9;

    /// <summary>Seconds since start, for pulse/flash animations.</summary>
    public static float Time => (float)(Godot.Time.GetTicksMsec() / 1000.0);

    public Vector2 ViewportSize => Layer?.GetViewport()?.GetVisibleRect().Size ?? new Vector2(1920, 1080);

    /// <summary>Raised when a widget is moved, scaled or reset, so the mod can save.</summary>
    public event Action? LayoutChanged;

    public void AddFeature(string id, IFrameFeature feature) => _features.Add((id, feature));

    /// <summary>
    /// Settings lookup: is this feature switched on right now? A feature switched off is skipped
    /// each frame and its widgets are hidden, so features can be toggled while the game runs.
    /// Null = all on.
    /// </summary>
    public Func<string, bool>? FeatureEnabled { get; set; }

    private readonly Dictionary<MovableWidget, string> _widgetOwner = new();
    private readonly List<(Key Key, Action Action)> _hotkeys = new();
    private string? _running; // feature whose Attach/OnFrame is running (owns widgets created now)

    /// <summary>Runs <paramref name="action"/> when <paramref name="key"/> is pressed (polled each frame).</summary>
    public void AddHotkey(Key key, Action action) => _hotkeys.Add((key, action));

    private bool IsOn(string id)
    {
        try { return FeatureEnabled?.Invoke(id) ?? true; }
        catch { return true; }
    }

    /// <summary>Late-frame errors by exception type and site, so a failure repeated every frame is logged once and then counted.</summary>
    private readonly Dictionary<string, int> _lateErrors = new();

    /// <summary>Runs after all features each frame (e.g. a shared renderer), timed under its own name.</summary>
    public void AddLateFrame(string id, Action action) => _lateFrame.Add((id, action));

    private readonly List<(string Id, double Ms, double Kb)> _parts = new();

    // ---- the mod's code in the game's hooks (Harmony patches, the game's events): outside the frame's run, so the frame's own
    // times can't see it. Timed where it runs (TimeHook) and shown with the next frame's times as "hook:<id>".
    private static readonly List<(string Id, double Ms, double Kb)> HookTimes = new();
    private static readonly Dictionary<string, string> HookEntries = new(StringComparer.Ordinal);
    private static int _mainThread, _hookDepth;

    /// <summary>
    /// The entry dev mode's own checks are counted under (decision #177): a feature's time and memory on a frame where it ran one (a
    /// result worked out again to check what was reused, which players' builds never do), so every feature's own numbers are a player's.
    /// </summary>
    public const string DevChecksId = "dev-checks";
    private static int _devWork;

    /// <summary>Dev mode's check ran in the code being timed: its time and memory go under <see cref="DevChecksId"/>.</summary>
    public static void CountDevWork() => _devWork++;
    private static double _hookMsSinceFrame;

    /// <summary>
    /// Times the mod's code in one of the game's hooks until disposed (<c>using var timing = OverlayHost.TimeHook("proc-audit");</c>):
    /// its time and memory join the next frame's feature times as "hook:<paramref name="id"/>", and the slow-frame log says how much
    /// of a long frame was the mod's hooks. Only the outermost hook on the game's thread counts, and nothing inside the frame's own
    /// run (that time is already its feature's). Allocates nothing.
    /// </summary>
    public static HookTiming TimeHook(string id) => new(id);

    /// <summary>One hook's timing (TimeHook).</summary>
    public readonly struct HookTiming : IDisposable
    {
        private readonly string? _id;
        private readonly ulong _startUs;
        private readonly long _allocatedBefore;
        private readonly int _devWorkBefore;

        internal HookTiming(string id)
        {
            if (InFrameRun || System.Environment.CurrentManagedThreadId != _mainThread || _hookDepth++ > 0)
            {
                _id = null;
                _startUs = 0;
                _allocatedBefore = 0;
                _devWorkBefore = 0;
                return;
            }
            _id = id;
            _startUs = Godot.Time.GetTicksUsec();
            _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            _devWorkBefore = _devWork;
        }

        public void Dispose()
        {
            if (System.Environment.CurrentManagedThreadId != _mainThread || InFrameRun) return;
            _hookDepth = Math.Max(0, _hookDepth - 1);
            if (_id == null) return;
            var milliseconds = (Godot.Time.GetTicksUsec() - _startUs) / 1000.0;
            _hookMsSinceFrame += milliseconds;
            HookTimes.Add((_devWork != _devWorkBefore ? DevChecksId : _id, milliseconds, KbSince(_allocatedBefore)));
        }
    }

    /// <summary>The hooks' times since the last frame join this frame's feature times, one entry per hook id.</summary>
    private void TakeHookTimes()
    {
        foreach (var (id, milliseconds, kilobytes) in HookTimes)
        {
            // Named once per hook (a string made every frame would be garbage of its own).
            if (!HookEntries.TryGetValue(id, out var entry)) HookEntries[id] = entry = id == DevChecksId ? id : "hook:" + id;
            AddEntry(entry, milliseconds, kilobytes);
        }
        HookTimes.Clear();
    }

    /// <summary>
    /// Something the slow-frame log adds about a long frame the game took (the dev dashboard: the engine's shader compiles since the
    /// frame before), or null.
    /// </summary>
    public Func<string?>? StallNote { get; set; }

    /// <summary>
    /// Time the running feature (or late-frame callback) spent on one part of its work this frame, in ms: shown as its own entry
    /// in the frame's feature times (the slow-frame log, the dev dashboard) and taken out of the feature's own. Parts with the same
    /// id add up.
    /// </summary>
    public void AddPartTime(string id, double milliseconds, double kilobytes = 0)
    {
        if (InFrameRun) _parts.Add((id, milliseconds, kilobytes)); // outside the frame's run (a game callback) there's no feature to take it from
    }

    /// <summary>
    /// Times one part of the running feature until disposed (<c>using var part = host.Part("rest-preview:read");</c>): its own entry in the
    /// frame's times and memory, taken out of the feature's (AddPartTime), so the dev dashboard's steady table names the part that
    /// allocates (decision #177). A struct: nothing made to time it.
    /// </summary>
    public PartTiming Part(string id) => new(this, id);

    /// <summary>One part's timing (Part).</summary>
    public readonly struct PartTiming : IDisposable
    {
        private readonly OverlayHost _host;
        private readonly string _id;
        private readonly ulong _startUs;
        private readonly long _allocatedBefore;

        internal PartTiming(OverlayHost host, string id)
        {
            _host = host;
            _id = id;
            _startUs = Godot.Time.GetTicksUsec();
            _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        }

        public void Dispose() => _host.AddPartTime(_id, (Godot.Time.GetTicksUsec() - _startUs) / 1000.0, KbSince(_allocatedBefore));
    }

    /// <summary>
    /// True while the mod's frame run is going (features' OnFrame): the game changes nothing in between, so what's read once in it
    /// holds for the rest of it. False in a game callback (a hook mid-frame), where the board may have just changed.
    /// </summary>
    public static bool InFrameRun => _frameRunThread == System.Environment.CurrentManagedThreadId;

    /// <summary>A frame run is over, on its thread: what was kept for it goes.</summary>
    public static event Action? FrameRunOver;

    /// <summary>The thread a frame run is going on (the game's), 0 between runs: a worker's work at the same moment is never in it.</summary>
    private static int _frameRunThread;

    /// <summary>Runs <paramref name="run"/> as the frame's run.</summary>
    internal static void AsFrameRun(Action run)
    {
        _frameRunThread = System.Environment.CurrentManagedThreadId;
        try { run(); }
        finally
        {
            _frameRunThread = 0;
            FrameRunOver?.Invoke();
        }
    }

    /// <summary>
    /// Runs one piece of the frame and records its time and memory under <paramref name="id"/> (AddTimed). The work gets its state
    /// passed in, so a static lambda does it: nothing is allocated per frame to time it.
    /// </summary>
    private void Timed<T>(string id, T state, Action<T> run)
    {
        var start = Godot.Time.GetTicksUsec();
        var alloc = GC.GetAllocatedBytesForCurrentThread();
        var devWork = _devWork;
        run(state);
        AddTimed(_devWork != devWork ? DevChecksId : id, (Godot.Time.GetTicksUsec() - start) / 1000.0, KbSince(alloc));
    }

    /// <summary>A feature's time this frame, less the parts it timed on its own (each its own entry).</summary>
    private void AddTimed(string id, double milliseconds, double kilobytes)
    {
        foreach (var (part, partMs, partKb) in _parts)
        {
            AddEntry(part, partMs, partKb);
            milliseconds -= partMs;
            kilobytes -= partKb;
        }
        _parts.Clear();
        AddEntry(id, Math.Max(0, milliseconds), Math.Max(0, kilobytes));
    }

    /// <summary>Adds to an entry of the frame's times and memory, or starts it (a plain loop: a lambda capturing the id is garbage every call).</summary>
    private void AddEntry(string id, double milliseconds, double kilobytes)
    {
        for (var i = 0; i < _featureMs.Count; i++)
            if (_featureMs[i].Id == id)
            {
                _featureMs[i] = (id, _featureMs[i].Ms + milliseconds);
                _featureKb[i] = (id, _featureKb[i].Kb + kilobytes);
                return;
            }
        _featureMs.Add((id, milliseconds));
        _featureKb.Add((id, kilobytes));
    }

    /// <summary>Memory this thread allocated since <paramref name="start"/>, in KB (GC.GetAllocatedBytesForCurrentThread: no allocation itself).</summary>
    private static double KbSince(long start) => (GC.GetAllocatedBytesForCurrentThread() - start) / 1024.0;

    internal void RegisterWidget(MovableWidget widget)
    {
        _widgets.Add(widget);
        if (_running != null) _widgetOwner[widget] = _running;
    }

    /// <summary>False when the feature that made this widget is switched off.</summary>
    internal bool OwnerOn(MovableWidget widget) => !_widgetOwner.TryGetValue(widget, out var id) || IsOn(id);

    internal void RaiseLayoutChanged() => LayoutChanged?.Invoke();

    /// <summary>Hooks the frame loop. Safe to call from the mod initializer.</summary>
    public void Start()
    {
        Callable.From(StartOnMainThread).CallDeferred();
    }

    private void StartOnMainThread()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
        {
            _log.Error("no SceneTree; overlays disabled");
            return;
        }

        _mainThread = System.Environment.CurrentManagedThreadId;
        Layer = new CanvasLayer { Name = GodotNames.Name(ModId + "_Overlay"), Layer = 10 };
        tree.Root.AddChild(Layer);

        WidgetRoot = new Control { Name = GodotNames.Name(ModId + "_Widgets"), MouseFilter = Control.MouseFilterEnum.Ignore };
        Layer.AddChild(WidgetRoot);

        _toast = UiKit.Label("", size: 20, Colors.White);
        _toast.Position = new Vector2(24, 24);
        _toast.Visible = false;
        Layer.AddChild(_toast);

        foreach (var (id, feature) in _features)
        {
            _running = id;
            try
            {
                feature.Attach(this);
            }
            catch (Exception ex)
            {
                _errors[id] = MaxErrorsBeforeDisable;
                _log.Error($"[{id}] failed to attach; feature turned off. {ex}");
                Diagnostics.ErrorReporter.Instance?.Exception(ex, id + ".Attach");
            }
        }

        _running = null;
        tree.ProcessFrame += OnFrame;
        _log.Info($"overlay ready ({_features.Count} frame features). {UnlockLayoutKey}: unlock layout, {HideAllKey}: hide all");
    }

    // ---- slow frames: the mod's own time per frame (logged, and reported when it's ours), and frames the game
    // itself stalled on (logged only: a slow PC or the game's own work is nothing for us to fix).
    /// <summary>The mod's work in one frame above this is logged, every time (about 30 fps).</summary>
    private const double SlowModFrameMs = 30;
    /// <summary>
    /// The mod's work in one frame above this is reported (a stutter on its own, 20 fps): grouped by the slowest
    /// feature, from that feature's second such frame this session (the first can be its code's warm-up).
    /// </summary>
    private const double ReportModFrameMs = 50;
    /// <summary>The mod's work in one frame above this is a freeze: reported the first time, warm-up or not.</summary>
    private const double FreezeMs = 1000;
    /// <summary>A whole frame (the gap between two frames) above this, with the mod's share small, is logged (the
    /// game caps its frame rate at 30 in the background, so lower would log every frame there).</summary>
    private const double SlowGameFrameMs = 50;
    /// <summary>The game's own slow frames are logged at most this often, with a count of the ones in between.</summary>
    private const ulong GameStallLogIntervalMs = 2000;
    private readonly List<(string Id, double Ms)> _featureMs = new();
    private readonly List<(string Id, double Kb)> _featureKb = new();
    private readonly Dictionary<string, int> _slowByFeature = new();
    /// <summary>What a slow frame is reported under where a garbage collection's pause made it one.</summary>
    private const string GarbageCollection = "garbage-collection";
    /// <summary>What held up the mod's work in this frame, and everything since the frame before.</summary>
    private readonly FrameHold _runHold = new(), _gapHold = new();
    private ulong _lastFrameStartUs, _lastStallLogMs;
    private double _lastModMs;
    private int _stallsSkipped;

    /// <summary>
    /// Every frame: the mod's own time in it and the time since the frame before, in ms (decision #108: the session's frame-time
    /// counts). Listeners run on the game's thread inside the frame, so they must be quick; if one throws, the frame goes on.
    /// </summary>
    public event Action<double, double>? FrameMeasured;

    /// <summary>The last frame's time per feature (and each late-frame job, "widgets"), in ms: read inside FrameMeasured.</summary>
    public IReadOnlyList<(string Id, double Ms)> FeatureMs => _featureMs;

    /// <summary>The last frame's memory allocated on the game's thread per feature (and each late-frame job, "widgets"), in KB.</summary>
    public IReadOnlyList<(string Id, double Kb)> FeatureKb => _featureKb;

    /// <summary>A slow frame of the mod's own: logged, and reported from a feature's second one this session.</summary>
    private void ModFrameSlow(double modMs, double gapMs, FrameHold.Held held)
    {
        var times = FeatureTimes();
        var note = held.Note(modMs) is { Length: > 0 } heldBy ? "; " + heldBy : "";
        _log.Detail($"[perf] slow frame: the mod took {modMs:0} ms ({times}{note})");
        if (modMs <= ReportModFrameMs) return;
        // One a collection's pause made slow is the collections', wherever it fell: never the feature's that was running.
        var top = modMs - held.PauseMs <= ReportModFrameMs ? GarbageCollection : _featureMs.Where(timing => !timing.Id.StartsWith("hook:", StringComparison.Ordinal)).OrderByDescending(timing => timing.Ms).FirstOrDefault().Id ?? "?";
        var slowFrames = _slowByFeature[top] = (_slowByFeature.TryGetValue(top, out var prev) ? prev : 0) + 1;
        // A freeze (a second or more) is reported the first time: no warm-up takes that long.
        if (slowFrames < 2 && modMs < FreezeMs) return;
        Diagnostics.ErrorReporter.Instance?.Mismatch("perf", $"Slow frame: {top}", new[] { "slow-frame", top },
            $"The mod's own work took {modMs:0} ms in one frame ({times}{note}); {gapMs:0} ms since the frame before. Slow frame {slowFrames} from {top} this session.",
            tags: new Dictionary<string, string> { ["source"] = top, ["check"] = "slow-frame" });
    }

    private void OnFrame()
    {
        var start = Godot.Time.GetTicksUsec();
        var gapMs = _lastFrameStartUs == 0 ? 0 : (start - _lastFrameStartUs) / 1000.0;
        var prevModMs = _lastModMs;
        var gapHeld = _lastFrameStartUs == 0 ? default : _gapHold.Until(gapMs);
        _gapHold.Start();
        _runHold.Start();
        _lastFrameStartUs = start;
        _featureMs.Clear();
        _featureKb.Clear();
        _parts.Clear();
        var hookMs = _hookMsSinceFrame;
        _hookMsSinceFrame = 0;
        TakeHookTimes();
        AsFrameRun(_runFrame ??= RunFrame);
        var modMs = (Godot.Time.GetTicksUsec() - start) / 1000.0;
        _lastModMs = modMs;
        var held = _runHold.Until(modMs);
        try { FrameMeasured?.Invoke(modMs, gapMs); } catch { /* diagnostics only */ }
        try
        {
            if (modMs > SlowModFrameMs)
            {
                ModFrameSlow(modMs, gapMs, held);
                return;
            }
            if (gapMs <= SlowGameFrameMs || prevModMs >= SlowModFrameMs) return;
            var now = Godot.Time.GetTicksMsec();
            if (now - _lastStallLogMs < GameStallLogIntervalMs) { _stallsSkipped++; return; }
            // The rest of the frame is the game's: its own code and drawing everything, the mod's controls included.
            var line = $"[perf] slow frame: {gapMs:0} ms since the last frame, the mod's share {prevModMs:0.0} ms in its frame and {hookMs:0.0} ms in the game's hooks";
            if (gapHeld.Note(gapMs) is { Length: > 0 } heldBy) line += $" ({heldBy})";
            if (StallNote?.Invoke() is { } note) line += $" ({note})";
            if (_stallsSkipped > 0) line += $"; {_stallsSkipped} more since the last line";
            _stallsSkipped = 0;
            _lastStallLogMs = now;
            _log.Detail(line);
        }
        catch
        {
            // diagnostics only
        }
    }

    private string FeatureTimes()
        => string.Join(", ", _featureMs.Where(timing => timing.Ms >= 1 && !timing.Id.StartsWith("hook:", StringComparison.Ordinal)).OrderByDescending(timing => timing.Ms).Select(timing => $"{timing.Id} {timing.Ms:0} ms")) is { Length: > 0 } listed ? listed : "spread thin";

    /// <summary>RunFrame, kept: a method group made a delegate every frame.</summary>
    private Action? _runFrame;

    private void RunFrame()
    {
        HandleHotkeys();

        try
        {
            Suppressed = SuppressWhen?.Invoke() ?? false;
            InCardChoice = Suppressed && (CardChoiceWhen?.Invoke() ?? false);
        }
        catch
        {
            Suppressed = false;
            InCardChoice = false;
        }
        if (Layer != null)
        {
            // The toast stays visible even when suppressed, so hotkey feedback still shows.
            Layer.Visible = !HideAll || (_toast?.Visible ?? false);
        }
        PlaceWidgetRoot();

        foreach (var (id, feature) in _features)
        {
            if (_errors.TryGetValue(id, out var error) && error >= MaxErrorsBeforeDisable)
            {
                continue;
            }
            if (!IsOn(id)) continue;
            _running = id;
            Timed(id, (Host: this, Id: id, Feature: feature), static run => run.Host.RunFeature(run.Id, run.Feature));
        }

        _running = null;
        foreach (var (lateId, late) in _lateFrame) Timed(lateId, (Host: this, Id: lateId, Late: late), static run => run.Host.RunLate(run.Id, run.Late));
        Timed("widgets", this, static host => host.LayOutWidgets());
    }

    /// <summary>Places every widget, and shows or hides the toast.</summary>
    private void LayOutWidgets()
    {
        if (WidgetRoot != null)
            foreach (var widget in _widgets) widget.UpdateLayout(this);
        if (_toast != null) _toast.Visible = Godot.Time.GetTicksMsec() < _toastUntilMs;
    }

    /// <summary>One feature's frame. A feature that throws <see cref="MaxErrorsBeforeDisable"/> times is turned off.</summary>
    private void RunFeature(string id, IFrameFeature feature)
    {
        try
        {
            feature.OnFrame(this);
        }
        catch (Exception ex)
        {
            var errors = _errors[id] = (_errors.TryGetValue(id, out var prev) ? prev : 0) + 1;
            _log.Error($"[{id}] frame error {errors}/{MaxErrorsBeforeDisable}: {ex}");
            if (!(WidgetsLost && ex is ObjectDisposedException)) Diagnostics.ErrorReporter.Instance?.Exception(ex, id + ".OnFrame");
            if (errors >= MaxErrorsBeforeDisable) _log.Error($"[{id}] turned off after repeated errors");
        }
    }

    /// <summary>
    /// One late-frame job. It's never turned off (a shared renderer must keep running), so its error is logged in full the first
    /// time and then only counted every 600 repeats (~10 s): a failure every frame can't flood the game log.
    /// </summary>
    private void RunLate(string id, Action late)
    {
        try { late(); }
        catch (Exception ex)
        {
            var key = ex.GetType().Name + ex.TargetSite;
            var repeats = _lateErrors[key] = (_lateErrors.TryGetValue(key, out var prev) ? prev : 0) + 1;
            if (repeats == 1)
            {
                _log.Error($"[{id}] late frame error: {ex}");
                if (!(WidgetsLost && ex is ObjectDisposedException)) Diagnostics.ErrorReporter.Instance?.Exception(ex, id);
            }
            else if (repeats % 600 == 0) _log.Error($"[{id}] late frame error repeated {repeats} times: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// Where widgets should draw, as (parent, index): e.g. just before the game's hand node, so
    /// cards draw over them. Null = on our own top layer. Ignored while the layout is unlocked,
    /// so the hand can't swallow drag clicks.
    /// </summary>
    public Func<(Node Parent, int Index)?>? WidgetUnderlay { get; set; }

    /// <summary>Container for all movable widgets. Positions inside it are screen coordinates.</summary>
    public Control? WidgetRoot { get; private set; }

    private void PlaceWidgetRoot()
    {
        if (WidgetRoot == null || Layer == null) return;
        if (!GodotObject.IsInstanceValid(WidgetRoot))
        {
            // Freed along with a game node it was parked under, which LeaveParent below is there to prevent: say so once and
            // report it (the features' errors on their freed widgets that follow aren't reported: WidgetsLost).
            _log.Error($"widget container was freed with a game node ({_parkedUnder ?? "unknown"}); floating widgets are gone until restart");
            WidgetsLost = true;
            Diagnostics.ErrorReporter.Instance?.Exception(new InvalidOperationException($"widget container freed with {_parkedUnder ?? "a game node"}"), "widget-container");
            WidgetRoot = null;
            return;
        }

        (Node Parent, int Index)? target = null;
        if (!LayoutUnlocked)
        {
            try { target = WidgetUnderlay?.Invoke(); }
            catch { target = null; }
        }
        // A game node that's about to be freed (it, or something above it, queued) is no place to stay (decision #102).
        if (target is { } parentIndex && QueuedForDeletion(parentIndex.Parent)) target = null;

        if (target is { } otherParentIndex && GodotObject.IsInstanceValid(otherParentIndex.Parent))
        {
            if (WidgetRoot.GetParent() != otherParentIndex.Parent)
            {
                WidgetRoot.Reparent(otherParentIndex.Parent, keepGlobalTransform: false);
                Watch(otherParentIndex.Parent);
            }
            // Keep it directly before the target index (the hand), so the hand draws on top.
            var want = Math.Max(0, otherParentIndex.Index - (WidgetRoot.GetIndex() < otherParentIndex.Index ? 1 : 0));
            if (WidgetRoot.GetIndex() != want) otherParentIndex.Parent.MoveChild(WidgetRoot, want);
        }
        else if (WidgetRoot.GetParent() != Layer)
        {
            Unwatch();
            WidgetRoot.Reparent(Layer, keepGlobalTransform: false);
        }

        // Cancel the parent's offset so widget positions stay in screen coordinates.
        WidgetRoot.Scale = Vector2.One;
        WidgetRoot.GlobalPosition = Vector2.Zero;
    }

    /// <summary>The widget container was freed with a game node: features' errors on their freed widgets are its doing, not theirs.</summary>
    internal bool WidgetsLost { get; private set; }

    private Node? _watched;
    private string? _parkedUnder;

    /// <summary>
    /// Listens for the game node the container is parked under leaving the tree (decision #102). Godot emits tree_exited on a
    /// node once it and everything under it have left, before any of them is deleted and while the node itself is free to
    /// change its children: the container steps out then and survives the node being freed. The game frees its combat UI
    /// without combat ending first (a co-op game over: issues #431 to #435), so WidgetUnderlay alone can't be relied on.
    /// </summary>
    private void Watch(Node parent)
    {
        Unwatch();
        try
        {
            parent.TreeExited += LeaveParent;
            _watched = parent;
            _parkedUnder = parent.Name;
        }
        catch (Exception ex)
        {
            _log.Warn($"couldn't watch the widget container's game parent: {ex.Message}");
        }
    }

    private void Unwatch()
    {
        if (_watched != null && GodotObject.IsInstanceValid(_watched))
        {
            try { _watched.TreeExited -= LeaveParent; } catch { }
        }
        _watched = null;
    }

    private void LeaveParent()
    {
        try
        {
            var from = _watched;
            Unwatch();
            if (WidgetRoot == null || Layer == null || !GodotObject.IsInstanceValid(WidgetRoot)) return;
            var parent = WidgetRoot.GetParent();
            if (parent == null || parent == Layer || parent != from) return;
            parent.RemoveChild(WidgetRoot);
            Layer.AddChild(WidgetRoot);
            _log.Detail($"widget container moved out of {_parkedUnder} as it left the tree");
        }
        catch (Exception ex)
        {
            _log.Warn($"widget container couldn't leave its game parent: {ex.Message}");
        }
    }

    /// <summary>The node or something above it is queued to be freed at the end of this frame.</summary>
    private static bool QueuedForDeletion(Node node)
    {
        for (var otherNode = node; otherNode != null; otherNode = otherNode.GetParent())
        {
            if (!GodotObject.IsInstanceValid(otherNode) || otherNode.IsQueuedForDeletion()) return true;
        }
        return false;
    }

    public void Toast(string text, float seconds = 4f)
    {
        if (_toast == null) return;
        _toast.Text = text;
        _toastUntilMs = Godot.Time.GetTicksMsec() + (ulong)(seconds * 1000);
    }

    private void HandleHotkeys()
    {
        if (Pressed(UnlockLayoutKey))
        {
            LayoutUnlocked = !LayoutUnlocked;
            Toast(LayoutUnlocked
                ? $"{ModId}: layout UNLOCKED. Drag to move, scroll to scale, right-click to reset. {UnlockLayoutKey} to lock."
                : $"{ModId}: layout locked.");
            if (!LayoutUnlocked) RaiseLayoutChanged();
        }
        // Ctrl+1–9 over a widget (layout unlocked) is a shortcut for its pin picker, laid out like
        // a numpad: 7 8 9 = top row, 4 5 6 = middle, 1 2 3 = bottom. Ctrl avoids the game's
        // number-key card shortcuts.
        if (LayoutUnlocked && Input.IsPhysicalKeyPressed(Key.Ctrl))
        {
            foreach (var (key, anchor) in AnchorKeys)
            {
                if (!Pressed(key)) continue;
                var hovered = _widgets.FirstOrDefault(widget => widget.Hovered);
                if (hovered != null) hovered.SetPin(anchor);
                else Toast("Hover a widget, then Ctrl+1–9 to pick its anchor", seconds: 2.5f);
            }
        }
        foreach (var (key, action) in _hotkeys)
        {
            if (!Pressed(key)) continue;
            try { action(); }
            catch (Exception ex)
            {
                _log.Error($"hotkey {key} failed: {ex}");
                Diagnostics.ErrorReporter.Instance?.Exception(ex, "hotkey");
            }
        }
        if (Pressed(HideAllKey))
        {
            HideAll = !HideAll;
            Toast(HideAll ? $"{ModId}: overlays hidden ({HideAllKey} to show)" : $"{ModId}: overlays shown", seconds: 2.5f);
        }
    }

    private static readonly (Key Key, ScreenAnchor Anchor)[] AnchorKeys =
    {
        (Key.Key7, ScreenAnchor.TopLeft), (Key.Key8, ScreenAnchor.Top), (Key.Key9, ScreenAnchor.TopRight),
        (Key.Key4, ScreenAnchor.Left), (Key.Key5, ScreenAnchor.Center), (Key.Key6, ScreenAnchor.Right),
        (Key.Key1, ScreenAnchor.BottomLeft), (Key.Key2, ScreenAnchor.Bottom), (Key.Key3, ScreenAnchor.BottomRight),
    };

    private bool Pressed(Key key)
    {
        var down = Input.IsPhysicalKeyPressed(key);
        _keyWasDown.TryGetValue(key, out var was);
        _keyWasDown[key] = down;
        return down && !was;
    }
}
