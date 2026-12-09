using System.Diagnostics;
using SpireQoL.Sim;

namespace SpireQoL.Combat;

/// <summary>
/// How long the game's thread waits for simulations (decision #104): at most FrameMs a frame, shared by the turn forecast and every
/// card's simulations, and each job only on the first frame it's asked for. What isn't ready by then is left to the background:
/// what it feeds keeps showing its last result (decision #105; Incoming Damage with a ? past a moment) or shows as pending
/// (no tab yet), with the progress bar under End Turn, until the search is over, a frame or a few later (decision #107). A job that missed its frame never makes a later frame wait.
/// The audit's own predictions (a play as it begins, the forecast with teammates' hands) wait on a budget of their own, so a
/// check never takes the display's.
/// </summary>
internal static class SimWait
{
    /// <summary>The most a frame waits for simulations: about one frame at 120 Hz.</summary>
    public const int FrameMs = 8;

    private static ulong _frame = ulong.MaxValue;
    private static long _deadline;

    // Per-combat measurements, for the combat summary.
    private static int _waits, _missed;
    private static double _longestMs, _totalMs;

    /// <summary>Waits for one job; true once it has its result.</summary>
    public static bool Ready(SimJob job, bool ownBudget = false) => All(new[] { job }, ownBudget);

    /// <summary>
    /// Waits for these jobs' results, out of this frame's budget (or a budget of its own: the audit's), each only on the first
    /// frame it's asked for. True when every one has a result.
    /// </summary>
    public static bool All(IReadOnlyList<SimJob> jobs, bool ownBudget = false)
    {
        // Asked by a loop first: a frame with nothing new to wait for (a long search's frames) makes no list (decision #678).
        var anyFresh = false;
        for (var i = 0; i < jobs.Count && !anyFresh; i++) anyFresh = !jobs[i].Ready.IsCompleted && !jobs[i].Waited;
        if (anyFresh)
        {
            var fresh = jobs.Where(job => !job.Ready.IsCompleted && !job.Waited).ToList();
            foreach (var job in fresh) job.Waited = true;
            var milliseconds = ownBudget ? FrameMs : Left();
            var clock = Stopwatch.StartNew();
            // Held to the budget by a Stopwatch (decision #582): Task.WaitAll alone could give up after 0.03 ms.
            if (milliseconds > 0) SimJob.WaitAll(fresh.Select(job => job.Ready).ToArray(), milliseconds);
            var waited = clock.Elapsed.TotalMilliseconds;
            _waits++;
            _totalMs += waited;
            _longestMs = Math.Max(_longestMs, waited);
            var missed = fresh.Any(job => !job.Ready.IsCompleted);
            if (missed) _missed++;
            Telemetry.DevEvents.Post(new Telemetry.FrameWait(waited, missed));
        }
        for (var i = 0; i < jobs.Count; i++)
            if (!jobs[i].Ready.IsCompleted) return false;
        return true;
    }

    private static bool _modelsSeen;

    /// <summary>
    /// The simulator's models are read (they're read on a worker as the mod loads: SimModels.StartReading), waiting for them out of this frame's
    /// budget (or one of its own) at most. False: every prediction this frame is pending (none is made without the models). The first time
    /// they're seen read, what the read couldn't read is reported (ReadModels.Report).
    /// </summary>
    public static bool Models(bool ownBudget = false)
    {
        if (!SimModels.Loaded && !SimModels.WaitLoaded(ownBudget ? FrameMs : Left())) return false;
        if (!_modelsSeen)
        {
            _modelsSeen = true;
            ReadModels.Report();
        }
        return true;
    }

    /// <summary>What's left of this frame's budget, in milliseconds.</summary>
    private static int Left()
    {
        var frame = Godot.Engine.GetProcessFrames();
        var now = Stopwatch.GetTimestamp();
        if (frame != _frame)
        {
            _frame = frame;
            _deadline = now + FrameMs * Stopwatch.Frequency / 1000;
        }
        return (int)Math.Max(0, (_deadline - now) * 1000 / Stopwatch.Frequency);
    }

    /// <summary>This combat's waits for the combat summary (null when nothing waited), and starts counting again.</summary>
    public static string? Summary()
    {
        if (_waits == 0) return null;
        var line = $"{_waits} waits for a result, {_totalMs / _waits:F1} ms on average, longest {_longestMs:F1} ms; " +
                   $"{_missed} left to the background past the {FrameMs} ms wait";
        _waits = _missed = 0;
        _longestMs = _totalMs = 0;
        return line;
    }
}
