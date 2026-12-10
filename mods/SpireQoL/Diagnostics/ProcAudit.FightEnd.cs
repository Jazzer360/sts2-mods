using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Diagnostics;

/// <summary>
/// ProcAudit, part: the hits of a play that won the fight that the game doesn't log (decision #742). CreatureCmd.Damage logs each hit's result
/// (History.DamageReceived) only while the fight isn't ending (CombatManager.IsInProgress and not IsEnding), so the killing hit and every hit after it
/// are missing from the play's window, and the damage checks had to skip a shortfall on a winning play. Every hit is told to Hook.AfterDamageGiven
/// with its dealer, its result and its card, whatever the fight's state (on both branches), so a hit the history doesn't hold is read there.
/// </summary>
public sealed partial class ProcAudit
{
    /// <summary>A hit the game didn't log as the fight was ending: who took it, who dealt it, its card, and what it dealt (with overkill, as the damage checks count).</summary>
    internal readonly record struct UnloggedHit(Creature Receiver, Creature? Dealer, CardModel? CardSource, int Dealt);

    /// <summary>Hook.AfterDamageGiven is observed: a winning play's unlogged hits are read, so its damage shortfalls are checked.</summary>
    private static bool _unloggedHitsRead;

    /// <summary>How far back in the fight's log a hit's own entry is looked for: the hits of one damage are logged together, just before it's told.</summary>
    private const int LoggedWithin = 64;

    /// <summary>
    /// Harmony prefix on Hook.AfterDamageGiven (observes only): a hit of the play running now that the history doesn't hold, because the fight was
    /// ending as it landed, is kept on the play (its parameter names are the game's, on both branches).
    /// </summary>
    internal static void DamageGivenPrefix(Creature? dealer, DamageResult results, CardModel? cardSource)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            if (_instance is not { } procAudit || procAudit._current is not { } play || procAudit._history is not { } history
                || !CombatManager.Instance.IsOverOrEnding || !play.TurnEnd.IsThePlays(TurnEndRunning()) || Logged(history, results)) return;
            play.Unlogged.Add(new UnloggedHit(results.Receiver, dealer, cardSource, results.TotalDamage + results.OverkillDamage));
        }
        catch
        {
            // diagnostics only
        }
    }

    /// <summary>The fight's log holds this hit's result (it landed before the fight was ending), among its newest entries.</summary>
    private static bool Logged(CombatHistory history, DamageResult result)
    {
        var entries = history.Entries as IReadOnlyList<CombatHistoryEntry> ?? history.Entries.ToList();
        for (var i = entries.Count - 1; i >= Math.Max(0, entries.Count - LoggedWithin); i--)
            if (entries[i] is DamageReceivedEntry hit && ReferenceEquals(hit.Result, result)) return true;
        return false;
    }
}
