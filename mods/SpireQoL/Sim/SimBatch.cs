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
    /// <summary>
    /// A late reader's ask (the play check finishing a prediction its play began with: decisions #298, #583): true once every search is over. Never
    /// waits (decision #677: the game's thread waits for a search within the frame's budget only, SimWait). On the <paramref name="last"/> ask (the
    /// fight's log going) a search still running is stopped, pinned or not: nobody reads it after.
    /// </summary>
    public bool DoneOrStop(bool last)
    {
        if (IsCompleted) return true;
        if (!last) return false;
        foreach (var job in Jobs)
        {
            job.Pinned = false;
            job.Cancel();
        }
        return false;
    }

    /// <summary>Stops its searches, but for one pinned (the shown-tabs check finishing the frame's tabs past the board's change: decision #583).</summary>
    public void Cancel()
    {
        foreach (var job in Jobs)
            if (!job.Pinned) job.Cancel();
    }
}
