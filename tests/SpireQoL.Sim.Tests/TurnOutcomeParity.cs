using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The parity recordings of the relics whose crossed tab is judged on the turn's outcome since their conversion (decision #483: Pocketwatch, Pael's
/// Tears, Pael's Eye): each scenario's line is its board, the plays, the last play's tabs, then what the simulation did ("| " on). What it did must be
/// what the hand-written model did in every scenario; the tabs too, but where the board names a reason the rule changes them on purpose (a test's
/// <c>reviewed</c>: the play wins the fight, so no next turn comes; the turn's end plays a card, which counts too), the tabs alone may differ.
/// </summary>
internal static class TurnOutcomeParity
{
    /// <summary>What a scenario's line says the simulation did: everything from its first "| ".</summary>
    public static string Done(string line) => line[Math.Max(0, line.IndexOf("| ", StringComparison.Ordinal))..];

    /// <summary>
    /// Holds <paramref name="actual"/> to the recording at <paramref name="path"/>: the same line, or, where <paramref name="reviewed"/> names why the
    /// tabs changed on purpose (from the line now), the same simulation. Returns the reviewed differences, each with its reason.
    /// </summary>
    public static List<(string Recorded, string Now, string Why)> Hold(IReadOnlyList<string> actual, string path, Func<string, string?> reviewed)
    {
        var expected = File.ReadAllLines(path);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        var differences = new List<(string, string, string)>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
        {
            if (actual[scenario] == expected[scenario]) continue;
            if (Done(actual[scenario]) == Done(expected[scenario]) && reviewed(actual[scenario]) is { } why)
            {
                differences.Add((expected[scenario], actual[scenario], why));
                continue;
            }
            changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        }
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
        return differences;
    }
}
