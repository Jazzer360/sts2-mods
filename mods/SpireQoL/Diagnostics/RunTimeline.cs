namespace SpireQoL.Diagnostics;

/// <summary>
/// Whether the run went back to an earlier point (decision #854), told from the game's own state alone, never from which mods are installed: pure, so
/// a run's frames can be played through it in the simulator's tests. The fight's own timeline (FightTimeline, decision #852) can't see a restore made
/// through the main menu: the fight is left, and the restored one is a new fight to it. The run's marks can, where they're ones the game's own
/// continue never lowers, since its saves keep them:
///  - its floor: the map points it entered, the acts before this one's history (<c>RunState.MapPointHistory</c>) and this act's visited points
///    (<c>VisitedMapCoords</c>). A save is made as you enter a map point, after it's visited and before its history entry (RunManager.EnterMapPointInternal),
///    and a new act's points start from none on the map (EnterAct, with no save until its first point): counted this way, a continue from the menu
///    shows the floor it left at (quitting on a new act's map loads the last act's boss room, the same count);
///  - its fights over: the rooms in its history with turns taken (set as a fight is won, just before the save of its win, and as the run ends in one);
///  - its end: every player dead as its state was last seen (a death, or a win's ending). The game deletes the save as the run ends (RunManager.OnEnded,
///    called from the kill that leaves no player alive), so the same run going on in another state after it ended is a restore.
/// The run is told by when it began (RunManager's start time, kept by its saves): another start time is another run, which starts over. With a mark
/// lower than seen in the same run, or the run going on after it ended, the run went back, and stays so until it passes the furthest floor seen:
/// the checks outside fights and the fights' checks stop until then, each counted (SkipReason.RunWentBack), since what they'd compare is a timeline
/// the game already played once (a mod replaying it, or what was held from before the restore). The game's own continue restarts a fight from its
/// start (its save is at the room's entry) and loses what came after the last save, but lowers none of these: its checks start over with it.
/// </summary>
public sealed class RunTimeline
{
    /// <summary>The run seen last (its start time), or null: none yet, or one whose start time couldn't be read.</summary>
    private long? _run;
    private object? _state;
    private int _furthestFloor, _mostFightsOver;
    /// <summary>Whether the run had ended (every player dead) as its state was last seen.</summary>
    private bool _endSeen;

    /// <summary>How the run went back, first seen (null: it hasn't, or it passed the furthest floor seen since): its kind and what was seen, for the log.</summary>
    public string? WentBack { get; private set; }

    /// <summary>
    /// What the run shows now: its state object, when it began (null where that can't be read: each state is then a run of its own, never one that
    /// went back), its floor, its fights over and whether it ended (every player dead). True the first time it shows it went back.
    /// </summary>
    public bool Observe(object state, long? run, int floor, int fightsOver, bool ended)
    {
        var anotherState = _state != null && !ReferenceEquals(state, _state);
        if (run == null || run != _run || (WentBack != null && floor > _furthestFloor))
        {
            // Another run (or one that can't be told), or past the furthest floor the run had seen: everything from here is new to it.
            _run = run;
            _state = state;
            _furthestFloor = floor;
            _mostFightsOver = fightsOver;
            _endSeen = ended;
            WentBack = null;
            return false;
        }
        var wentBackBefore = WentBack != null;
        if (WentBack == null)
        {
            if (anotherState && _endSeen && !ended) WentBack = $"it went on after it ended (floor {floor})";
            else if (floor < _furthestFloor) WentBack = $"its floor went from {_furthestFloor} to {floor}";
            else if (fightsOver < _mostFightsOver) WentBack = $"its fights over went from {_mostFightsOver} to {fightsOver} (floor {floor})";
        }
        _state = state;
        _furthestFloor = Math.Max(_furthestFloor, floor);
        _mostFightsOver = Math.Max(_mostFightsOver, fightsOver);
        // As the state was last seen: a death undone in it (Fairy in a Bottle bringing you back from 0 HP) isn't an end.
        _endSeen = ended;
        return WentBack != null && !wentBackBefore;
    }
}
