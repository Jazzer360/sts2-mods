using SpireQoL.Telemetry;

namespace SpireQoL.Diagnostics;

/// <summary>
/// A check one play leaves out (decision #92, rule 1: a skipped check is a gap, not a pass): what wasn't checked, why, and the
/// detail. Counted by <see cref="Reason"/> in the combat summary and the dev stream, so <see cref="Why"/> stays free of names and
/// amounts (the same gap adds up across plays) and those go in <see cref="Detail"/>.
/// </summary>
/// <param name="What">The check ("block", "state after the play"), or empty when the skip covers every check of what it names.</param>
/// <param name="Why">Why (decision #578: one of the closed set, with its group).</param>
internal sealed record CheckSkip(string What, SkipReason Why, string? Detail = null)
{
    /// <summary>What it's counted under: "block: random auto-plays", or the why alone, with its group.</summary>
    public SkipReason Counted => Why.Under(What);

    /// <summary>What it's counted under, in words.</summary>
    public string Reason => Counted.Text;

    /// <summary>The log line: "block: not checked (random auto-plays): predicted 4, actual 7".</summary>
    public string Line => (What.Length > 0 ? $"{What}: not checked ({Why.Text})" : $"not checked ({Why.Text})") + (Detail == null ? "" : $": {Detail}");

    /// <summary>
    /// What the skip means for its turn: a gap, nothing to check, or held by another check (decisions #577, #578: its reason's own). Nothing to
    /// check when the play ended the fight, so the game stopped logging (its history skips the killing hit on) or cleaned up before the check
    /// could look, or ended your turn (Void Form), so the end of the turn ran before the check could look.
    /// </summary>
    public SkipGroup Group => Why.Group;
}

/// <summary>
/// A play check's [model] lines, logged after it: notes about our model of the card, and the checks the play leaves out, each a
/// <see cref="CheckSkip"/> (kept in <see cref="Skips"/> to be counted) and a line. <see cref="Skip"/> is the one way to write a skip.
/// </summary>
internal sealed class ModelLines : List<string>
{
    public List<CheckSkip> Skips { get; } = new();

    /// <summary>A check this play leaves out, and why (see <see cref="CheckSkip"/>).</summary>
    public void Skip(string what, SkipReason why, string? detail = null)
    {
        var skip = new CheckSkip(what, why, detail);
        Skips.Add(skip);
        Add(skip.Line);
    }
}
