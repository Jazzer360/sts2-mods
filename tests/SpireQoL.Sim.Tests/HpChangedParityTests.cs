using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The two models of Hook.AfterCurrentHpChanged that change a fight, Red Skull and Necro Mastery, as a card's play shows them and the turn ends with
/// them: 300 generated fights each, simulated, read into their tabs by the rules the game shows them by (CardTabs: every tab's key, crossing, number,
/// chance, and what the play check holds the play to), with every branch's HP, Strength and what each model keeps written out. Recorded with the
/// hand-written models (Cases/red-skull-parity.txt, Cases/necro-mastery-parity.txt; SPIREQOL_RECORD_HP_CHANGED=folder writes both): read from their
/// code (decision #425) they must show and give the same; the engine telling every HP change (decision #424) gives the same with them.
/// </summary>
public class HpChangedParityTests
{
    private const int Scenarios = 300;

    private static string CasePath(string name) => Path.Combine(AppContext.BaseDirectory, "Cases", name);

    [Fact]
    public void RedSkullIsWhatTheHandWrittenModelGave()
    {
        // Its code also takes its Strength back on a heal past its threshold, which the hand-written model showed nothing of: a crossed tab (decision #432),
        // and a rule at or below the threshold the play check holds every play to. Held to the recording without them; the warning shows on exactly the
        // heals that take you past the threshold from at or below it.
        HeldTo("red-skull-parity.txt", index => WithoutTheWarning(RedSkull(index)), withoutTheCheck: true);
        Assert.All(Enumerable.Range(0, Scenarios), index => Assert.Equal(RedSkullScenario(index).HealsPast, RedSkull(index).Contains(CrossedTab, StringComparison.Ordinal)));
    }

    /// <summary>Red Skull's crossed tab, as a scenario line has it.</summary>
    private const string CrossedTab = "proc:RedSkull crossed";

    private static string WithoutTheWarning(string line) => System.Text.RegularExpressions.Regex.Replace(line, "proc:RedSkull crossed[^;]*; ", "");

    [Fact]
    public void NecroMasteryIsWhatTheHandWrittenModelGave()
    {
        // What the play check holds the play to is a read model's flash log (decision #199), its acting log for the hand-written one: Necro Mastery's code
        // calls no Flash(), so the game shows none and the check expects none where the hand-written model's acting log expected one. Every other part
        // is held as recorded.
        HeldTo("necro-mastery-parity.txt", NecroMastery, withoutTheCheck: true);
        Assert.All(Enumerable.Range(0, Scenarios).Select(NecroMastery), line => Assert.DoesNotContain('1', Checked(line)));
    }

    /// <summary>A line's "checked" part: what the play check holds each source to.</summary>
    private static string Checked(string line) => line[(line.IndexOf("| checked ", StringComparison.Ordinal) + "| checked ".Length)..line.IndexOf("| ends ", StringComparison.Ordinal)];

    private static string WithoutTheCheck(string line) => Checked(line) is { Length: > 0 } check ? line.Replace(check, "", StringComparison.Ordinal) : line;

    private static void HeldTo(string file, Func<int, string> scenarioLine, bool withoutTheCheck = false)
    {
        bool Same(string recorded, string now) => withoutTheCheck ? HpChangedParityTests.Same(WithoutTheCheck(recorded), WithoutTheCheck(now)) : HpChangedParityTests.Same(recorded, now);
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {scenarioLine(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_HP_CHANGED") is { Length: > 0 } folder)
        {
            ParityRecording.Write(Path.Combine(folder, file), actual, CasePath(file), Same);
            return;
        }
        var expected = File.ReadAllLines(CasePath(file));
        var changed = actual.Zip(expected).Where(pair => !Same(pair.Second, pair.First)).Select(pair => $"{pair.Second}\n  now: {pair.First}").ToList();
        Assert.True(expected.Length == actual.Count && changed.Count == 0, $"{file}: changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(6))}");
    }

    /// <summary>A recorded line and the line now, compared with each outcome's branches as the distinct ends they have (branches that end the same may merge or not).</summary>
    private static bool Same(string recorded, string now) => Distinct(recorded) == Distinct(now);

    private static string Distinct(string line) =>
        string.Join(" || ", line.Split(" || ").Select(part => string.Join(" | ", part.Split(" | ").Distinct().Order(StringComparer.Ordinal))));

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recordings are only a proof where each model acts, and where it doesn't.
        var skull = Enumerable.Range(0, Scenarios).Select(RedSkull).ToList();
        Assert.Contains(skull, line => line.Contains("proc:RedSkull ", StringComparison.Ordinal));
        Assert.Contains(skull, line => !line.Contains("proc:RedSkull ", StringComparison.Ordinal));
        Assert.Contains(skull, line => line.Contains("given 1", StringComparison.Ordinal) && line.Contains("given 0", StringComparison.Ordinal));
        Assert.Contains(skull, line => line.Contains(CrossedTab, StringComparison.Ordinal));
        Assert.Contains(Enumerable.Range(0, Scenarios), index => RedSkullScenario(index) is { HealsPast: false, Line: var line } && line.StartsWith("play 2", StringComparison.Ordinal));
        var mastery = Enumerable.Range(0, Scenarios).Select(NecroMastery).ToList();
        Assert.Contains(mastery, line => line.Contains($"proc:{PowerId.NecroMastery.Name} ", StringComparison.Ordinal));
        Assert.Contains(mastery, line => line.Contains("mastery 0", StringComparison.Ordinal));
        Assert.Contains(mastery, line => System.Text.RegularExpressions.Regex.IsMatch(line, @"mastery [1-9]"));
    }

    /// <summary>Red Skull's Strength is given (its StrengthApplied), as the model in use keeps it: a read model's own field, or the hand-written model's Data.</summary>
    private static bool Given(SimState state, int owner)
    {
        if (SimModels.Get(RelicId.RedSkull.Name) is ReadModel read)
            return read.OwnFields.Any(field => SimEngine.FieldsOf(state, owner)[field.Key] != 0);
        return SimEngine.RelicsOf(state, owner).DataOf(RelicId.RedSkull) != 0;
    }

    private static void MarkGiven(SimState state, int owner)
    {
        if (SimModels.Get(RelicId.RedSkull.Name) is ReadModel read)
        {
            foreach (var (_, key) in read.OwnFields) SimEngine.SetField(state, owner, key, value: 1);
            return;
        }
        var relics = SimEngine.RelicsOf(state, owner);
        SimEngine.SetRelics(state, owner, relics.With(RelicId.RedSkull, relics[RelicId.RedSkull], data: 1));
    }

    /// <summary>A player with Red Skull at 50% (its HpThreshold and StrengthPower values, its threshold HP the amount), given its Strength where at or below it.</summary>
    private static void WithRedSkull(SimState state, int owner, SimPlayer player)
    {
        var threshold = player.MaxHp / 2;
        player.Relics = player.Relics.With(RelicId.RedSkull, amount: threshold);
        state.Vars[$"{owner}:{RelicId.RedSkull.Name}:HpThreshold"] = 50;
        state.Vars[$"{owner}:{RelicId.RedSkull.Name}:StrengthPower"] = 3;
        if (player.Hp > threshold) return;
        player.Powers = player.Powers.With(PowerId.Strength, amount: player.Powers[PowerId.Strength] + 3);
        MarkGiven(state, owner);
    }

    /// <summary>One generated fight with Red Skull and a play: its tabs and every branch's end, as text.</summary>
    private static string RedSkull(int index) => RedSkullScenario(index).Line;

    /// <summary>
    /// One generated fight with Red Skull and a play, as text, and whether its play heals you past the threshold from at or below it (a Bandage; the
    /// threshold half your max HP, which is even).
    /// </summary>
    private static (string Line, bool HealsPast) RedSkullScenario(int index)
    {
        var random = new Random(6100 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(15, 60), Hits = Enumerable.Range(0, random.Next(0, 3)).Select(_ => random.Next(1, 12)).ToList() };
            enemy.Intent = enemy.Hits.Select(hit => new IntentHit(Base: hit)).ToList();
            enemy.IntendsToAttack = enemy.Hits.Count > 0;
            state.Enemies.Add(enemy);
            if (random.Next(3) == 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.Thorns, amount: random.Next(1, 5)));
        }
        state.You.MaxHp = 60 + 10 * random.Next(0, 3);
        state.You.Hp = Math.Max(1, state.You.MaxHp / 2 + random.Next(-8, 13));
        state.You.Energy = 3;
        state.You.HandCount = 3;
        state.You.Block = random.Next(3) == 0 ? random.Next(1, 9) : 0;
        if (random.Next(5) == 0) state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: random.Next(1, 3));
        WithRedSkull(state, Who.You, state.You);
        if (random.Next(3) == 0)
        {
            var teammate = new SimPlayer { MaxHp = 60, HandCount = 2, Energy = 2 };
            teammate.Hp = random.Next(20, 45);
            state.Teammates.Add(teammate);
            if (random.Next(2) == 0) WithRedSkull(state, Who.Teammate(teammateIndex: 0), teammate);
        }
        var kind = random.Next(5);
        var target = random.Next(enemies);
        var damage = random.Next(3, 11);
        var lost = random.Next(1, 11);
        var heal = random.Next(1, 13);
        SimScript? play = kind switch
        {
            0 => Play(Card("Strike"), target, plays: 1, Attack(baseDamage: damage, hits: random.Next(1, 3))),
            1 => Play(Card("Hemokinesis"), target, plays: 1, new LoseHpAction(Amount: lost), Attack(baseDamage: damage)),
            2 => Play(Card("Bandage", SimCardType.Skill), target: Who.None, plays: 1, new HealAction(Amount: heal)),
            3 => Play(Card("Offering", SimCardType.Skill), target: Who.None, plays: 1, new LoseHpAction(Amount: lost)),
            _ => null,
        };
        var healsPast = kind == 2 && state.You.Hp <= state.You.MaxHp / 2 && Math.Min(state.You.MaxHp, state.You.Hp + heal) > state.You.MaxHp / 2;
        var outcomes = new[] { play == null ? SimEngine.Run(state) : SimEngine.Run(state, play) };
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource> { new(RelicId.RedSkull.Name, RelicId.RedSkull.Name, Owner: null, OutcomePass: 1) };
        if (state.Teammates.Count > 0 && state.Teammates[0].Relics.Has(RelicId.RedSkull))
            sources.Add(new TabSource(RelicId.RedSkull.Name, RelicId.RedSkull.Name, Who.Teammate(teammateIndex: 0), OutcomePass: 1));
        var text = new StringBuilder();
        text.Append($"play {kind}; ");
        AppendTabs(text, state, baseline, outcomes, sources, indirect: index % 2 == 0);
        text.Append("| ends ");
        text.Append(string.Join(" | ", outcomes[0].Branches.Select(branch =>
        {
            var end = new StringBuilder();
            foreach (var enemy in state.Enemies) end.Append(branch.Enemy(enemy.Id) is { } after ? $"e{enemy.Id} {after.Hp}; " : $"e{enemy.Id} -; ");
            end.Append($"you {branch.You.Hp} str {branch.You.Powers[PowerId.Strength]} given {(Given(branch, Who.You) ? 1 : 0)}; ");
            foreach (var teammate in branch.Teammates)
                end.Append($"mate {teammate.Hp} str {teammate.Powers[PowerId.Strength]} given {(Given(branch, Who.Teammate(teammateIndex: 0)) ? 1 : 0)}; ");
            if (branch.Unmodelled != null) end.Append(" ?" + branch.Unmodelled);
            return end.ToString();
        })));
        return (text.ToString(), healsPast);
    }

    /// <summary>One generated fight with Necro Mastery and an Osty and a play: its tabs and every branch's end, as text.</summary>
    private static string NecroMastery(int index)
    {
        var random = new Random(6500 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(5, 40), Block = random.Next(3) == 0 ? random.Next(1, 10) : 0,
                Hits = Enumerable.Range(0, random.Next(0, 3)).Select(_ => random.Next(1, 12)).ToList() };
            enemy.Intent = enemy.Hits.Select(hit => new IntentHit(Base: hit)).ToList();
            enemy.IntendsToAttack = enemy.Hits.Count > 0;
            state.Enemies.Add(enemy);
            if (random.Next(3) == 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.Thorns, amount: random.Next(1, 6)));
        }
        state.You.Hp = random.Next(20, 60);
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 3;
        state.You.Block = random.Next(3) == 0 ? random.Next(1, 12) : 0;
        state.You.WithOsty(hp: random.Next(0, 16));
        if (random.Next(5) != 0) state.You.Powers = state.You.Powers.With(PowerId.NecroMastery, amount: random.Next(1, 4));
        if (random.Next(3) == 0)
        {
            var teammate = new SimPlayer { Hp = random.Next(10, 40), MaxHp = 60, HandCount = 2, Energy = 2, Block = random.Next(0, 8) };
            teammate.WithOsty(hp: random.Next(0, 12));
            if (random.Next(2) == 0) teammate.Powers = teammate.Powers.With(PowerId.NecroMastery, amount: random.Next(1, 3));
            state.Teammates.Add(teammate);
        }
        var kind = random.Next(4);
        var target = random.Next(enemies);
        var damage = random.Next(1, 12);
        SimScript? play = kind switch
        {
            0 => Play(Card("Sacrifice", SimCardType.Skill), target: Who.None, plays: 1, new KillOstyAction()),
            1 => Play(Card("Poke"), target, plays: 1, new AttackAction(Hits: random.Next(1, 3), SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move) { Fixed = true }) { ByOsty = true }),
            2 => Play(Card("Strike"), target, plays: 1, Attack(baseDamage: damage)),
            _ => null,
        };
        var outcomes = new[] { play == null ? SimEngine.Run(state) : SimEngine.Run(state, play) };
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource> { new(PowerId.NecroMastery.Name, PowerId.NecroMastery.Name, Owner: null, OutcomePass: 2) };
        if (state.Teammates.Count > 0) sources.Add(new TabSource(PowerId.NecroMastery.Name, PowerId.NecroMastery.Name, Who.Teammate(teammateIndex: 0), OutcomePass: 2));
        var text = new StringBuilder();
        text.Append($"play {kind}; ");
        AppendTabs(text, state, baseline, outcomes, sources, indirect: index % 2 == 0);
        text.Append("| ends ");
        text.Append(string.Join(" | ", outcomes[0].Branches.Select(branch =>
        {
            var end = new StringBuilder();
            foreach (var enemy in state.Enemies) end.Append(branch.Enemy(enemy.Id) is { } after ? $"e{enemy.Id} {after.Hp}/{after.Block}; " : $"e{enemy.Id} -; ");
            end.Append($"you {branch.You.Hp}/{branch.You.Block} osty {branch.You.OstyHp}; ");
            foreach (var teammate in branch.Teammates) end.Append($"mate {teammate.Hp}/{teammate.Block} osty {teammate.OstyHp}; ");
            end.Append($"mastery {branch.FiredAny.DataOf(PowerId.NecroMastery.Name)} {branch.FiredAny.DataOf(SimKeys.Owned(PowerId.NecroMastery.Name, Who.Teammate(teammateIndex: 0)))}");
            if (branch.Unmodelled != null) end.Append(" ?" + branch.Unmodelled);
            return end.ToString();
        })));
        return text.ToString();
    }

    /// <summary>The play's tabs as CardTabs makes them, then what the play check holds each source to.</summary>
    private static void AppendTabs(StringBuilder text, SimState state, SimOutcome baseline, SimOutcome[] outcomes, List<TabSource> sources, bool indirect)
    {
        var tabs = new CardTabs { Indirect = indirect, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, outcomes);
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")}"
                + $" amount {tab.Amount} {tab.AuditMin}-{tab.AuditMax}{(tab.Aimed ? " aimed" : "")}; ");
        text.Append("| checked ");
        foreach (var (source, (every, any)) in tabs.FiresBy.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            text.Append($"{source} {string.Concat(every.Select(fires => fires ? '1' : '0'))}/{string.Concat(any.Select(fires => fires ? '1' : '0'))}; ");
    }
}
