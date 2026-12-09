namespace SpireQoL.Sim;

/// <summary>
/// A card's simulations, one per target: each searches on a worker (decision #107). Complete the moment every one of its jobs is
/// (what the frame waits for: SimWait waits on the jobs themselves), and Latest is their outcomes.
///
/// Read from the jobs, never through a Task.WhenAll of them: a job completes its Ready with continuations run asynchronously, so a
/// WhenAll completes on a thread-pool continuation a moment after the last job. Read right after the frame's wait, it could still
/// say pending though every search was over: the card's tabs held a frame longer than needed, and the audit's check of the tabs shown
/// skipped as "simulation still exploring" on searches that took 0.1 ms.
/// </summary>
public sealed class SimBatch
{
    public SimBatch(SimJob[] jobs) => Jobs = jobs;

    public SimJob[] Jobs { get; }

    /// <summary>Every search is over (or failed: Fault).</summary>
    public bool IsCompleted => Jobs.All(job => job.Ready.IsCompleted);

    /// <summary>The first search's failure, if one failed.</summary>
    public Exception? Fault => Jobs.Select(job => job.Ready).FirstOrDefault(task => task.IsFaulted)?.Exception?.GetBaseException();

    public SimOutcome[] Latest => Jobs.Select(job => job.Latest!).ToArray();
    public bool Finished => Jobs.All(job => job.Finished);
    /// <summary>What a late reader's ask finds (<see cref="Ask"/>).</summary>
    public enum LateAsk
    {
        /// <summary>A search is still running: ask again later.</summary>
        Running,
        /// <summary>Every search is over (or failed: Fault): Latest is read.</summary>
        Done,
        /// <summary>A search was stopped before it was over (by this last ask, or cancelled before it): it never will be, and nothing reads the others.</summary>
        Stopped,
    }

    /// <summary>
    /// A late reader's ask (the play check finishing a prediction its play began with: decisions #298, #583). Never waits (decision #677: the game's
    /// thread waits for a search within the frame's budget only, SimWait). On the <paramref name="last"/> ask (the fight's log going) a search still
    /// running is stopped, pinned or not: nobody reads it after. A search cancelled before it was over never completes (SimJob.Ready): the batch says
    /// so at once (decision #680), its other searches stopped, so its reader counts the play as pending then rather than at its last ask.
    /// </summary>
    public LateAsk Ask(bool last)
    {
        if (IsCompleted) return LateAsk.Done;
        if (!last && !Jobs.Any(job => job.Cancelled && !job.Ready.IsCompleted)) return LateAsk.Running;
        foreach (var job in Jobs)
        {
            job.Pinned = false;
            job.Cancel();
        }
        return LateAsk.Stopped;
    }

    /// <summary>Stops its searches, but for one pinned (the shown-tabs check finishing the frame's tabs past the board's change: decision #583).</summary>
    public void Cancel()
    {
        foreach (var job in Jobs)
            if (!job.Pinned) job.Cancel();
    }
}
