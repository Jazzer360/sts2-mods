using SpireQoL.Cards;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>
/// A side of the shown-tabs check once its simulations are over: its tabs, and whether a search behind them stopped at a cap. <see cref="Stopped"/>:
/// one of its searches was stopped before it was over (cancelled: SimBatch.Ask), so it never will be, and there's nothing to compare (decision #680).
/// </summary>
internal readonly record struct ShownSide(IReadOnlyList<TabSpec> Tabs, bool Capped, bool Stopped = false)
{
    /// <summary>A side whose searches were stopped before they were over: never finished.</summary>
    public static ShownSide NeverFinished => new(Array.Empty<TabSpec>(), Capped: false, Stopped: true);
}

/// <summary>
/// The shown-tabs check (decision #103) waiting for what it compares (decision #583): the tabs a card showed on its last frame in hand and the
/// prediction made as its play began, each finished in the background where its simulation was still running (decision #298's way), compared once
/// both are done. Pure: each side is a finisher that answers once it's done (null before), so the waiting is tested without the game.
/// </summary>
internal sealed class ShownTabsWait
{
    private readonly Func<bool, ShownSide?> _shown;

    /// <param name="shown">
    /// The shown side: its tabs once its simulations are done, null before, never waiting; called with true (the last ask) it gives its last answer.
    /// </param>
    public ShownTabsWait(Func<bool, ShownSide?> shown) => _shown = shown;

    /// <summary>
    /// Asks both sides (<paramref name="atPlay"/> the prediction as the play began, finished as the play check finishes it: null while it isn't).
    /// Not <paramref name="last"/>: false while either side is still running. Then the differences (null when none) or why it wasn't compared:
    /// a side still running at last, or one stopped before it was over (ShownNotFinished), or a search stopped at a cap (ShownCapped). A side stopped
    /// before it was over ends the wait at once (decision #680): it never finishes, so nothing waits for it to the last ask; the play's side stopped,
    /// the shown side is asked its last answer then, which stops its searches.
    /// </summary>
    public bool TryFinish(ShownSide? atPlay, bool last, out List<string>? differences, out SkipReason? skip)
    {
        differences = null;
        skip = null;
        // The play's own prediction first: the shown side isn't waited for while there's nothing to compare it with. Its last ask is made
        // whatever the play's side: it stops the shown side's searches still running (decision #677).
        var over = last || atPlay is { Stopped: true };
        var shown = atPlay == null && !over ? null : _shown(over);
        if (shown == null && !over) return false;
        if (shown is not { Stopped: false } shownSide || atPlay is not { Stopped: false } atPlaySide) skip = SkipReason.ShownNotFinished;
        else if (shownSide.Capped || atPlaySide.Capped) skip = SkipReason.ShownCapped;
        else differences = Differences(shownSide.Tabs, atPlaySide.Tabs);
        return true;
    }

    /// <summary>
    /// The tabs shown against the tabs predicted as the play began, by what the player sees of each (decision #103): one line per tab shown and not
    /// predicted, predicted and not shown, or shown otherwise than predicted. Null when they look the same.
    /// </summary>
    public static List<string>? Differences(IReadOnlyList<TabSpec> shown, IReadOnlyList<TabSpec> atPlay)
    {
        var before = shown.GroupBy(tab => tab.Key).ToDictionary(sameKey => sameKey.Key, sameKey => Look(sameKey.First()));
        var then = atPlay.GroupBy(tab => tab.Key).ToDictionary(sameKey => sameKey.Key, sameKey => Look(sameKey.First()));
        var differences = new List<string>();
        foreach (var (key, was) in before)
        {
            if (!then.TryGetValue(key, out var predicted)) differences.Add($"tabs shown: {key} shown ({was}), not predicted as the play began");
            else if (predicted != was) differences.Add($"tabs shown: {key} shown as {was}, predicted {predicted} as the play began");
        }
        foreach (var (key, predicted) in then)
            if (!before.ContainsKey(key)) differences.Add($"tabs shown: {key} not shown, predicted ({predicted}) as the play began");
        return differences.Count > 0 ? differences : null;
    }

    /// <summary>What the player sees of a tab: crossed or plain, the aim marker, its number or text.</summary>
    private static string Look(TabSpec tab)
    {
        var parts = new List<string> { tab.Crossed ? "crossed" : "plain" };
        if (tab.Aimed) parts.Add("aimed");
        if (tab.Number is { } number) parts.Add(number.ToString());
        if (tab.NumberText != null) parts.Add(tab.NumberText);
        if (tab.Text != null) parts.Add(tab.Text);
        return string.Join(" ", parts);
    }
}
