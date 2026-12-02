using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Feral as a fight gives it: 300 generated fights, you (and sometimes a teammate) with Feral at one or two stacks and some of its charges used this
/// turn, or none yet; a few cards played in turn (a 0-energy Attack, once or twice, a replay's copy or not; an Attack that costs; a 0-energy Skill; the
/// Feral card, a new Feral counting the 0-energy Attacks started this turn from the fight's log; a teammate's 0-energy Attack), the last read into its
/// tabs by the rules the game shows them by (CardTabs), each branch's hand, Feral's amount and charges used written out. Recorded with the hand-written
/// model (Cases/feral-parity.txt, SPIREQOL_RECORD_FERAL=path writes it): read from its code (decision #455) it gives the same in every scenario.
/// </summary>
public class FeralParityTests
{
    private const int Scenarios = 300;

    /// <summary>The charges Feral used this turn, its own data's count (FeralPower's zeroCostAttacksPlayed), as its read model keeps it.</summary>
    private static readonly string UsedKey = PowerId.Feral.Name + ".Data.zeroCostAttacksPlayed";

    /// <summary>FeralPower.AfterApplied's question: 0-energy Attacks its owner started this turn.</summary>
    private static readonly HistoryQuery FreeAttacksStarted =
        new(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.ZeroEnergy, CardType = SimCardType.Attack };

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "feral-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_FERAL") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Feral acts: its tag on a play it sends back, a charge used up, a new Feral counting the log's Attacks.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains($"proc:{PowerId.Feral.Name} plain", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("feral 1 used 1", StringComparison.Ordinal) && line.Contains("Feral card", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("used 2", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand.</summary>
    private static SimPlay FromHand(string name, SimCardType type, int energy, int owner, int plays = 1, bool dupe = false, params SimAction[] body)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 1, HandDelta = -1, Plays = plays };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = energy, Dupe = dupe }, owner, Target: 0, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        play.Body.AddRange(body);
        return play;
    }

    private static SimAction Hit() => new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 3, SimProps.Move));

    /// <summary>Feral on a player at an amount, with some of its charges used this turn: as either model keeps them (the hand-written one in its Data).</summary>
    private static void GiveFeral(SimState state, int player, int amount, int used)
    {
        SimEngine.SetPowers(state, player, SimEngine.PowersOf(state, player).With(PowerId.Feral, amount, used));
        SimEngine.SetField(state, player, UsedKey, used);
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9300 + index);
        var state = new SimState { TurnNumber = 1, History = new[] { FreeAttacksStarted } };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 300, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = random.Next(3, 7);
        if (random.Next(3) == 0) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        foreach (var player in state.PlayerIds)
            if (random.Next(4) != 0)
            {
                var amount = random.Next(1, 3);
                GiveFeral(state, player, amount, used: random.Next(0, amount + 1));
            }
        SimPlay Pick()
        {
            var teammate = state.Teammates.Count > 0 ? Who.Teammate(teammateIndex: 0) : Who.You;
            return random.Next(7) switch
            {
                0 or 1 => FromHand("Free Attack", SimCardType.Attack, energy: 0, Who.You, plays: random.Next(4) == 0 ? 2 : 1, dupe: false, Hit()),
                2 => FromHand("Free Attack copy", SimCardType.Attack, energy: 0, Who.You, plays: 1, dupe: true, Hit()),
                3 => FromHand("Attack", SimCardType.Attack, energy: 1, Who.You, plays: 1, dupe: false, Hit()),
                4 => FromHand("Free Skill", SimCardType.Skill, energy: 0, Who.You),
                5 => FromHand("Feral card", SimCardType.Power, energy: 2, Who.You, plays: 1, dupe: false, new ApplyPowerAction(PowerId.Feral, Amount: 1) { To = ApplyPowerAction.Where.You }),
                _ => FromHand("Teammate's Free Attack", SimCardType.Attack, energy: 0, teammate, plays: 1, dupe: false, Hit()),
            };
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's hand, Feral and its charges used, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = start;
        if (before.Count > 0)
        {
            var script = new SimScript { Name = "before" };
            foreach (var play in before) script.Actions.AddRange(SimScript.Of(play).Actions);
            SimEngine.RunScriptTo(start, script, out var after, out _);
            state = Assert.Single(after);
        }
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var player in state.PlayerIds)
            foreach (var power in state.Player(player)!.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, player, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
            foreach (var player in state.PlayerIds)
            {
                var feral = SimEngine.PowerOn(branch, player, PowerId.Feral);
                var used = Math.Max(SimEngine.PowersOf(branch, player).DataOf(PowerId.Feral), SimEngine.FieldsOf(branch, player)[UsedKey]);
                text.Append($"p{player} hand {branch.Player(player)!.HandCount} feral {feral} used {(feral > 0 ? used : 0)}; ");
            }
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
