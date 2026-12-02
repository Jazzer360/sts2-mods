using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Tag Team as a fight gives it: 300 generated fights, one or two enemies with Tag Team copies applied by you or your teammates (one to three of
/// them, an amount of one or two each), a few cards played in turn (an Attack at the enemy with Tag Team or at the other, at every enemy, at a random
/// one, played twice already; a Skill at the enemy; a teammate's Attack; a Tag Team card of yours or a teammate's applying a new copy), the last read
/// into its tabs by the rules the game shows them by (CardTabs), each branch's enemies and every copy's applier and amount written out. Recorded with
/// the hand-written model (Cases/tag-team-parity.txt, SPIREQOL_RECORD_TAG_TEAM=path writes it): read from its code (decision #461) it gives the
/// same in every scenario.
/// </summary>
public class TagTeamParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "tag-team-parity.txt");

    /// <summary>A copy's field as a read model keeps it ("Name@id": its amount, its applier as Data).</summary>
    private static string CopyKey(int copy) => PowerId.TagTeam.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_TAG_TEAM") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Tag Team acts: a play played again for it, its copy going, an applier's own copy staying, a new copy.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("then Your Attack at E0:", StringComparison.Ordinal) && line.Contains("e0 hit 2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("e0 hit 3", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Attack at E0:", StringComparison.Ordinal) && line.Contains("e0 hit 1 tt p-1:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Tag Team card", StringComparison.Ordinal));
    }

    /// <summary>The copies on an enemy, each its applier and amount: given to either model (the hand-written one keeps them in its Data).</summary>
    private static void GiveTagTeam(SimState state, int enemy, IReadOnlyList<(int Applier, int Amount)> copies)
    {
        if (copies.Count == 0) return;
        var data = 0;
        foreach (var (applier, amount) in copies) data |= HandWritten.TagTeamPower.DataFor(applier, amount);
        SimEngine.SetPowers(state, enemy, SimEngine.PowersOf(state, enemy).With(PowerId.TagTeam, copies.Sum(copy => copy.Amount), data));
        var fields = SimEngine.FieldsOf(state, enemy);
        for (var i = 0; i < copies.Count; i++) fields = fields.With(CopyKey(i + 1), copies[i].Amount, DataCreature.Of(copies[i].Applier));
        SimEngine.SetFields(state, enemy, fields);
    }

    /// <summary>Each applier's Tag Team on an enemy, in a branch: from its copies (the read model) or its Data's slots (the hand-written one).</summary>
    private static string CopiesOn(SimState branch, int enemy, IReadOnlyList<int> players)
    {
        if (!SimEngine.PowersOf(branch, enemy).Has(PowerId.TagTeam)) return "none";
        var amounts = new SortedDictionary<int, int>();
        if (SimModels.Get(PowerId.TagTeam.Name) is ReadModel)
        {
            var fields = SimEngine.FieldsOf(branch, enemy);
            foreach (var entry in fields.Items)
                if (entry.Name.StartsWith(PowerId.TagTeam.Name + "@", StringComparison.Ordinal) && entry.Name.IndexOf('.') < 0)
                {
                    var applier = DataCreature.In(entry.Data);
                    amounts[applier] = amounts.GetValueOrDefault(applier) + entry.Amount;
                }
        }
        else
        {
            var data = SimEngine.PowersOf(branch, enemy).DataOf(PowerId.TagTeam);
            foreach (var player in players)
                if ((data & HandWritten.TagTeamPower.DataFor(player, amount: 15)) is var bits and > 0)
                    amounts[player] = bits / HandWritten.TagTeamPower.DataFor(player, amount: 1);
        }
        return string.Join(" ", amounts.Where(pair => pair.Value > 0).Select(pair => $"p{pair.Key}:{pair.Value}"));
    }

    /// <summary>A card played from its owner's hand at <paramref name="target"/>.</summary>
    private static SimPlay FromHand(string name, SimCardType type, SimPlay.Target targets, int target, int owner, int plays = 1, params SimAction[] body)
    {
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = -1, Plays = plays };
        play.Card = new SimCardPlay(new SimCard(name, type) { Targets = targets }, owner, Target: target, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        play.Body.AddRange(body);
        return play;
    }

    private static SimAction Hit(SimPlay.Target targets) => new AttackAction(Hits: 1, targets, new DamageSpec(Base: 3, SimProps.Move));

    /// <summary>One generated fight: its board, the plays before the last, and the last (only the last may hit at random).</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9700 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 300, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        var teammates = random.Next(1, 3);
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var players = state.PlayerIds;
        for (var enemy = 0; enemy < enemies; enemy++)
        {
            if (enemy > 0 && random.Next(2) == 0) continue;
            var copies = players.Where(_ => random.Next(3) != 0).Select(player => (player, random.Next(1, 3))).OrderBy(_ => random.Next()).ToList();
            GiveTagTeam(state, enemy, copies);
        }
        var other = enemies > 1 ? 1 : 0;
        SimPlay Pick(bool last)
        {
            var teammate = Who.Teammate(teammateIndex: random.Next(teammates));
            var pick = random.Next(last ? 10 : 9);
            return pick switch
            {
                0 or 1 => FromHand("Your Attack at E0", SimCardType.Attack, SimPlay.Target.Single, target: 0, Who.You, plays: 1, Hit(SimPlay.Target.Single)),
                2 => FromHand($"Your Attack at E{other}", SimCardType.Attack, SimPlay.Target.Single, target: other, Who.You, plays: 1, Hit(SimPlay.Target.Single)),
                3 => FromHand("Your Attack at every enemy", SimCardType.Attack, SimPlay.Target.All, target: Who.None, Who.You, plays: 1, Hit(SimPlay.Target.All)),
                4 => FromHand("Your Attack played twice", SimCardType.Attack, SimPlay.Target.Single, target: 0, Who.You, plays: 2, Hit(SimPlay.Target.Single)),
                5 => FromHand("Your Skill at E0", SimCardType.Skill, SimPlay.Target.Single, target: 0, Who.You),
                6 => FromHand("Teammate's Attack at E0", SimCardType.Attack, SimPlay.Target.Single, target: 0, teammate, plays: 1, Hit(SimPlay.Target.Single)),
                7 => FromHand("Your Tag Team card", SimCardType.Attack, SimPlay.Target.Single, target: 0, Who.You, plays: 1,
                    Hit(SimPlay.Target.Single), new ApplyPowerAction(PowerId.TagTeam, Amount: random.Next(1, 3)) { Debuff = true }),
                8 => FromHand("Teammate's Tag Team card", SimCardType.Attack, SimPlay.Target.Single, target: 0, teammate, plays: 1,
                    Hit(SimPlay.Target.Single), new ApplyPowerAction(PowerId.TagTeam, Amount: 1) { Debuff = true }),
                _ => FromHand("Your Attack at a random enemy", SimCardType.Attack, SimPlay.Target.Random, target: Who.None, Who.You, plays: 1, Hit(SimPlay.Target.Random)),
            };
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick(last: false)).ToList();
        return (state, before, Pick(last: true));
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's enemies and Tag Team copies, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var enemy in state.Enemies)
            foreach (var power in enemy.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, enemy.Id, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        // Each hit deals 3: the hits an enemy took are the times the play hit it.
        foreach (var branch in played)
            foreach (var enemy in state.Enemies)
                text.Append($"e{enemy.Id} hit {(enemy.Hp - branch.Enemy(enemy.Id)!.Hp) / 3} tt {CopiesOn(branch, enemy.Id, state.PlayerIds)}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
