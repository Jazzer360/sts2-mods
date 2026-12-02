using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The Fool's Impaled as a fight gives it: 300 generated fights, one or two enemies at HP a hit can take or not, your arrows and sometimes a
/// teammate's in them (each one's hit counter), Twine on you or on a teammate (its block for each arrow that comes back to its owner), your arrows to
/// shoot, a play or two before (your shot, your Strike, your Twin Strike, your Cleave, your Recall, your Defend while the target is Impaled, a
/// teammate's Strike), then the last: its tabs, each branch's arrows, block and enemies after it, and what you take. A teammate's powered hits count
/// their own Impaled down in the game, which the hand-written models didn't follow: the scenarios keep them under their counter (one Strike of theirs at
/// most, their counter at 3). Recorded with the hand-written models (Cases/impaled-parity.txt, SPIREQOL_RECORD_IMPALED=path writes it): read from its
/// code it gives the same in every scenario.
/// </summary>
public class ImpaledParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "impaled-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelsGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_IMPALED") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Impaled acts: an arrow that comes back to you (Twine's tab), to a teammate (their block), and an enemy left
        // Impaled after the last play and one not.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("proc:" + RelicId.Twine.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("mate block 2", StringComparison.Ordinal) || line.Contains("mate block 4", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("impaled", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Recall", StringComparison.Ordinal) && line.Contains("you arrows 2", StringComparison.Ordinal));
    }

    private static SimCardPlay CardOf(string name, SimCardType type, int owner, int target, params SimCardTag[] tags) =>
        new(new SimCard(name, type) { Tags = tags.ToHashSet(), Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    /// <summary>A card of yours from your hand at an enemy (or at no one), with its body.</summary>
    private static SimPlay Yours(string name, SimCardType type, int target, SimAction[] body, params SimCardTag[] tags)
    {
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = type == SimCardType.Attack, Card = CardOf(name, type, Who.You, target, tags) };
        play.Body.AddRange(body);
        return play;
    }

    private static AttackAction Hits(int hits, SimPlay.Target mode = SimPlay.Target.Single, SimProps props = SimProps.Move) => new(hits, mode, new DamageSpec(Base: 4, props));

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8300 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = new[] { 4, 9, 30 }[random.Next(3)], Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        state.You.Arrows = random.Next(0, 3);
        void Twine(int player)
        {
            state.Vars[$"{player}:{RelicId.Twine.Name}:Block"] = 2;
            state.Vars[$"{player}:{RelicId.Twine.Name}:Block.Props"] = (int)SimProps.Unpowered;
            var simPlayer = state.MutablePlayer(player);
            simPlayer.Relics = simPlayer.Relics.With(RelicId.Twine, amount: 0, data: (int)RelicUse.Armed);
        }
        if (random.Next(2) == 0) Twine(Who.You);
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2, Arrows = random.Next(0, 2) });
            if (random.Next(2) == 0) Twine(Who.Teammate(teammateIndex: 0));
        }
        // The arrows in each enemy as the board is read: yours at any count left on your counter, a teammate's at 3 (their hits here stay under it).
        for (var i = 0; i < enemies; i++)
        {
            if (random.Next(2) == 0) Impale(state, enemyId: i, applier: Who.You, arrows: random.Next(1, 3), hitCounter: random.Next(1, 4));
            if (teammate && random.Next(2) == 0) Impale(state, enemyId: i, applier: Who.Teammate(teammateIndex: 0), arrows: random.Next(1, 3), hitCounter: 3);
        }
        var teammateStruck = false;
        SimPlay Pick()
        {
            var target = random.Next(enemies);
            var choice = random.Next(teammate ? 8 : 7);
            if (choice == 7 && teammateStruck) choice = 1;
            switch (choice)
            {
                case 0 or 1:
                    return Yours($"Your Shot at E{target}", SimCardType.Attack, target,
                        new SimAction[] { new ShootAction(), Hits(hits: 1, props: SimProps.Move | SimProps.FromArrow) with { NeedsArrow = true }, new ImpaleAction() }, SimCardTag.Shoot);
                case 2: return Yours($"Your Strike at E{target}", SimCardType.Attack, target, new SimAction[] { Hits(hits: 1) });
                case 3: return Yours($"Your Twin Strike at E{target}", SimCardType.Attack, target, new SimAction[] { Hits(hits: 2) });
                case 4: return Yours("Your Cleave", SimCardType.Attack, Who.None, new SimAction[] { Hits(hits: 1, mode: SimPlay.Target.All) });
                case 5:
                    return Yours($"Your Recall at E{target}", SimCardType.Skill, target,
                        new SimAction[] { new WhenAction(new TargetImpaledCondition(ByOwner: true), new SimAction[] { new DislodgeAllAction() }) });
                case 6:
                    return Yours($"Your Defend while E{target} is Impaled", SimCardType.Skill, target,
                        new SimAction[] { new WhenAction(new TargetImpaledCondition(ByOwner: false), new SimAction[] { new GainBlockAction(Times: 1, Base: 5, SimProps.Move) }) });
                default:
                {
                    teammateStruck = true;
                    var owner = Who.Teammate(teammateIndex: 0);
                    var play = new SimPlay { Name = $"Teammate's Strike at E{target}", TargetId = target, HandCard = 1, HandDelta = 0, IsAttack = true, Card = CardOf("Teammate's Strike", SimCardType.Attack, owner, target) };
                    play.Body.Add(Hits(hits: 1));
                    return play;
                }
            }
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>One generated fight: the plays, the last play's tabs, each branch's arrows, block and enemies, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        void Add(SimPlayer player, int? owner)
        {
            foreach (var power in player.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, owner, OutcomePass: 2));
            foreach (var relic in player.Relics.Items) sources.Add(new TabSource(relic.Name.Name, relic.Name.Name, owner, OutcomePass: 1));
        }
        Add(state.You, owner: null);
        for (var i = 0; i < state.Teammates.Count; i++) Add(state.Teammates[i], Who.Teammate(i));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append($"you arrows {branch.You.Arrows} block {branch.You.Block}");
            if (branch.Teammates.Count > 0) text.Append($" mate arrows {branch.Teammates[0].Arrows} mate block {branch.Teammates[0].Block}");
            foreach (var enemy in branch.Enemies) text.Append($" E{enemy.Id} {enemy.Hp}{(SimEngine.IsImpaled(branch, enemy.Id) ? " impaled" : "")}");
            text.Append("; ");
        }
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
