using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Unsettling Lamp as a fight gives it: 300 generated fights, the Lamp on you, on a teammate, on both or on no one, unused this fight or used, sometimes
/// a teammate; one to three enemies, some with Artifact; a play or two before (your Weak, your Strike, a teammate's Weak), then the last: your Weak at
/// the target, your Vulnerable on every enemy, your Poison, your Strength down at the target (a temporary Strength down lands as the Strength it takes),
/// your Weak at the target and Frail on you, your Weak played twice, your Strike with Envenom on you (a hook's Poison, no card's), your Strength buff, a
/// teammate's Weak. Its tabs, each branch's enemies' Weak, Vulnerable, Poison and Strength and your Frail after the last play, and what a Weak 1 of yours
/// and of the teammate's at the first enemy then lands (whether the Lamp is still armed) are written out. Recorded with the hand-written model
/// (Cases/unsettling-lamp-parity.txt, SPIREQOL_RECORD_UNSETTLING_LAMP=path writes it); read from its code (decision #494), the same but where the game's
/// code does otherwise (each a fix): the Frail its card puts on you doubled too, and Envenom's Poison (a hook's, naming no card) neither doubled nor
/// using the Lamp up.
/// </summary>
public class UnsettlingLampParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "unsettling-lamp-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_UNSETTLING_LAMP") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        var (frail, envenom) = (0, 0);
        for (var scenario = 0; scenario < actual.Count; scenario++)
        {
            if (actual[scenario] == expected[scenario]) continue;
            // Read from its code (decision #494), its multiplicative pass doubles every debuff its card gives, whoever it lands on (it tests the card and the
            // power's type for its amount, not the target: BeforePowerAmountChanged alone wants an enemy), where the hand-written model wanted an enemy: the
            // Frail the card then puts on you is doubled. The rest is the recording's.
            if (actual[scenario].Contains(" then Your Weak and Frail on you: proc:", StringComparison.Ordinal)
                && actual[scenario].Replace("your frail 2", "your frail 1", StringComparison.Ordinal) == expected[scenario])
            {
                frail++;
                continue;
            }
            // Envenom's Poison names no card (PowerCmd.Apply(..., base.Owner, null): every hook's application), so it neither binds the Lamp nor is doubled,
            // where the hand-written model bound it on any debuff its owner applied during their card play: the Strike's Poison isn't doubled and shows no tab,
            // and the Lamp is left for the next debuff card. Only where Envenom is on you, a Strike of yours ran and your Lamp was unused.
            if (expected[scenario].Split(':')[0] is var setUp && setUp.Contains(" envenom", StringComparison.Ordinal) && setUp.Contains(" armed", StringComparison.Ordinal)
                && (setUp.Contains(" on you", StringComparison.Ordinal) || setUp.Contains(" on both", StringComparison.Ordinal))
                && expected[scenario].Split(':')[1].Contains("Your Strike", StringComparison.Ordinal))
            {
                envenom++;
                continue;
            }
            changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        }
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
        Assert.True(frail > 0 && envenom > 0, $"reviewed: {frail} Frail doubled, {envenom} Envenom's Poison left alone");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where the Lamp acts: its tab on your first debuff card, doubled debuffs, none once it's used, none on a
        // teammate's card, and an armed Lamp still armed after a buff.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("on you armed", StringComparison.Ordinal) && line.Contains($"proc:{RelicId.UnsettlingLamp.Name}", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you used", StringComparison.Ordinal) && line.Contains("then Your Weak:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you armed", StringComparison.Ordinal) && line.Contains("then Teammate's Weak:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you armed", StringComparison.Ordinal) && line.Contains("then Your Strike with Envenom:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you armed", StringComparison.Ordinal) && line.Contains("then Your Weak and Frail on you:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on the teammate armed", StringComparison.Ordinal) && line.Contains("then Teammate's Weak:", StringComparison.Ordinal));
    }

    private static SimPlay Card(string name, int owner, SimCardType type, int target, params SimAction[] actions)
    {
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = type == SimCardType.Attack };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.AddRange(actions);
        return play;
    }

    private static ApplyPowerAction Debuff(PowerId power, int amount, ApplyPowerAction.Where to = ApplyPowerAction.Where.Target) => new(power, amount) { To = to, Debuff = true };

    private static AttackAction Strike(int damage) => new(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move));

    /// <summary>One generated fight: its board, who has the Lamp, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8900 + index);
        var state = new SimState { TurnNumber = 2 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = 80 + i, Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true };
            if (random.Next(4) == 0) enemy.Powers = enemy.Powers.With(PowerId.Artifact, 1);
            state.Enemies.Add(enemy);
        }
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        var teammate = random.Next(3) != 0;
        if (teammate) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var holders = random.Next(teammate ? 4 : 2);
        var armed = random.Next(4) != 0;
        foreach (var player in state.PlayerIds.Where(player => player == Who.You ? holders is 1 or 3 : holders is 2 or 3))
        {
            // Unused this fight (its TriggeringCard null and not IsFinishedTriggering: the hand-written model's armed bit), or used.
            var who = state.MutablePlayer(player);
            who.Relics = who.Relics.With(RelicId.UnsettlingLamp, amount: 0, data: armed ? (int)RelicUse.Armed : 0);
            if (!armed) SimEngine.SetField(state, player, RelicId.UnsettlingLamp.Name + ".IsFinishedTriggering", 1);
        }
        if (random.Next(3) == 0) state.You.Powers = state.You.Powers.With(PowerId.Envenom, 2);
        var target = random.Next(enemies);
        SimPlay Before() => random.Next(teammate ? 3 : 2) switch
        {
            0 => Card("Your Weak", Who.You, SimCardType.Skill, target, Debuff(PowerId.Weak, 1)),
            1 => Card("Your Strike", Who.You, SimCardType.Attack, target, Strike(6)),
            _ => Card("Teammate's Weak", Who.Teammate(teammateIndex: 0), SimCardType.Skill, target, Debuff(PowerId.Weak, 1)),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammate ? 9 : 8) switch
        {
            0 => Card("Your Weak", Who.You, SimCardType.Skill, target, Debuff(PowerId.Weak, 2)),
            1 => Card("Your Vulnerable on every enemy", Who.You, SimCardType.Skill, target, Debuff(PowerId.Vulnerable, 1, ApplyPowerAction.Where.AllEnemies)),
            2 => Card("Your Poison", Who.You, SimCardType.Skill, target, Debuff(PowerId.Poison, 3)),
            3 => Card("Your Strength down", Who.You, SimCardType.Skill, target, Debuff(PowerId.Strength, -3)),
            4 => Card("Your Weak and Frail on you", Who.You, SimCardType.Skill, target, Debuff(PowerId.Weak, 1), new ApplyPowerAction(PowerId.Frail, 1) { To = ApplyPowerAction.Where.You }),
            5 => Twice(Card("Your Weak twice", Who.You, SimCardType.Skill, target, Debuff(PowerId.Weak, 1))),
            6 => Card("Your Strike with Envenom", Who.You, SimCardType.Attack, target, Strike(6)),
            7 => Card("Your Strength", Who.You, SimCardType.Power, target, new ApplyPowerAction(PowerId.Strength, 2) { To = ApplyPowerAction.Where.You }),
            _ => Card("Teammate's Weak", Who.Teammate(teammateIndex: 0), SimCardType.Skill, target, Debuff(PowerId.Weak, 2)),
        };
        var on = holders switch { 1 => "on you", 2 => "on the teammate", 3 => "on both", _ => "on no one" };
        return (state, $"{on} {(armed ? "armed" : "used")}{(teammate ? " teammate" : "")}{(state.You.Powers.Has(PowerId.Envenom) ? " envenom" : "")}", before, last);
    }

    private static SimPlay Twice(SimPlay play)
    {
        play.Plays = 2;
        play.Card = play.Card! with { PlayCount = 2 };
        return play;
    }

    /// <summary>One generated fight: the plays, the last play's tabs, each branch's powers after it, and what a Weak 1 then lands, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var player in state.PlayerIds)
            foreach (var relic in state.Player(player)!.Relics.Items) sources.Add(new TabSource(relic.Name.Name, relic.Name.Name, player, OutcomePass: 1, Shows: TabRowsFile.ShowsOf(relic.Name.Name)));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            foreach (var enemy in branch.Enemies)
                text.Append($"E{enemy.Id} weak {enemy.Powers[PowerId.Weak]} vuln {enemy.Powers[PowerId.Vulnerable]} poison {enemy.Powers[PowerId.Poison]} strength {enemy.Powers[PowerId.Strength]}, ");
            text.Append($"your frail {branch.You.Powers[PowerId.Frail]} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}");
            // What the Lamp does after the play: a Weak 1 of yours, then of the teammate's, at the first enemy (doubled while armed).
            var after = branch.Clone();
            after.Fired = after.FiredAny = after.Flashed = after.FlashedAny = NamedCounts.Empty;
            // Artifact taken off first, so the probe's Weak lands and shows the doubling.
            foreach (var enemy in after.Enemies) enemy.Powers = enemy.Powers.Without(PowerId.Artifact);
            var probes = new List<SimPlay> { Card("Your probe", Who.You, SimCardType.Skill, target: 0, Debuff(PowerId.Weak, 1)) };
            if (after.Teammates.Count > 0) probes.Add(Card("Teammate's probe", Who.Teammate(teammateIndex: 0), SimCardType.Skill, target: 0, Debuff(PowerId.Weak, 1)));
            foreach (var probe in probes)
            {
                var weak = after.Enemies[0].Powers[PowerId.Weak];
                SimEngine.RunScriptTo(after, SimScript.Of(probe), out var probed, out _);
                after = probed.Single();
                text.Append($"; {probe.Name} weak +{after.Enemies[0].Powers[PowerId.Weak] - weak}");
            }
            text.Append("; ");
        }
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
