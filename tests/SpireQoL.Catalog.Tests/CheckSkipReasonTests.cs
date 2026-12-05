using System.Reflection;
using SpireQoL.Diagnostics;
using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every skip reason is one of a closed set (decision #578: SkipReason), its group its own (decision #577): a check skipped because the play ended
/// the fight is nothing to check, so it isn't held against the turn; a gap names an open TRACKER item.
/// </summary>
public class CheckSkipReasonTests
{
    [Fact]
    public void TheFightEndedIsAnExpectedSkip()
    {
        Assert.Equal(SkipGroup.Expected, new CheckSkip("preview", SkipReason.FightEnded).Group);
        Assert.Equal(SkipGroup.Expected, new CheckSkip("lethal", SkipReason.FightEndedKillsUnread).Group);
        Assert.Equal(SkipGroup.Expected, new CheckSkip("state after the play", SkipReason.TurnEnded).Group);
    }

    /// <summary>The mod's types: every skip goes through one of these.</summary>
    private static Assembly Mod => typeof(CheckSkip).Assembly;

    /// <summary>
    /// Decision #578: every way an audit skips a check takes a typed reason, never a bare string, so rewording a reason can't move it to another
    /// group: each method named Skip or Skipped in the mod, and CheckSkip's and CheckSkipped's constructors, take a SkipReason and no string but
    /// the check's name, the audit's and the detail. A field or property that keeps a skip's reason for later (a play's AfterSkipped, ShownSkip,
    /// PicksUnread; a potion's Skipped) is a SkipReason too.
    /// </summary>
    [Fact]
    public void EverySkipTakesATypedReason()
    {
        var allowedStrings = new HashSet<string>(StringComparer.Ordinal) { "what", "What", "audit", "Audit", "detail", "Detail" };
        const BindingFlags Everything = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var offenders = new List<string>();
        var seen = 0;
        foreach (var type in Mod.GetTypes())
        {
            IEnumerable<MethodBase> skips = type.GetMethods(Everything).Where(method => method.Name is "Skip" or "Skipped");
            if (type == typeof(CheckSkip) || type == typeof(CheckSkipped)) skips = skips.Concat(type.GetConstructors(Everything).Where(constructor => constructor.GetParameters().Length > 1));
            foreach (var skip in skips)
            {
                var parameters = skip.GetParameters();
                // LINQ's Skip(count) isn't an audit's.
                if (parameters.Any(parameter => parameter.ParameterType == typeof(int)) && !parameters.Any(parameter => parameter.ParameterType == typeof(SkipReason))) continue;
                seen++;
                if (!parameters.Any(parameter => parameter.ParameterType == typeof(SkipReason)))
                    offenders.Add($"{type.Name}.{skip.Name}: no SkipReason parameter");
                foreach (var parameter in parameters.Where(parameter => parameter.ParameterType == typeof(string) && !allowedStrings.Contains(parameter.Name!)))
                    offenders.Add($"{type.Name}.{skip.Name}: a string parameter '{parameter.Name}'");
            }
            if (type.Namespace is not ("SpireQoL.Diagnostics" or "SpireQoL.Features")) continue;
            foreach (var field in type.GetFields(Everything).Where(field => !field.Name.Contains("k__BackingField", StringComparison.Ordinal)))
                if (Kept(field.Name) && field.FieldType == typeof(string)) offenders.Add($"{type.Name}.{field.Name}: a string field");
            foreach (var property in type.GetProperties(Everything))
                if (Kept(property.Name) && property.PropertyType == typeof(string)) offenders.Add($"{type.Name}.{property.Name}: a string property");
        }
        Assert.True(seen >= 4, $"the scan found only {seen} skip methods: it no longer finds them");
        Assert.True(offenders.Count == 0, "a skip's reason must be a SkipReason (decision #578):\n" + string.Join("\n", offenders));

        static bool Kept(string name) => name.EndsWith("Skip", StringComparison.Ordinal) || name.EndsWith("Skipped", StringComparison.Ordinal) || name == "PicksUnread";
    }

    /// <summary>Every reason declared once: its text its own, a name and an item (a gap's TRACKER item, the audit holding a held one, why an expected one has nothing to check).</summary>
    [Fact]
    public void EveryReasonIsDeclaredOnceWithItsItem()
    {
        var all = SkipReason.All;
        Assert.True(all.Count > 80, $"only {all.Count} reasons declared: SkipReason.All no longer reads them");
        var repeated = all.GroupBy(reason => reason.Text).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        Assert.True(repeated.Count == 0, "reasons declared twice: " + string.Join("; ", repeated));
        Assert.All(all, reason => Assert.False(string.IsNullOrWhiteSpace(reason.Item), reason.Text));
        Assert.All(all.Where(reason => reason.Group == SkipGroup.Held), reason => Assert.Equal(Audits.Forecast, reason.Item));
        Assert.All(all, reason => Assert.Same(reason, reason.Declared));
    }

    /// <summary>Decision #577: every gap's TRACKER item is an open item there (its line starts with the words its reason names).</summary>
    [Fact]
    public void EveryGapNamesAnOpenTrackerItem()
    {
        var open = File.ReadAllLines(Path.Combine(RepoRoot(), "docs", "TRACKER.md"))
            .Where(line => line.StartsWith("- [ ] ", StringComparison.Ordinal) || line.StartsWith("- [~] ", StringComparison.Ordinal))
            .Select(line => line[6..]).ToList();
        var missing = SkipGroups.TrackerItems.Where(item => !open.Any(line => line.StartsWith(item, StringComparison.Ordinal))).ToList();
        Assert.True(missing.Count == 0, "gap items with no open TRACKER line starting with their words: " + string.Join("; ", missing));
    }

    /// <summary>
    /// The owner's call (decision #578): a count you choose inside the play (Purity's exhausts) is your pick, nothing to check past it; any other
    /// branch not followed is a gap with its reason after it.
    /// </summary>
    [Fact]
    public void ACountYouChooseIsYourPick()
    {
        Assert.Equal(SkipReason.PickHowManyFromHand, ProcAudit.Unmodelled(SpireQoL.Sim.SimEngine.ChosenCountFromHand));
        Assert.Equal(SkipReason.PickHowManyIntoHand, ProcAudit.Unmodelled(SpireQoL.Sim.SimEngine.ChosenCountIntoHand));
        Assert.Equal(SkipGroup.Expected, ProcAudit.UnmodelledOr(new[] { SpireQoL.Sim.SimEngine.ChosenCountFromHand }, SkipReason.BranchNotModelled).Group);
        var other = ProcAudit.Unmodelled("a Sly card you discard plays itself, and its play isn't built");
        Assert.Equal((SkipGroup.Gap, "not modelled: a Sly card you discard plays itself, and its play isn't built"), (other.Group, other.Text));
        Assert.Same(SkipReason.BranchNotModelled,
            ProcAudit.UnmodelledOr(new[] { SpireQoL.Sim.SimEngine.ChosenCountFromHand, "a Sly card you discard plays itself, and its play isn't built" }, SkipReason.BranchNotModelled));
        Assert.Same(SkipReason.BranchNotModelled, ProcAudit.UnmodelledOr(Array.Empty<string>(), SkipReason.BranchNotModelled));
    }

    /// <summary>
    /// The owner's call (decision #581): whether you take the one card a pick you may skip offers (Discovery, Colorless Potion: decision #408) is
    /// your pick as a count is, both ways the simulator stops at it.
    /// </summary>
    [Fact]
    public void WhetherYouTakeAnOfferedCardIsYourPick()
    {
        Assert.Equal(SkipReason.PickWhetherToTakeHandSize, ProcAudit.Unmodelled(SpireQoL.Sim.SimEngine.SkippedPickUnknown));
        Assert.Equal(SkipReason.PickWhetherToTakeActedOn, ProcAudit.Unmodelled(SpireQoL.Sim.SimEngine.SkippedPickActedOn));
        Assert.All(new[] { SpireQoL.Sim.SimEngine.SkippedPickUnknown, SpireQoL.Sim.SimEngine.SkippedPickActedOn },
            reason => Assert.Equal(SkipGroup.Expected, ProcAudit.Unmodelled(reason).Group));
        Assert.Same(SkipReason.PickWhetherToTakeHandSize,
            ProcAudit.UnmodelledOr(new[] { SpireQoL.Sim.SimEngine.SkippedPickUnknown, SpireQoL.Sim.SimEngine.ChosenCountFromHand }, SkipReason.BranchNotModelled));
        Assert.Same(SkipReason.BranchNotModelled,
            ProcAudit.UnmodelledOr(new[] { SpireQoL.Sim.SimEngine.SkippedPickUnknown, "a Sly card you discard plays itself, and its play isn't built" }, SkipReason.BranchNotModelled));
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "CLAUDE.md"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
