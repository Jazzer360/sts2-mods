using MegaCrit.Sts2.Core.Runs;
using Sts2Mods.Core.Game;

namespace SpireQoL.Diagnostics;

/// <summary>
/// The run in progress, watched for going back to an earlier point (decision #854: RunTimeline), from the game's own state: when it began, its floor,
/// its fights over, whether it ended. The checks outside fights (card rewards, event options, shop prices, rest sites) ask it before a check, and the
/// fights' checks through FightRestore; until the run passes the furthest floor it had seen, they stop, each counted.
/// </summary>
internal static class RunRestore
{
    private static readonly RunTimeline Timeline = new();
    private static RunState? _state;
    private static long? _run;

    /// <summary>After every frame, whichever audits are on (a late frame): in a run, what it shows now. Out of one (the menu), what was seen is kept.</summary>
    public static void AfterFrame() => Look();

    /// <summary>
    /// The run went back and hasn't passed the furthest floor it had seen. Read now, so a check from inside the game's own code (a roll, an option
    /// chosen) sees a restore made since the last frame.
    /// </summary>
    public static bool WentBack
    {
        get
        {
            Look();
            return Timeline.WentBack != null;
        }
    }

    /// <summary>
    /// A check outside fights that the run's going back stops (decision #854): true where it went back, the check counted as skipped
    /// (SkipReason.RunWentBack) with what it was.
    /// </summary>
    public static bool Stops(string audit, string what)
    {
        if (!WentBack) return false;
        ModEntry.Log.Detail($"[audit] [{audit}] {what}: not checked, the run went back");
        Telemetry.Audits.Skipped(audit, Telemetry.SkipReason.RunWentBack, what);
        return true;
    }

    private static void Look()
    {
        if (RunManager.Instance is not { IsInProgress: true } runManager) return;
        if (Sts2State.Private(runManager, ReflectedMembers.RunState, fallback: null) is not { } state) return;
        if (!ReferenceEquals(state, _state))
        {
            // When the run began, read once for each run state (a new one for every run and every load): 0 where it couldn't be read.
            _state = state;
            var startTime = Sts2State.Private(runManager, ReflectedMembers.RunStartTime, fallback: 0L);
            _run = startTime != 0 ? startTime : null;
        }
        var wentBackBefore = Timeline.WentBack != null;
        if (Timeline.Observe(state, _run, Floor(state), FightsOver(state), Ended(state)))
            ModEntry.Log.Detail($"[audit] the run went back ({Timeline.WentBack}): the checks outside fights and the fights' checks stop until it passes the furthest floor seen");
        else if (wentBackBefore && Timeline.WentBack == null)
            ModEntry.Log.Detail("[audit] the run passed the furthest floor it had seen: its checks start again");
    }

    /// <summary>
    /// The map points the run entered: the earlier acts' history and this act's visited points (a save keeps both; this act's history gets its entry only
    /// after the save as you enter a point, and its visited points start from none as an act begins).
    /// </summary>
    private static int Floor(RunState state)
    {
        var floor = state.VisitedMapCoords.Count;
        var history = state.MapPointHistory;
        for (var act = 0; act < state.CurrentActIndex && act < history.Count; act++) floor += history[act].Count;
        return floor;
    }

    /// <summary>The rooms in the run's history with turns taken: each fight won (set just before its win's save), and one lost as the run ended.</summary>
    private static int FightsOver(RunState state)
    {
        var fights = 0;
        var history = state.MapPointHistory;
        for (var act = 0; act < history.Count; act++)
        {
            var points = history[act];
            for (var point = 0; point < points.Count; point++)
            {
                var rooms = points[point].Rooms;
                for (var room = 0; room < rooms.Count; room++)
                    if (rooms[room].TurnsTaken > 0) fights++;
            }
        }
        return fights;
    }

    /// <summary>Every player dead (RunState.IsGameOver, without its enumerator): the run's end, a death's or a win's.</summary>
    private static bool Ended(RunState state)
    {
        var players = state.Players;
        if (players.Count == 0) return false;
        for (var i = 0; i < players.Count; i++)
            if (!players[i].Creature.IsDead) return false;
        return true;
    }
}
