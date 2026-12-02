using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Smoggy as a fight gives it: 300 generated fights, Smoggy (the Living Fog's) on you, on a teammate or on no one, sometimes a teammate, a play or two
/// before (your Skill, your Attack, a Skill played twice, a teammate's Skill), then the last. Its tabs by the rules the game shows them by (CardTabs),
/// and each branch's block and enemies after the last play, and what you take as the turn ends, are written out. No card plays itself here: what Smog
/// keeps from playing is held by its own tests (SimSmogTests). Recorded with the hand-written model (Cases/smoggy-parity.txt, SPIREQOL_RECORD_SMOGGY=path
/// writes it): read from its code it gives the same in every scenario.
/// </summary>
public class SmoggyParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "smoggy-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_SMOGGY") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Smoggy acts: its crossed tab on your Skill, none on your Attack, none on a teammate's Skill while it's yours.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("then Your Skill", StringComparison.Ordinal) && line.Contains("proc:" + PowerId.Smoggy.Name + " crossed", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Attack", StringComparison.Ordinal) && line.Contains("on you", StringComparison.Ordinal) && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Teammate's Skill", StringComparison.Ordinal) && line.Contains("on you", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand.</summary>
    private static SimPlay FromHand(string name, SimCardType type, int owner, int plays = 1)
    {
        var target = type == SimCardType.Attack ? 0 : Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, Plays = plays, IsAttack = type == SimCardType.Attack };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        if (type == SimCardType.Attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8200 + index);
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "Living Fog", Hp = 80, Hits = new List<int> { 6 }, Intent = new() { new(Base: 6) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var on = random.Next(5) switch
        {
            0 => "no one",
            1 when teammates > 0 => "a teammate",
            _ => "you",
        };
        if (on == "you") state.You.Powers = state.You.Powers.With(PowerId.Smoggy, amount: 1);
        if (on == "a teammate") state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Smoggy, amount: 1);
        SimPlay Pick() => random.Next(teammates > 0 ? 5 : 4) switch
        {
            0 or 1 => FromHand("Your Skill", SimCardType.Skill, Who.You),
            2 => FromHand("Your Attack", SimCardType.Attack, Who.You),
            3 => FromHand("Your Skill played twice", SimCardType.Skill, Who.You, plays: 2),
            _ => FromHand("Teammate's Skill", SimCardType.Skill, Who.Teammate(teammateIndex: 0)),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, on, before, Pick());
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's block and enemies, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"on {on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var power in state.You.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, Who.You, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
            text.Append($"block {branch.You.Block} enemy {branch.Enemies[0].Hp} hand {branch.You.HandCount}; ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
