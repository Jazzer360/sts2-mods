using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Surprise as a fight gives it: 300 generated fights, a Gremlin Merc with Surprise (its death adds a Sneaky Gremlin and a Fat Gremlin carrying the
/// Heist its Thievery gives, each HP a branch), sometimes another enemy, you with or without Thorns; a play that may kill it (one hit, two, every
/// enemy) or none, then the enemies' turn: the play's tabs (CardTabs) and each branch's enemies and your HP written out. Recorded with the
/// hand-written model (Cases/surprise-parity.txt, SPIREQOL_RECORD_SURPRISE=path writes it): read from its code (decision #458) it gives the same in
/// every scenario.
/// </summary>
public class SurpriseParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "surprise-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_SURPRISE") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
            if (actual[scenario] != expected[scenario]) changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Surprise acts: its gremlins joining (by a play, by your Thorns in the enemies' turn), its tab, a play that
        // doesn't kill it.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("Fat Gremlin", StringComparison.Ordinal) && line.StartsWith("play", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Fat Gremlin", StringComparison.Ordinal) && line.StartsWith("no play", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains($"proc:{PowerId.Surprise.Name} crossed", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("play", StringComparison.Ordinal) && !line.Contains("Fat Gremlin", StringComparison.Ordinal));
    }

    /// <summary>The code offsets of Surprise's two CreatureCmd.Add (the Sneaky Gremlin's, then the Fat Gremlin's), as the adapter reads each spawn's; none where it isn't read.</summary>
    private static int?[] AddsAt()
    {
        var adds = SimModels.Get(PowerId.Surprise.Name) is ReadModel read ? read.Spec.Steps().OfType<SpawnStep>().Select(spawn => (int?)spawn.At).Distinct().ToList() : new List<int?>();
        return adds.Count == 2 ? adds.ToArray() : new int?[] { null, null };
    }

    /// <summary>One generated fight: its board, and the play (null: none).</summary>
    private static (SimState State, SimPlay? Play) Scenario(int index)
    {
        var random = new Random(7458 + index);
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = random.Next(3) == 0 ? 6 : 50;
        state.You.MaxHp = 70;
        if (random.Next(2) == 0) state.You.Thorns = random.Next(2, 9);
        var addsAt = AddsAt();
        var heist = random.Next(3) == 0 ? 0 : random.Next(5, 40);
        var merc = new SimEnemy
        {
            Id = 0, Name = "Gremlin Merc", Monster = "GremlinMerc", Hp = random.Next(1, 14), Hits = new List<int> { random.Next(3, 9) }, IntendsToAttack = true,
            Powers = PowerSet.Empty.With(PowerId.Surprise, amount: 1),
            Spawns = new List<SimSpawn>
            {
                new("Sneaky Gremlin", new[] { 10, 11, 12 }) { Source = PowerId.Surprise, Monster = "SneakyGremlin", UniqueFromEarlier = true, At = addsAt[0] },
                new("Fat Gremlin", new[] { 13, 14 })
                {
                    Source = PowerId.Surprise, Monster = "FatGremlin", At = addsAt[1], Powers = heist > 0 ? PowerSet.Empty.With(PowerId.Heist, heist) : PowerSet.Empty,
                },
            },
        };
        state.Enemies.Add(merc);
        if (random.Next(2) == 0) state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = random.Next(5, 30), Hits = new List<int> { random.Next(2, 7) }, IntendsToAttack = true });
        SimPlay Attack(string name, int hits, SimPlay.Target mode)
        {
            var play = new SimPlay { Name = name, IsAttack = true, HitTarget = mode, TargetId = 0, Hits = hits,
                Card = new SimCardPlay(new SimCard(name, SimCardType.Attack) { Energy = 1 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
            var damage = random.Next(3, 12);
            foreach (var enemy in state.Enemies) play.HitDamage[enemy.Id] = damage;
            return play;
        }
        var pick = random.Next(5);
        return (state, pick switch
        {
            0 => null,
            1 or 2 => Attack("Strike", hits: 1, SimPlay.Target.Single),
            3 => Attack("Twin Strike", hits: 2, SimPlay.Target.Single),
            _ => Attack("Cleave", hits: 1, SimPlay.Target.All),
        });
    }

    /// <summary>One generated fight: the play's tabs, and each branch's enemies and your HP after the enemies' turn, as text.</summary>
    private static string Outcome(int index)
    {
        var (state, play) = Scenario(index);
        var text = new StringBuilder(play == null ? "no play: " : $"play {play.Name}: ");
        var outcome = play == null ? SimEngine.Run(state) : SimEngine.Run(state, play);
        if (play != null)
        {
            var baseline = SimEngine.Run(state);
            var sources = new List<TabSource> { new(PowerId.Surprise.Name, PowerId.Surprise.Name, Owner: 0, OutcomePass: 2) };
            var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
            tabs.Add(sources, state, baseline, new[] { outcome });
            foreach (var tab in tabs.Tabs.Values)
                text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")} amount {tab.Amount}; ");
        }
        text.Append("| ");
        foreach (var branch in outcome.Branches)
        {
            text.Append($"w {branch.Weight:0.####} you {branch.You.Hp} taken {branch.You.Taken}{(branch.You.Died ? " dead" : "")} then ");
            foreach (var enemy in branch.Enemies)
                text.Append($"e{enemy.Id} {enemy.Name} {enemy.Hp}{(enemy.Alive ? "" : " dead")} heist {enemy.Powers[PowerId.Heist]}; ");
            if (branch.Unmodelled is { } why) text.Append(" ?" + why);
            text.Append("|| ");
        }
        return text.ToString();
    }
}
