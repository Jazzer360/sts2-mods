using System.Reflection;

namespace SpireQoL.Telemetry;

/// <summary>
/// Why a check was skipped (decision #578): one of a closed set, each declared here with its group (decision #577: a gap, nothing to check, or held
/// by another check) and what goes with it (a gap's TRACKER item, the audit that holds a held one, why an expected one has nothing to check), and the
/// text it's counted under in the logs, the dev stream, the session's summary and the Sentry sync. Every audit's skip takes one, never a bare
/// string, so rewording a reason can't move it to another group. A reason's text can carry a variable part (<see cref="With"/>: what isn't modelled;
/// <see cref="Under"/>: the check it skips), never its group.
/// </summary>
public sealed partial class SkipReason
{
    /// <summary>What it's counted under ("not modelled: you choose how many cards it takes from your hand").</summary>
    public string Text { get; }

    /// <summary>What the skip means for its turn.</summary>
    public SkipGroup Group { get; }

    /// <summary>For a gap, the words its open TRACKER item starts with; for a held skip, the audit that holds it; for an expected one, why there's nothing to check.</summary>
    public string Item { get; }

    /// <summary>The reason declared here that this one is (itself, or the one its variable part was added to).</summary>
    public SkipReason Declared { get; }

    private SkipReason(string text, SkipGroup group, string item, SkipReason? declared)
    {
        Text = text;
        Group = group;
        Item = item;
        Declared = declared ?? this;
    }

    private static SkipReason Gap(string text, string trackerItem) => new(text, SkipGroup.Gap, trackerItem, declared: null);

    private static SkipReason NothingToCheck(string text, string why) => new(text, SkipGroup.Expected, why, declared: null);

    private static SkipReason HeldBy(string text, string audit) => new(text, SkipGroup.Held, audit, declared: null);

    /// <summary>The same reason with its variable part after it ("not modelled" with what: "not modelled: ...").</summary>
    public SkipReason With(string variablePart) => new($"{Text}: {variablePart}", Group, Item, Declared);

    /// <summary>The same reason under the check it skips ("block: random auto-plays", "next turn's bonus: paid in some outcomes only").</summary>
    public SkipReason Under(string check) => check.Length == 0 ? this : new($"{check}: {Text}", Group, Item, Declared);

    public override string ToString() => Text;

    /// <summary>Every reason declared (the public static fields of this class).</summary>
    public static IReadOnlyList<SkipReason> All => AllDeclared.Value;

    private static readonly Lazy<IReadOnlyList<SkipReason>> AllDeclared = new(() => typeof(SkipReason)
        .GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(SkipReason))
        .Select(field => (SkipReason)field.GetValue(null)!).ToList());
}
