using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Trash to Treasure as a fight gives it: 300 generated fights, Trash to Treasure (at 1 or 2) on you, on a teammate or on no one, sometimes a teammate,
/// your orb slots full or not, a play or two before (your Strike, your card that makes a Skill, a teammate's card that makes a Status while it isn't
/// theirs), then the last (your card that makes one Status or two, a Skill, your Strike, a teammate's card that makes a Status). Its tabs by the rules
/// the game shows them by (CardTabs), and each branch's orbs, the enemy and its share after the last play, and what you take as the turn ends, are
/// written out. Recorded with the hand-written model (Cases/trash-to-treasure-parity.txt, SPIREQOL_RECORD_TRASH_TO_TREASURE=path writes it): read from
/// its code (decision #480) it gives the same in every scenario.
/// </summary>
public class TrashToTreasureParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "trash-to-treasure-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_TRASH_TO_TREASURE") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Trash to Treasure acts: its tab and random orbs on your Status, none on your Skill or a teammate's Status
        // while it's yours, and a teammate's own.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("on you", StringComparison.Ordinal) && line.Contains("then Your Status", StringComparison.Ordinal)
            && line.Contains("proc:" + PowerId.TrashToTreasure.Name, StringComparison.Ordinal) && line.Contains("Plasma", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("on you", StringComparison.Ordinal) && line.Contains("then Your Skill", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("on you", StringComparison.Ordinal) && line.Contains("then Teammate's Status", StringComparison.Ordinal)
            && !line.Contains("Plasma", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("on a teammate", StringComparison.Ordinal) && line.Contains("then Teammate's Status", StringComparison.Ordinal)
            && line.Contains("Plasma", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand that makes cards of a type, or a Strike.</summary>
    private static SimPlay FromHand(string name, int owner, SimCardType? makes = null, int count = 1)
    {
        var attack = makes == null;
        var target = attack ? 0 : Who.None;
        var type = attack ? SimCardType.Attack : SimCardType.Skill;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = attack };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        if (attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else
            play.Body.Add(new CardEventAction(CardEvent.Generated, count)
            {
                Card = makes == SimCardType.Status ? new SimCard(CardId.Dazed.Name, SimCardType.Status) : new SimCard("Finesse", SimCardType.Skill),
            });
        return play;
    }

    /// <summary>One generated fight: its board, where the power is, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8400 + index);
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        state.You.OrbCapacity = random.Next(1, 4);
        var held = random.Next(0, state.You.OrbCapacity + 1);
        for (var i = 0; i < held; i++)
            state.You.Orbs.Add(random.Next(2) == 0 ? new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 } : new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 });
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2, OrbCapacity = 3 });
        var amount = random.Next(1, 3);
        var on = random.Next(5) switch
        {
            0 => "no one",
            1 when teammates > 0 => "a teammate",
            _ => "you",
        };
        if (on == "you") state.You.Powers = state.You.Powers.With(PowerId.TrashToTreasure, amount);
        if (on == "a teammate") state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.TrashToTreasure, amount);
        // Before the last: none that sets it off (PlayedBoard.After holds one board).
        SimPlay Before() => random.Next(teammates > 0 && on != "a teammate" ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You),
            1 => FromHand("Your Skill maker", Who.You, SimCardType.Skill),
            _ => FromHand("Teammate's Status maker", Who.Teammate(teammateIndex: 0), SimCardType.Status),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammates > 0 ? 5 : 4) switch
        {
            0 => FromHand("Your Status maker", Who.You, SimCardType.Status, count: amount == 1 ? random.Next(1, 3) : 1),
            1 => FromHand("Your Status maker", Who.You, SimCardType.Status),
            2 => FromHand("Your Skill maker", Who.You, SimCardType.Skill),
            3 => FromHand("Your Strike", Who.You),
            _ => FromHand("Teammate's Status maker", Who.Teammate(teammateIndex: 0), SimCardType.Status),
        };
        return (state, $"{on} at {amount}", before, last);
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's orbs, enemy and share, and what you take, as text.</summary>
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
        string Orbs(SimPlayer? player) => player == null ? "" : string.Join(",", player.Orbs.Select(orb => orb.Kind));
        foreach (var branch in played)
            text.Append($"orbs {Orbs(branch.You)}{(branch.Teammates.Count > 0 ? " / " + Orbs(branch.Teammates[0]) : "")} enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
