namespace SpireQoL.Sim;

/// <summary>
/// What the listener cache (SimEngine.Listeners, TRACKER §24 item 14) is checked by. A player or an enemy is given a number as it's made and a new one
/// whenever what it listens with changes: a power, relic or card set whose names differ (an amount alone changes no listener), its death or its return,
/// its id or monster, a player's hooks turned off. Its copies keep its number. No number is given twice in a launch, so two creatures with the same
/// number listen alike. Each thread takes its numbers from a block of its own (a run is one thread's: decision #107), so the last number a thread
/// gave tells whether anything changed on that thread since a state's listeners were last checked: while it's the same, the check is one comparison.
/// </summary>
internal static class ListenerStamps
{
    /// <summary>Numbers in a thread's block: a new block is taken only past it (one shared count, changed once a block).</summary>
    private const int BlockBits = 24;

    [ThreadStatic] private static long _last;
    [ThreadStatic] private static long _blockEnd;
    private static long _blocks;

    /// <summary>A number never given before in this launch.</summary>
    internal static long Next()
    {
        if (_last + 1 >= _blockEnd)
        {
            var start = Interlocked.Increment(ref _blocks) << BlockBits;
            _last = start;
            _blockEnd = start + (1L << BlockBits);
        }
        return ++_last;
    }

    /// <summary>
    /// The last number this thread gave, never 0 (a thread that has given none gives one first): no other thread's last can equal it, so a state checked
    /// at this number on one thread is never taken as unchanged on another.
    /// </summary>
    internal static long Now => _last != 0 ? _last : Next();

    /// <summary>The last number this thread gave (0 before its first): a state checked at it has seen every change made on this thread since.</summary>
    internal static long Last => _last;

    /// <summary>Something a state's listeners are built from changed beside its creatures (an enemy joined or left the list, a move started or ended).</summary>
    internal static void Changed() => Next();
}
