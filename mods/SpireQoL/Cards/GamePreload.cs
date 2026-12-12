using System.Collections.Concurrent;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Nodes;
using Sts2Mods.Core.Game;

namespace SpireQoL.Cards;

/// <summary>
/// Whether the game is preloading assets in the background (NAssetLoader's current session, or one queued after it). Godot's threaded loader can
/// stall for good when another load touches what it's loading (the game's own notes on AssetLoadingSession's VFX queue and
/// PreloadManager.EnsureAtlasesLoaded). On 2026-11-25 the main menu's "Common" preload never finished and the next run's start waited on it: a
/// black screen. The settings menu had opened during that preload (it builds the game's card nodes and loads their frames, banners and icons), but
/// the same overlap came and went in four other launches that day, so it isn't known to be the cause: the menu opens right away (decision #397),
/// and the watch below reports a preload that doesn't finish, saying whether the menu opened during it. Reads the game's nodes only: never creates
/// the loader (NAssetLoader.Instance would make one when there's none).
/// </summary>
internal static class GamePreload
{
    /// <summary>NAssetLoader._instance: the loader node once the game has made it (both branches).</summary>
    private static readonly AccessTools.FieldRef<NAssetLoader?>? LoaderOf = StaticField(ReflectedMembers.AssetLoader);
    /// <summary>NAssetLoader._currentSession: the session it's working through, or null.</summary>
    private static readonly AccessTools.FieldRef<NAssetLoader, AssetLoadingSession?>? CurrentOf = Field(ReflectedMembers.CurrentSession);
    /// <summary>NAssetLoader._sessions: the sessions waiting their turn.</summary>
    private static readonly AccessTools.FieldRef<NAssetLoader, ConcurrentQueue<AssetLoadingSession?>>? QueuedOf = Field(ReflectedMembers.QueuedSessions);

    /// <summary>
    /// The game is preloading (a session unfinished, or one queued). False when the loader can't be read (a game update renamed its fields): the
    /// mod then builds as it did before.
    /// </summary>
    internal static bool Busy
    {
        get
        {
            try
            {
                if (LoaderOf?.Invoke() is not { } loader) return false;
                if (CurrentOf?.Invoke(loader) is { IsCompleted: false }) return true;
                return QueuedOf?.Invoke(loader) is { IsEmpty: false };
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>How long a preload may run before the watch reports it (the main menu's Common preload takes 2 to 3 s).</summary>
    private const ulong StuckAfterMs = 30_000;

    private static AssetLoadingSession? _watched;
    private static ulong _watchedSince;
    private static bool _reportedStuck;

    /// <summary>
    /// Every frame: a preload that hasn't finished in 30 s is reported once (the log and an error report: its name, what's left in each of its
    /// queues, the assets it's loading by name with their load status, and the VFX scene it's on), so a black screen like 2026-11-25's leaves evidence of what it was stuck on. Reads two fields a frame;
    /// builds text only when it reports.
    /// </summary>
    internal static void Watch()
    {
        AssetLoadingSession? session;
        try { session = LoaderOf?.Invoke() is { } loader ? CurrentOf?.Invoke(loader) : null; }
        catch { return; }
        if (session == null || session.IsCompleted)
        {
            _watched = null;
            return;
        }
        var now = Godot.Time.GetTicksMsec();
        if (!ReferenceEquals(session, _watched))
        {
            (_watched, _watchedSince, _reportedStuck) = (session, now, false);
            MenuOpenedDuringPreload = SettingsMenuOpen;
            return;
        }
        if (_reportedStuck || now - _watchedSince < StuckAfterMs) return;
        _reportedStuck = true;
        var details = Describe(session);
        ModEntry.Log.Warn($"[preload] the game's asset preload hasn't finished in {StuckAfterMs / 1000} s: {details}");
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("preload", "The game's asset preload hasn't finished in 30 s",
            new[] { Traverse.Create(session).Field<string>(ReflectedMembers.SessionName.Name).Value ?? "?" }, details);
    }

    /// <summary>A stuck session as text: its name, each queue's count, the VFX scene it's loading (AssetLoadingSession's own fields).</summary>
    private static string Describe(AssetLoadingSession session)
    {
        try
        {
            var fields = Traverse.Create(session);
            int Count(ReflectedValue<System.Collections.ICollection?> member) => fields.Field(member.Name).GetValue() is System.Collections.ICollection queue ? queue.Count : -1;
            var currentVfx = fields.Field<string>(ReflectedMembers.SessionVfxPath.Name).Value;
            return $"'{fields.Field<string>(ReflectedMembers.SessionName.Name).Value}': to load {Count(ReflectedMembers.SessionToLoad)}, loading {Count(ReflectedMembers.SessionLoading)}, finalizing {Count(ReflectedMembers.SessionFinalizing)}, " +
                $"VFX left {Count(ReflectedMembers.SessionVfxScenes)}, VFX loading {fields.Field<bool>(ReflectedMembers.SessionVfxLoading.Name).Value} ({(currentVfx == null ? "none" : WithStatus(currentVfx))}), " +
                $"settings menu opened during it {MenuOpenedDuringPreload}, performance trace: {Telemetry.DevDashboard.TraceStatus() ?? "none"}" +
                $"\nloading: {Paths(fields.Field(ReflectedMembers.SessionLoading.Name).GetValue(), MaxPathsListed, withStatus: true)}" +
                $"\nnext to load: {Paths(fields.Field(ReflectedMembers.SessionToLoad.Name).GetValue(), MaxNextListed, withStatus: false)}" +
                $"\nnext VFX: {Paths(fields.Field(ReflectedMembers.SessionVfxScenes.Name).GetValue(), MaxNextListed, withStatus: false)}" +
                $"\nsessions queued after it: {QueuedNames()}";
        }
        catch (Exception error)
        {
            return $"(couldn't read the session: {error.Message})";
        }
    }

    /// <summary>The most stuck paths a report names (the game loads up to 128 at once; the 2026-12-05 report had 6).</summary>
    private const int MaxPathsListed = 20;
    /// <summary>The most paths a report names from the queues not yet started.</summary>
    private const int MaxNextListed = 3;

    /// <summary>
    /// The paths in one of the session's queues (Queue&lt;string&gt; on both branches), the first <paramref name="limit"/>, each with Godot's
    /// threaded load status when asked: whether a stall is always the same asset (the game's or that asset's) or a different one each time (a race).
    /// </summary>
    private static string Paths(object? queue, int limit, bool withStatus)
    {
        if (queue is not IEnumerable<string> paths) return "(unread)";
        var listed = paths.Take(limit).Select(path => withStatus ? WithStatus(path) : path).ToList();
        if (listed.Count == 0) return "none";
        var more = queue is System.Collections.ICollection all && all.Count > limit ? $" and {all.Count - limit} more" : "";
        return string.Join(", ", listed) + more;
    }

    /// <summary>A path with Godot's threaded load status for it (what the game's CheckLoadingStatus asks each frame).</summary>
    private static string WithStatus(string path)
    {
        try { return $"{path} ({Godot.ResourceLoader.LoadThreadedGetStatus(path)})"; }
        catch { return $"{path} (status unread)"; }
    }

    /// <summary>The names of the sessions waiting behind the stuck one.</summary>
    private static string QueuedNames()
    {
        try
        {
            if (LoaderOf?.Invoke() is not { } loader || QueuedOf?.Invoke(loader) is not { } queued) return "(unread)";
            var names = queued.Where(waiting => waiting != null).Select(waiting => Traverse.Create(waiting).Field<string>(ReflectedMembers.SessionName.Name).Value ?? "?").ToList();
            return names.Count == 0 ? "none" : string.Join(", ", names);
        }
        catch
        {
            return "(unread)";
        }
    }

    /// <summary>The settings menu is open (set by SettingsMenu as it opens and closes).</summary>
    internal static bool SettingsMenuOpen { get; private set; }

    /// <summary>The settings menu was open at some point during the session the watch follows, for the stuck report.</summary>
    private static bool MenuOpenedDuringPreload { get; set; }

    /// <summary>The settings menu opened or closed: while a preload runs, the stuck report says it was open during it.</summary>
    internal static void MenuShown(bool open)
    {
        SettingsMenuOpen = open;
        if (open && Busy) MenuOpenedDuringPreload = true;
    }

    private static AccessTools.FieldRef<NAssetLoader, TField>? Field<TField>(ReflectedValue<TField> member)
    {
        try { return AccessTools.Field(typeof(NAssetLoader), member.Name) != null ? AccessTools.FieldRefAccess<NAssetLoader, TField>(member.Name) : null; }
        catch { return null; }
    }

    private static AccessTools.FieldRef<TField>? StaticField<TField>(ReflectedValue<TField> member)
    {
        try { return AccessTools.Field(typeof(NAssetLoader), member.Name) != null ? AccessTools.StaticFieldRefAccess<TField>(AccessTools.Field(typeof(NAssetLoader), member.Name)) : null; }
        catch { return null; }
    }
}
