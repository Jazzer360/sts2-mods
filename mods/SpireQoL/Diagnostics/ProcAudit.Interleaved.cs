using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;

namespace SpireQoL.Diagnostics;

/// <summary>
/// ProcAudit, part: a play or potion of yours that waited for your choice while another action ran (decision #741). The game passes over an action
/// paused for a player's choice (ActionQueueSet.GetReadyAction), so a teammate's queued play runs meanwhile: its history entries and flashes are
/// already left out of your play's window (nothing of yours is the running action then), and the board as it began and as yours went on take what it
/// did back out of the state yours left (OtherActionTakenBack), so the snapshot checks hold your play alone. Where that can't be told apart, the
/// checks of that state are skipped as before ("another action ran during your choice"), with why.
/// </summary>
public sealed partial class ProcAudit
{
    /// <summary>The board read at one moment: the simulator's state, its ids, every creature's powers, and (for a play) your cards, relics and resources.</summary>
    private sealed record Board(SimState State, Dictionary<Creature, int> Ids, Dictionary<(Creature, string), int> Powers, PlaySnapshot? Full);

    /// <summary>Another action that ran while a play or potion of yours waited for your choice, and the board around it.</summary>
    private sealed class ChoiceGap
    {
        /// <summary>The first other action that ran (DescribeAction), or null while none has.</summary>
        public string? Ran;
        /// <summary>The choices of yours another action ran in.</summary>
        public int Gaps;
        /// <summary>Another action ran in the choice your play waits for now: the board as yours goes on is still to be read.</summary>
        public bool Open;
        /// <summary>The board as the first other action began, and as yours went on after it.</summary>
        public Board? Pause, Resume;
        /// <summary>The fight's log's length as yours went on: what it did after your choice is from there.</summary>
        public int ResumedAt = -1;
    }

    /// <summary>The board now, or null where it couldn't be read (diagnostics only).</summary>
    private static Board? ReadBoard(bool full)
    {
        try
        {
            if (Sts2State.Me is not { } me || Sts2State.Combat is not { } combat) return null;
            var state = SimAdapter.Build(me, combat, out var ids);
            return new Board(state, ids, PowerSnapshot(), full ? PlaySnapshot.Take(me) : null);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Another action begins while a play or potion of yours waits for your choice: the board before it does anything, the first time.</summary>
    private static void OtherActionStarting(ChoiceGap gap, GameAction action, bool full)
    {
        gap.Ran ??= DescribeAction(action);
        if (gap.Open) return;
        gap.Open = true;
        if (++gap.Gaps == 1) gap.Pause = ReadBoard(full);
    }

    /// <summary>Your play or potion goes on after your choice: the board the other actions left, where one ran.</summary>
    private void Resumed(ChoiceGap gap, bool full)
    {
        if (!gap.Open) return;
        gap.Open = false;
        if (gap.Gaps != 1) return;
        gap.Resume = ReadBoard(full);
        gap.ResumedAt = _history?.Entries.Count() ?? -1;
    }

    /// <summary>
    /// Why what the other action did can't be taken back out of <paramref name="after"/>, or null with it taken back (<paramref name="taken"/>).
    /// <paramref name="rest"/> is what your play or potion did after your choice: where it acted on a creature the other action changed, it acted on
    /// the board that action left, which a value taken back can't undo.
    /// </summary>
    private static string? TakeBack(ChoiceGap gap, Player me, SimState after, IReadOnlyDictionary<Creature, int> afterIds, IEnumerable<CombatHistoryEntry> rest,
        out SimState? taken)
    {
        taken = null;
        if (gap.Gaps > 1) return "it ran in more than one of your choices";
        if (gap.Pause is not { } pause || gap.Resume is not { } resume || gap.ResumedAt < 0) return "the board around it wasn't read";
        if (!SameIds(pause.Ids, resume.Ids) || !SameIds(pause.Ids, afterIds)) return "a creature joined or left the fight meanwhile";
        var changed = OtherActionTakenBack.Changed(pause.State, resume.State);
        bool Touched(Creature? creature) => creature != null && (pause.Ids.TryGetValue(creature, out var id) ? changed.Enemies.Contains(id)
            : ReferenceEquals(creature, me.Creature) ? changed.You : changed.You || changed.Teammates);
        foreach (var entry in rest)
        {
            var actedOnChanged = entry switch
            {
                CardPlayStartedEntry => true,
                DamageReceivedEntry hit => Touched(hit.Dealer) || Touched(hit.Receiver),
                BlockGainedEntry block => Touched(block.Receiver),
                PowerReceivedEntry power => Touched(power.Applier) || Touched(power.Actor),
                _ => false,
            };
            if (actedOnChanged) return entry is CardPlayStartedEntry ? "a card played after your choice" : "what it did after your choice acted on what the other action changed";
        }
        taken = OtherActionTakenBack.State(after, pause.State, resume.State);
        return taken == null ? "your play and the other action both changed something that isn't a number" : null;
    }

    private static bool SameIds(IReadOnlyDictionary<Creature, int> first, IReadOnlyDictionary<Creature, int> second) =>
        first.Count == second.Count && first.All(entry => second.TryGetValue(entry.Key, out var id) && id == entry.Value);

    /// <summary>
    /// A play of yours that finished after another action ran during your choice: its state, powers and cards after it with what that action did taken
    /// back (decision #741), or its RanDuringPause saying what ran and why it wasn't.
    /// </summary>
    private void TakeBackFromPlay(PlayRecord rec, Player me)
    {
        if (rec.Gap.Ran is not { } ran || rec.After == null || rec.AfterIds == null || rec.PowersAfter == null || rec.FullAfter == null || _history == null)
        {
            rec.RanDuringPause = rec.Gap.Ran;
            return;
        }
        var hist = _history.Entries.ToList();
        var why = TakeBack(rec.Gap, me, rec.After, rec.AfterIds, rec.Indices.Where(index => index >= rec.Gap.ResumedAt && index < hist.Count).Select(index => hist[index]),
            out var taken);
        var full = why == null ? PlaySnapshot.TakenBack(rec.FullAfter, rec.Gap.Pause!.Full, rec.Gap.Resume!.Full) : null;
        if (why == null && full == null) why = "your play and the other action both changed a card or a relic of yours";
        if (why != null)
        {
            rec.RanDuringPause = $"{ran}; not taken back: {why}";
            return;
        }
        rec.After = taken;
        rec.PowersAfter = OtherActionTakenBack.Amounts(rec.PowersAfter, rec.Gap.Pause!.Powers, rec.Gap.Resume!.Powers);
        rec.FullAfter = full;
        ModEntry.Log.Detail($"[audit] [play] another action ran during your choice ({ran}): what it did is taken back out of the state the play left");
    }
}
