using System.Runtime.InteropServices;

namespace Sts2Mods.Core.Ui;

/// <summary>
/// What held a stretch of the game's thread up beside the code it ran (decision #900): the garbage collections' pauses in it (every thread stops, whichever
/// allocated), and how long the thread ran at all (Windows: the processor cycles it got; the rest it waited, or another program or a driver had the
/// processor). A slow frame's line says both, so a collection or a starved thread isn't taken for the work of the feature it fell in.
/// </summary>
internal sealed class FrameHold
{
    /// <summary>The stretch's pauses in ms, and the ms its thread ran (null: not known).</summary>
    internal readonly record struct Held(double PauseMs, double? RanMs)
    {
        /// <summary>What a slow frame's line adds, for a stretch of <paramref name="milliseconds"/>: nothing where neither held it up by 5 ms.</summary>
        public string Note(double milliseconds)
        {
            var pause = PauseMs >= NotedMs ? $"garbage collection paused it {PauseMs:0} ms" : null;
            // A collection's pause is time the thread didn't run too: said once.
            var ran = RanMs is { } ranMs && milliseconds - ranMs - PauseMs >= NotedMs ? $"the game's thread ran {ranMs:0} of the {milliseconds:0} ms" : null;
            return string.Join(", ", new[] { pause, ran }.OfType<string>());
        }
    }

    private const double NotedMs = 5;
    /// <summary>A stretch this long or longer tells how many cycles a running thread gets in a ms.</summary>
    private const double CalibratedFromMs = 1;

    private TimeSpan _pauseAtStart;
    private ulong? _cyclesAtStart;
    /// <summary>The most cycles a ms any stretch had: a stretch run without a break (the processor's counter runs at one rate).</summary>
    private static double _cyclesPerMs;

    /// <summary>The stretch starts now (nothing allocated).</summary>
    public void Start()
    {
        _pauseAtStart = GC.GetTotalPauseDuration();
        _cyclesAtStart = Cycles();
    }

    /// <summary>What held up the stretch from <see cref="Start"/> to now, <paramref name="milliseconds"/> long.</summary>
    public Held Until(double milliseconds)
    {
        var pause = (GC.GetTotalPauseDuration() - _pauseAtStart).TotalMilliseconds;
        double? ran = null;
        if (_cyclesAtStart is { } before && Cycles() is { } now && now >= before)
        {
            var cycles = (double)(now - before);
            if (milliseconds >= CalibratedFromMs) _cyclesPerMs = Math.Max(_cyclesPerMs, cycles / milliseconds);
            if (_cyclesPerMs > 0) ran = Math.Min(milliseconds, cycles / _cyclesPerMs);
        }
        return new Held(pause, ran);
    }

    /// <summary>The processor cycles this thread has had, or null where they can't be read (only Windows tells).</summary>
    private static ulong? Cycles()
    {
        if (!_readable) return null;
        try
        {
            if (Native.QueryThreadCycleTime(Native.GetCurrentThread(), out var cycles)) return cycles;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException) { /* not there: never asked again */ }
        _readable = false;
        return null;
    }

    private static bool _readable = OperatingSystem.IsWindows();

    private static class Native
    {
        [DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    }
}
