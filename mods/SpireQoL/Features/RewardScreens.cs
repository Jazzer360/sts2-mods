namespace SpireQoL.Features;

/// <summary>
/// Which card reward the reward check is about (decision #929), by its screen: each card reward opens one of its own (NCardRewardSelectionScreen.ShowScreen),
/// and the game closes it once the pick is done, every relic's part in it too: CardReward.OnSelect awaits CardPileCmd.Add, which awaits each listener's
/// AfterCardChangedPiles (Bing Bong's copy, Lucky Fysh's gold), and only then takes the screen away. So what joined your deck between a screen's opening and
/// its going is that reward's, with nothing to wait for after.
/// </summary>
internal static class RewardScreens
{
    internal enum Step
    {
        /// <summary>The same screen, up or covered by another (the map), or none.</summary>
        None,
        /// <summary>A card reward opened: what it predicts is kept.</summary>
        Open,
        /// <summary>The screen watched has gone: its pick is checked.</summary>
        Check,
        /// <summary>Another card reward is up in its place, with no frame between: the first one's pick is checked, then this one is kept.</summary>
        CheckThenOpen,
    }

    /// <summary>What a frame does: the screen <paramref name="watched"/> (null: none), whether it's still open, and the one on top now (<paramref name="shown"/>, null: none).</summary>
    internal static Step Next(ulong? watched, bool stillOpen, ulong? shown)
    {
        if (shown == null) return watched != null && !stillOpen ? Step.Check : Step.None;
        if (watched == null) return Step.Open;
        return watched == shown ? Step.None : Step.CheckThenOpen;
    }
}
