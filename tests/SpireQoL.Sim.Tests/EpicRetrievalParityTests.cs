using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Epic Retrieval's energy as a fight gives it: 300 generated fights, one or two enemies at HP its hit can take or not, your arrows and sometimes a
/// teammate's in them (each one's hit counter), Twine on you or not, an Epic Retrieval or two in your piles (upgraded or not) and sometimes one in a
/// teammate's, a play or two before (your Epic Retrieval, your Strike, your shot, your Recall, a teammate's Epic Retrieval or Strike), then the last: each
/// branch's energy, arrows and block, yours and the teammate's, and the enemies. Recorded with the engine's own rule (Cases/epic-retrieval-parity.txt,
/// SPIREQOL_RECORD_EPIC_RETRIEVAL=path writes it); its AfterArrowDislodged read from its code as a card listener (decision #529) gives the same.
/// </summary>
public class EpicRetrievalParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "epic-retrieval-parity.txt");

    [Fact]
    public void TheFightIsWhatTheEnginesRuleGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_EPIC_RETRIEVAL") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = Enumerable.Range(0, Scenarios).Where(scenario => actual[scenario] != expected[scenario])
            .Select(scenario => $"{expected[scenario]}\n  now: {actual[scenario]}").ToList();
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {Scenarios} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Epic Retrieval acts: its hit knocks an arrow of yours loose (its energy), its kill knocks loose every arrow of
        // yours in that enemy, an upgraded one's energy, a teammate's for their own arrows, and one that knocks none loose.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("then Your Epic Retrieval at", StringComparison.Ordinal) && line.Contains("you energy 6 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Epic Retrieval at", StringComparison.Ordinal) && line.Contains("you energy 9 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Epic Retrieval+ at", StringComparison.Ordinal) && line.Contains("you energy 7 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Teammate's Epic Retrieval at", StringComparison.Ordinal) && line.Contains("mate energy 4 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your Epic Retrieval at", StringComparison.Ordinal) && line.Contains("you energy 3 ", StringComparison.Ordinal));
    }

    /// <summary>An Epic Retrieval as the adapter reads its play: its card (its own Energy among its values), its owner, at its target.</summary>
    private static SimCardPlay EpicRetrieval(int owner, int target, bool upgraded) =>
        new(new SimCard(CardId.EpicRetrieval.Name, SimCardType.Attack) { Energy = 2, Upgraded = upgraded, Targets = SimPlay.Target.Single, Vars = new Dictionary<string, decimal> { ["Damage"] = upgraded ? 20 : 15, ["Energy"] = upgraded ? 4 : 3 } },
            owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static SimCardPlay CardOf(string name, SimCardType type, int owner, int target, params SimCardTag[] tags) =>
        new(new SimCard(name, type) { Tags = tags.ToHashSet(), Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static AttackAction Hits(int baseDamage, SimProps props = SimProps.Move) => new(1, SimPlay.Target.Single, new DamageSpec(Base: baseDamage, props));

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9800 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = new[] { 4, 9, 18, 40 }[random.Next(4)], Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        state.You.Arrows = random.Next(0, 3);
        state.You.Cards = state.You.Cards.With(CardId.EpicRetrieval, amount: 1 + random.Next(2));
        if (random.Next(3) == 0)
        {
            state.Vars[$"{Who.You}:{RelicId.Twine.Name}:Block"] = 2;
            state.Vars[$"{Who.You}:{RelicId.Twine.Name}:Block.Props"] = (int)SimProps.Unpowered;
            state.You.Relics = state.You.Relics.With(RelicId.Twine, amount: 0, data: (int)RelicUse.Armed);
        }
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 1, Arrows = random.Next(0, 2) };
            // An Epic Retrieval they play is in their piles as it plays (the play pile: PlayerCombatState.AllPiles), so they hold one or two.
            mate.Cards = mate.Cards.With(CardId.EpicRetrieval, amount: 1 + random.Next(2));
            state.Teammates.Add(mate);
        }
        for (var i = 0; i < enemies; i++)
        {
            if (random.Next(3) > 0) Impale(state, enemyId: i, applier: Who.You, arrows: random.Next(1, 3), hitCounter: random.Next(1, 4));
            if (teammate && random.Next(2) == 0) Impale(state, enemyId: i, applier: Who.Teammate(teammateIndex: 0), arrows: random.Next(1, 3), hitCounter: random.Next(1, 4));
        }
        SimPlay Pick()
        {
            var target = random.Next(enemies);
            var choice = random.Next(teammate ? 8 : 6);
            switch (choice)
            {
                case 0 or 1:
                {
                    var play = new SimPlay { Name = $"Your Epic Retrieval at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = EpicRetrieval(Who.You, target, upgraded: false) };
                    play.Body.Add(Hits(baseDamage: 15));
                    return play;
                }
                case 2:
                {
                    var play = new SimPlay { Name = $"Your Epic Retrieval+ at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = EpicRetrieval(Who.You, target, upgraded: true) };
                    play.Body.Add(Hits(baseDamage: 20));
                    return play;
                }
                case 3:
                {
                    var play = new SimPlay { Name = $"Your Strike at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Strike", SimCardType.Attack, Who.You, target) };
                    play.Body.Add(Hits(baseDamage: 6));
                    return play;
                }
                case 4:
                {
                    var play = new SimPlay { Name = $"Your Shot at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Shot", SimCardType.Attack, Who.You, target, SimCardTag.Shoot) };
                    play.Body.AddRange(new SimAction[] { new ShootAction(), Hits(baseDamage: 4, props: SimProps.Move | SimProps.FromArrow) with { NeedsArrow = true }, new ImpaleAction() });
                    return play;
                }
                case 5:
                {
                    var play = new SimPlay { Name = $"Your Recall at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, Card = CardOf("Your Recall", SimCardType.Skill, Who.You, target) };
                    play.Body.Add(new WhenAction(new TargetImpaledCondition(ByOwner: true), new SimAction[] { new DislodgeAllAction() }));
                    return play;
                }
                case 6:
                {
                    var owner = Who.Teammate(teammateIndex: 0);
                    var play = new SimPlay { Name = $"Teammate's Epic Retrieval at E{target}", TargetId = target, HandCard = 1, HandDelta = 0, IsAttack = true, Card = EpicRetrieval(owner, target, upgraded: false) };
                    play.Body.Add(Hits(baseDamage: 15));
                    return play;
                }
                default:
                {
                    var owner = Who.Teammate(teammateIndex: 0);
                    var play = new SimPlay { Name = $"Teammate's Strike at E{target}", TargetId = target, HandCard = 1, HandDelta = 0, IsAttack = true, Card = CardOf("Teammate's Strike", SimCardType.Attack, owner, target) };
                    play.Body.Add(Hits(baseDamage: 6));
                    return play;
                }
            }
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>One generated fight: the plays, then each branch's energy, arrows and block after the last, the enemies, and what's unknown.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append($"you energy {branch.You.Energy} arrows {branch.You.Arrows} block {branch.You.Block}");
            if (branch.Teammates.Count > 0) text.Append($" mate energy {branch.Teammates[0].Energy} arrows {branch.Teammates[0].Arrows}");
            foreach (var enemy in branch.Enemies) text.Append($" E{enemy.Id} {enemy.Hp}{(SimEngine.IsImpaled(branch, enemy.Id) ? " impaled" : "")}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
