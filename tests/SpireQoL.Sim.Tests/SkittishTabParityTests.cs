using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Skittish's tab and block, as a card's play shows them: 300 generated fights, enemies with Skittish (some with block, some with its block already
/// gained this turn, some with Hardened Shell, which can leave a hit no HP past it), you and sometimes a teammate, an Attack aimed at each enemy, at all
/// of them or at a random one, with one to four hits, some played twice, each simulated against ending the turn now and read into its tabs by the
/// rules the game shows them by (CardTabs: every tab's key, crossing, number, chance and aim marker, in order, and what the play check holds the play
/// to), with each enemy's block and Skittish's use in every branch. Recorded with the hand-written model (Cases/skittish-tab-parity.txt,
/// SPIREQOL_RECORD_SKITTISH_TABS=path writes it): read from its code (decision #421) it must show the same.
/// </summary>
public class SkittishTabParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "skittish-tab-parity.txt");

    [Fact]
    public void TheTabsAreWhatTheHandWrittenModelShowed()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Tabs(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_SKITTISH_TABS") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        // What the play check holds the play to is a read model's flash log (decision #199), its acting log for the hand-written one: Skittish's code
        // calls no Flash(), so the game shows none and the check expects none where the hand-written model's acting log expected one. Every other
        // part is held as recorded.
        var changed = actual.Zip(expected).Where(pair => WithoutTheCheck(pair.First) != WithoutTheCheck(pair.Second)).Select(pair => $"{pair.Second}\n  now: {pair.First}").ToList();
        Assert.True(expected.Length == actual.Count && changed.Count == 0, $"the tabs changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(6))}");
        Assert.All(actual, line => Assert.DoesNotContain('1', Checked(line)));
    }

    /// <summary>A recorded line's "checked" part: what the play check holds each source to.</summary>
    private static string Checked(string line) => line[(line.IndexOf("| checked ", StringComparison.Ordinal) + "| checked ".Length)..line.IndexOf("| seen ", StringComparison.Ordinal)];

    /// <summary>
    /// A line as compared: without its "checked" part, and each outcome's branches as the distinct HP and block they end with. The hand-written model kept
    /// its attack's bits in its Data after the attack, so branches that end the same stayed apart; the read model's results end with the attack
    /// (SimState.AttackResults, decision #421), so they merge. The same outcomes, the same tabs and chances, fewer copies of a branch.
    /// </summary>
    private static string WithoutTheCheck(string line)
    {
        var without = Checked(line) is { Length: > 0 } check ? line.Replace(check, "", StringComparison.Ordinal) : line;
        return System.Text.RegularExpressions.Regex.Replace(without, @"-?\d+/\d+(,-?\d+/\d+)*",
            match => string.Join(",", match.Value.Split(',').Distinct().Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void TheScenariosShowEachTab()
    {
        // The recording is only a proof where the tab shows, and where it doesn't: a block gained in some, none in others, and the once-a-turn use.
        var lines = Enumerable.Range(0, Scenarios).Select(Tabs).ToList();
        Assert.Contains(lines, line => line.Contains($"proc:{PowerId.Skittish.Name} ", StringComparison.Ordinal));
        Assert.Contains(lines, line => !line.Contains($"proc:{PowerId.Skittish.Name} ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("aimed", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(" used;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(" ready;", StringComparison.Ordinal));
    }

    /// <summary>Skittish's block this turn is gained (its HasGainedBlockThisTurn), as the model in use keeps it: a read model's own data field, or the hand-written model's Data.</summary>
    private static bool Used(SimState state, int enemy)
    {
        if (SimModels.Get(PowerId.Skittish.Name) is ReadModel read)
            return read.OwnFields.Any(field => SimEngine.FieldsOf(state, enemy)[field.Key] != 0);
        return (SimEngine.PowersOf(state, enemy).DataOf(PowerId.Skittish) & 1) != 0;
    }

    private static void MarkUsed(SimState state, int enemy)
    {
        if (SimModels.Get(PowerId.Skittish.Name) is ReadModel read)
        {
            foreach (var (_, key) in read.OwnFields) SimEngine.SetField(state, enemy, key, value: 1);
            return;
        }
        var powers = SimEngine.PowersOf(state, enemy);
        SimEngine.SetPowers(state, enemy, powers.With(PowerId.Skittish, powers[PowerId.Skittish], data: 1));
    }

    /// <summary>One generated fight and play: its tabs, as text.</summary>
    private static string Tabs(int index)
    {
        var random = new Random(9700 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(5, 40), Block = random.Next(3) == 0 ? random.Next(1, 10) : 0,
                Hits = Enumerable.Range(0, random.Next(0, 3)).Select(_ => random.Next(1, 12)).ToList() };
            state.Enemies.Add(enemy);
            if (random.Next(4) != 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.Skittish, amount: random.Next(1, 7)));
            if (random.Next(5) == 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.HardenedShell, amount: random.Next(1, 6)));
            if (enemy.Powers.Has(PowerId.Skittish) && random.Next(5) == 0) MarkUsed(state, i);
        }
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 3;
        if (random.Next(3) == 0) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 2, Energy = 2 });
        var play = new SimPlay { Name = "Played", IsAttack = true, Card = new SimCardPlay(new SimCard("Played", SimCardType.Attack) { Energy = 1 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitTarget = random.Next(3) switch { 0 => SimPlay.Target.Single, 1 => SimPlay.Target.All, _ => SimPlay.Target.Random };
        play.Hits = random.Next(1, 5);
        for (var i = 0; i < enemies; i++) play.HitDamage[i] = random.Next(1, 20);
        var twice = random.Next(3) == 0;
        // One simulation per aim: each enemy for a card aimed at one, else one; some played twice (the once-a-turn use).
        var aims = play.HitTarget == SimPlay.Target.Single ? Enumerable.Range(0, enemies).ToList() : new List<int> { Who.None };
        var outcomes = aims.Select(aim =>
        {
            play.TargetId = aim == Who.None ? 0 : aim;
            if (!twice) return SimEngine.Run(state, play);
            var script = SimScript.Of(play);
            script.Actions.AddRange(SimScript.Of(play).Actions);
            return SimEngine.Run(state, script);
        }).ToArray();
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var enemy in state.Enemies)
            foreach (var power in enemy.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, enemy.Id, OutcomePass: 0));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, outcomes);
        var text = new StringBuilder();
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")}"
                + $" amount {tab.Amount} {tab.AuditMin}-{tab.AuditMax}{(tab.Aimed ? " aimed" : "")}; ");
        text.Append("| checked ");
        foreach (var (source, (every, any)) in tabs.FiresBy.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            text.Append($"{source} {string.Concat(every.Select(fires => fires ? '1' : '0'))}/{string.Concat(any.Select(fires => fires ? '1' : '0'))}; ");
        text.Append("| seen ");
        foreach (var source in sources.Select(source => (source.Model, Owner: source.Owner ?? Who.You)).Distinct())
            if (SimModels.Get(source.Model) is { } model)
                text.Append($"{source.Model}@{source.Owner} {model.Seen} {(model.HarmfulFor(source.Owner) ? "crossed" : "plain")}; ");
        // What the simulations end with for each enemy: its block and HP in each branch, and Skittish's use this turn.
        text.Append("| enemies ");
        foreach (var enemy in state.Enemies)
        {
            text.Append($"{enemy.Id}");
            foreach (var outcome in outcomes)
                text.Append(' ').Append(string.Join(",", outcome.Branches.Select(branch => branch.Enemy(enemy.Id) is { } after ? $"{after.Hp}/{after.Block}" : "-")));
            if (enemy.Powers.Has(PowerId.Skittish)) text.Append(Used(state, enemy.Id) ? " used" : " ready");
            text.Append("; ");
        }
        return text.ToString();
    }
}
