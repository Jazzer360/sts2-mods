namespace SpireQoL.Telemetry;

/// <summary>What a skipped check means for its turn (decision #577).</summary>
public enum SkipGroup
{
    /// <summary>Something not modelled, or a check that couldn't run: the turn counts as not fully checked (amber), and the reason names its TRACKER item.</summary>
    Gap,
    /// <summary>Nothing to check: the fight or your turn ended before the check could look, or a pick inside the play (decision #167). Counts as checked.</summary>
    Expected,
    /// <summary>Another check holds it (the enemy turn's check, for what your turn's end pays): the turn counts by that check's result.</summary>
    Held,
}

/// <summary>
/// Every skip reason the audits give, sorted into its group (decision #577), by a phrase of its reason: one rule for the session's counts
/// (SessionStats), the dev dashboard's squares and its headline. A reason no rule names is a gap until it's sorted
/// (<see cref="Unsorted"/>); CheckSkipReasonTests scans the audits' reasons for one.
/// </summary>
public static class SkipGroups
{
    /// <summary>
    /// A reason's group and what goes with it: for a gap, the words that start its TRACKER item; for a held skip, the audit that holds it; for an
    /// expected one, why there's nothing to check.
    /// </summary>
    public sealed record Sorted(SkipGroup Group, string Item);

    /// <summary>The item of a reason no rule names: a gap until it's sorted here.</summary>
    public const string Unsorted = "a skip reason not sorted yet (SkipGroups)";

    private const string FightOver = "the fight ended before the check could look";
    private const string YourPick = "a pick inside the play is a decision of its own (decision #167)";

    /// <summary>
    /// The rules, first match wins: what's never a gap first (the fight's or the turn's end, a later check's, your pick), then the gaps by the
    /// TRACKER item each one is (the words its line starts with), the general "not modelled" and caps last.
    /// </summary>
    private static readonly (string Phrase, SkipGroup Group, string Item)[] Rules =
    {
        // Nothing to check: what the game didn't let happen.
        ("the fight ended", SkipGroup.Expected, FightOver),
        ("the play ended your turn", SkipGroup.Expected, "your turn's end ran before the check could look"),
        ("the game never rolled the moves", SkipGroup.Expected, FightOver),
        ("event option: the run ended", SkipGroup.Expected, "the run ended before the option's outcome"),
        ("boss start: another fight came first", SkipGroup.Expected, "no boss fight came next"),
        ("mend: left the rest site before the heal landed", SkipGroup.Expected, "the heal never landed"),
        ("an enemy about to blow", SkipGroup.Expected, "a Waterfall Giant about to blow explodes on its turn whatever the play does"),
        ("a potion that acts on its own", SkipGroup.Expected, "no decision of yours: the potion used itself"),
        // Held by the enemy turn's check (the forecast audit compares what your turn's end pays).
        ("the forecast check holds", SkipGroup.Held, Audits.Forecast),
        // Your pick (decision #167): which card you pick inside a play is a decision of its own, never predicted.
        ("your pick inside the play", SkipGroup.Expected, YourPick),
        ("the card you picked played itself", SkipGroup.Expected, YourPick),
        // A chance shown as a chance: one bonus paid in some outcomes only is never a mismatch.
        ("paid in some outcomes only", SkipGroup.Expected, "a roll decides it: shown as a chance"),

        // Gaps, by their TRACKER item.
        ("tabs shown: ", SkipGroup.Gap, "The shown-tabs check (tabs in hand against the play's start)"),
        ("projection: ", SkipGroup.Gap, "The intent check's skips"),
        ("the pick's auto-plays hit different random enemies", SkipGroup.Gap, "Auto-plays inside a play ("),
        ("random auto-plays", SkipGroup.Gap, "Auto-plays inside a play ("),
        ("auto-played cards", SkipGroup.Gap, "Auto-plays inside a play ("),
        ("fired on a drawn card; no simulation to tell", SkipGroup.Gap, "Draw-reactive sources ("),
        ("fired after a random hit or kill; no simulation to tell", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("an aimed tab, with no complete simulation", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("no finished outcome at", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("no outcome for the target it was played at", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("no simulated play for its target", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("no death chances for the target it was played at", SkipGroup.Gap, "\"fired after a random hit or kill; no simulation to tell\""),
        ("another action ran during your choice", SkipGroup.Gap, "\"another action ran during your choice\""),
        ("aimed at a teammate", SkipGroup.Gap, "\"aimed at a teammate; the simulator applies it to you\""),
        ("its tabs were computed before another play finished", SkipGroup.Gap, "\"its tabs were computed before another play finished\""),
        ("an extra turn", SkipGroup.Gap, "\"an extra turn (no enemy turn to compare)\""),
        ("a teammate's hand changes it", SkipGroup.Gap, "Multiplayer skips ("),
        ("a teammate's end-of-turn pick", SkipGroup.Gap, "Multiplayer skips ("),
        ("a teammate auto-played a card", SkipGroup.Gap, "Multiplayer skips ("),
        ("a pick of yours among its branches", SkipGroup.Gap, "The player's own picks inside a play ("),
        ("your pick's auto-plays are simulated apart", SkipGroup.Gap, "Decisions, Decisions: one simulation of the whole play"),
        ("simulation pending", SkipGroup.Gap, "Skip reasons the play and forecast audits still count"),
        ("didn't finish", SkipGroup.Gap, "Skip reasons the play and forecast audits still count"),
        ("the forecast had no result by the enemy turn", SkipGroup.Gap, "The forecast audit skips"),
        ("the forecast was still on its way", SkipGroup.Gap, "The forecast audit skips"),
        ("captured", SkipGroup.Gap, "Capture failures ("),
        ("couldn't read the state", SkipGroup.Gap, "Capture failures ("),
        ("no simulation for this card", SkipGroup.Gap, "Capture failures ("),
        ("couldn't read the potion's use", SkipGroup.Gap, "Capture failures ("),
        ("the models weren't read yet", SkipGroup.Gap, "Capture failures ("),
        ("another source made cards", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("after a random kill", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("an end-of-turn auto-play", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("no check came for this turn's enemy turn", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("the reader doesn't read", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("card rule: ", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("event option: chosen before its reading was ready", SkipGroup.Gap, "Skip reasons without an item of their own"),
        ("the enemy's move rules couldn't be read", SkipGroup.Gap, "The intent check's skips"),
        ("the forecast before the roll failed", SkipGroup.Gap, "The intent check's skips"),
        ("a random branch's weight", SkipGroup.Gap, "The intent check's skips"),
        // Last: what the simulator doesn't follow, and searches stopped at a cap (each Unmodelled reason has its own item; a cap is the violet turns').
        ("not modelled", SkipGroup.Gap, "Not modelled, or stopped at a cap"),
        ("didn't model", SkipGroup.Gap, "Not modelled, or stopped at a cap"),
        ("stopped at", SkipGroup.Gap, "Not modelled, or stopped at a cap"),
    };

    /// <summary>A skip reason's group (a gap, with <see cref="Unsorted"/>, when no rule names it).</summary>
    public static Sorted Of(string reason)
    {
        foreach (var (phrase, group, item) in Rules)
            if (reason.Contains(phrase, StringComparison.Ordinal)) return new Sorted(group, item);
        return new Sorted(SkipGroup.Gap, Unsorted);
    }

    /// <summary>The group's name in the dev stream ("gap", "expected", "held").</summary>
    public static string Name(SkipGroup group) => group switch
    {
        SkipGroup.Expected => "expected",
        SkipGroup.Held => "held",
        _ => "gap",
    };

    /// <summary>Every rule's TRACKER item words, for the test that each one is an open TRACKER item.</summary>
    public static IEnumerable<string> TrackerItems => Rules.Where(rule => rule.Group == SkipGroup.Gap).Select(rule => rule.Item).Distinct();
}
