using MegaCrit.Sts2.Core.Combat;
using SpireQoL.Telemetry;
using Sts2Mods.Core.Game;

namespace SpireQoL.Diagnostics;

/// <summary>
/// The fight in progress, watched for its state going back (decision #852: FightTimeline), from the game's own state: its round, its history's length,
/// its state object. Every audit that holds what happened to what it kept from earlier in the fight asks it before a check, and stops for the rest of
/// the fight once it went back. A fight in a run that went back (decision #854: RunRestore, a restore through the menu) stops the same way.
/// </summary>
internal static class FightRestore
{
    private static readonly FightTimeline Timeline = new();

    /// <summary>After every frame, whichever audits are on (a late frame): out of any fight, the next one starts over; in one, what it shows now.</summary>
    public static void AfterFrame()
    {
        if (Sts2State.Combat is { } combat) Look(combat);
        else Timeline.OutOfFight();
    }

    /// <summary>
    /// The fight's state went back since it began, or the run it's in went back (decision #854). Read now, so a check from inside the game's own code (a
    /// roll, an action finishing) sees a restore made since the last frame; still true on the frame the fight ends, until the frame is over.
    /// </summary>
    public static bool WentBack
    {
        get
        {
            if (Sts2State.Combat is { } combat) Look(combat);
            return Timeline.WentBack != null || RunRestore.WentBack;
        }
    }

    /// <summary>Why a check is skipped where <see cref="WentBack"/>: the fight's own state, or the run's (a restore through the menu).</summary>
    public static SkipReason Reason => Timeline.WentBack != null ? SkipReason.FightWentBack : SkipReason.RunWentBack;

    private static void Look(CombatState combat)
    {
        if (Timeline.Observe(combat, combat.RoundNumber, CombatManager.Instance.History.Entries.Count()))
            ModEntry.Log.Detail($"[audit] the fight's state went back ({Timeline.WentBack}): its checks stop for the rest of it");
    }
}
