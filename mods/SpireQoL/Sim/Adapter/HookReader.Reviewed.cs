namespace SpireQoL.Sim;

public static partial class HookReader
{
    /// <summary>
    /// The hooks the reader stops in that were reviewed on both branches' code as changing nothing a simulation follows, or as followed elsewhere (decision
    /// #903), by "Class.Hook", each with why: the hook isn't run, and its class's other hooks are. Asked only where a hook doesn't read, so one the reader
    /// learns is run (UnrunHookTests fails an entry nothing needs, and any gap with no entry here).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> ReviewedHooks = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["HeistPower.BeforeDeath"] = "it adds stolen gold to the fight's rewards: after the fight",
        ["SwipePower.BeforeDeath"] = "it adds the stolen card to the fight's rewards: after the fight",
        ["NoEnergyGainPower.ModifyEnergyGain"] = "nothing in the game applies the power (UnrunHookTests holds it to that)",
        ["NoEnergyGainPower.AfterModifyingEnergyGain"] = "nothing in the game applies the power (UnrunHookTests holds it to that)",
        ["PainfulStabsPower.AfterAttack"] = "it makes Wounds into the discard pile of each player its attack hit, by no one (creator null: no created-card hook hears them), as a move's status cards are: your next turns' cards",
        ["Bookmark.AfterFlush"] = "it lowers a retained card's cost as the hand is flushed: your next turn's hand",
        ["IceCream.ShouldPlayerResetEnergy"] = "it keeps unspent energy as a turn starts: energy, which a projection doesn't follow",
        ["Thumbscrew.ModifyAttackHitCount"] = "asked live as a play is read (Hook.ModifyAttackHitCount in BoardCounts.HitsPerPlay), as the card's preview asks it",
        ["WhisperingEarring.AfterAutoPrePlayPhaseEnteredLate"] = "it plays its owner's first hand (TurnNumber 1): before the fight's first decision",
        ["Wuppy.AfterCurrentHpChanged"] = "it keeps the pet's HP on the relic for the next fight",
        ["Aeonglass.AfterCardGeneratedForCombat"] = "it gives a made Wither the upgrades Aeonglass has given: run on the card's copy as its profile is read (decision #402: SimAdapter.AsGenerated)",
        ["DecimillipedeSegmentBack.AfterDeath"] = "it only changes a texture",
        ["DecimillipedeSegmentFront.AfterDeath"] = "it only changes a texture",
        ["DecimillipedeSegmentMiddle.AfterDeath"] = "it only changes a texture",
        ["Glam.EnchantPlayCount"] = "the game's play count, asked live as a play is read (CardModel.GetEnchantedReplayCount)",
        ["Spiral.EnchantPlayCount"] = "the game's play count, asked live as a play is read (CardModel.GetEnchantedReplayCount)",
        ["Goopy.AfterCardPlayed"] = "its amount grows after each play: a replay in the same play gets it from the play's growth (PlayGrowth, decision #160), a later turn from the card",
    };

    /// <summary>
    /// The classes none of whose hooks are run, reviewed whole (decision #903), each with why: what the hooks do together changes nothing a simulation
    /// follows, and running only the ones that read would be wrong.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> ReviewedClasses = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PowerId.ShowOff.Name] = "its hooks follow the shot of its owner's next arrow, raise the Aim of the Show Off card that applied it on a kill (read from the card on its next play), and take the power off",
    };

    /// <summary>
    /// Every one of these hooks (a class's gaps, ModelReading.OnlyGaps) runs only as a turn starts or ends: what they do then is stated where a simulation
    /// reaches it (ReadModels.TurnStartGaps, TurnEndGaps), so the class needs no unread model (decision #903).
    /// </summary>
    internal static bool StatedAsATurnsGap(IReadOnlyList<string>? gaps) =>
        gaps != null && gaps.All(hook => StartsATurn(hook) || PlayersTurnStartHooks.Contains(hook) || SideTurnEndHooks.Contains(hook));
}
