using System.Text;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The part of a tab parity file's line every such test writes the same way (decision #521), so the tests hold their tabs to one text: each tab (its
/// key, crossing, chance, number, amount, the play check's range and aim), then what each source fires in every outcome and in some (the play check's
/// `FiresBy`), and, for the tests that keep it, each source's crossing for its owner.
/// </summary>
internal static class TabParityText
{
    /// <summary>The tabs, then "| checked " and what each source fires, by source name.</summary>
    public static void AppendTabs(StringBuilder text, CardTabs tabs)
    {
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")}"
                + $" amount {tab.Amount} {tab.AuditMin}-{tab.AuditMax}{(tab.Aimed ? " aimed" : "")}; ");
        text.Append("| checked ");
        foreach (var (source, (every, any)) in tabs.FiresBy.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            text.Append($"{source} {string.Concat(every.Select(fires => fires ? '1' : '0'))}/{string.Concat(any.Select(fires => fires ? '1' : '0'))}; ");
    }

    /// <summary>
    /// "| seen " and each modelled source's crossing: for its owner (<paramref name="byOwner"/>, "Model@owner"), or for you. The "Flash" in it is the
    /// play check's way of seeing a source go off as these files were written; decision #512 took that away, and the word stays until the owner agrees
    /// to these files changing (TRACKER §24, item 15).
    /// </summary>
    public static void AppendSeen(StringBuilder text, IEnumerable<TabSource> sources, bool byOwner)
    {
        text.Append("| seen ");
        if (byOwner)
        {
            foreach (var source in sources.Select(source => (source.Model, Owner: source.Owner ?? Who.You)).Distinct())
                if (SimModels.Get(source.Model) is { } model)
                    text.Append($"{source.Model}@{source.Owner} Flash {(model.HarmfulFor(source.Owner) ? "crossed" : "plain")}; ");
            return;
        }
        foreach (var source in sources.Select(source => source.Model).Distinct())
            if (SimModels.Get(source) is { } model)
                text.Append($"{source} Flash {(model.HarmfulFor(Who.You) ? "crossed" : "plain")}; ");
    }
}
