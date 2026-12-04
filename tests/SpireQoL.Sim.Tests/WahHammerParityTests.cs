using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Wah Hammer's damage as a fight gives it: 300 generated fights, one or two enemies at HP its hit can take or not, your arrows and sometimes a
/// teammate's in them (each one's hit counter), a Wah Hammer or two in your piles (upgraded or not) and sometimes one in a teammate's, a play or two
/// before (your Strike, your shot, your Recall), then the last (your Wah Hammer, played once or twice, a teammate's, or your Strike): each branch's
/// enemies, their Impaled and what's unknown. Recorded first with the engine's rule, its doubling captured on the board for its target; its
/// ModifyDamageMultiplicative read from its code as a card listener (decision #537) gave the same in 297 of the 300, and in the other three (80, 203, 206:
/// Wah Hammer played twice, its first hit knocking its target's last arrow out) the game's outcome, the replay's hit no longer doubled, where the
/// captured doubling kept it. Recorded again with the reading (Cases/wah-hammer-parity.txt, SPIREQOL_RECORD_WAH_HAMMER=path writes it).
/// </summary>
public class WahHammerParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "wah-hammer-parity.txt");

    [Fact]
    public void TheFightIsWhatTheEnginesRuleGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_WAH_HAMMER") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Wah Hammer acts: its hit doubled on an Impaled target (9 to 18, 11 to 22), not on one that isn't, a teammate's
        // doubled too, and a Strike with Wah Hammer in your piles not doubled.
        var lines = Enumerable.Range(0, Scenarios).Select(scenario => (Scenario(scenario), Outcome(scenario))).ToList();
        bool Has(string last, bool impaled) => lines.Any(line => line.Item2.Contains("then " + last + " at", StringComparison.Ordinal) && line.Item1.ImpaledTarget == impaled);
        Assert.True(Has("Your Wah Hammer", impaled: true));
        Assert.True(Has("Your Wah Hammer", impaled: false));
        Assert.True(Has("Your Wah Hammer+", impaled: true));
        Assert.True(Has("Your Wah Hammer x2", impaled: true));
        Assert.True(Has("Teammate's Wah Hammer", impaled: true));
        Assert.True(Has("Your Strike", impaled: true));
    }

    private static SimCardPlay CardOf(string name, SimCardType type, int owner, int target, int plays = 1, bool upgraded = false, params SimCardTag[] tags) =>
        new(new SimCard(name, type) { Tags = tags.ToHashSet(), Energy = 1, Upgraded = upgraded, Targets = SimPlay.Target.Single }, owner, Target: target, PlayIndex: 0, PlayCount: plays, AutoPlay: false);

    private static AttackAction Hits(int baseDamage, SimProps props = SimProps.Move) => new(1, SimPlay.Target.Single, new DamageSpec(Base: baseDamage, props));

    /// <summary>
    /// A Wah Hammer's hit, as the adapter reads its play now: nothing captured for it (its class has a model, so SimReaders.Damage leaves its term to the
    /// engine), its ModifyDamageMultiplicative run per hit by its card listener in its owner's piles (decision #537). Recorded with its doubling captured
    /// on the board as the play started, for its target where it was Impaled then (Mul 2).
    /// </summary>
    private static AttackAction WahHammerHit(int baseDamage) => Hits(baseDamage);

    /// <summary>One generated fight: its board, the plays before the last, the last, and whether its target is Impaled as it starts.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last, bool ImpaledTarget) Scenario(int index)
    {
        var random = new Random(10000 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = new[] { 5, 12, 25, 60 }[random.Next(4)], Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        state.You.Arrows = random.Next(0, 3);
        state.You.Cards = state.You.Cards.With(CardId.WahHammer, amount: 1 + random.Next(2));
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 1 };
            // A Wah Hammer they play is in their piles as it plays (the play pile: PlayerCombatState.AllPiles).
            mate.Cards = mate.Cards.With(CardId.WahHammer, amount: 1);
            state.Teammates.Add(mate);
        }
        for (var i = 0; i < enemies; i++)
        {
            if (random.Next(3) > 0) Impale(state, enemyId: i, applier: Who.You, arrows: random.Next(1, 3), hitCounter: random.Next(1, 4));
            if (teammate && random.Next(3) == 0) Impale(state, enemyId: i, applier: Who.Teammate(teammateIndex: 0), arrows: 1, hitCounter: random.Next(1, 4));
        }
        SimPlay Before()
        {
            var target = random.Next(enemies);
            switch (random.Next(3))
            {
                case 0:
                {
                    var play = new SimPlay { Name = $"Your Strike at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Strike", SimCardType.Attack, Who.You, target) };
                    play.Body.Add(Hits(baseDamage: 6));
                    return play;
                }
                case 1:
                {
                    var play = new SimPlay { Name = $"Your Shot at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Shot", SimCardType.Attack, Who.You, target, tags: SimCardTag.Shoot) };
                    play.Body.AddRange(new SimAction[] { new ShootAction(), Hits(baseDamage: 4, props: SimProps.Move | SimProps.FromArrow) with { NeedsArrow = true }, new ImpaleAction() });
                    return play;
                }
                default:
                {
                    var play = new SimPlay { Name = $"Your Recall at E{target}", TargetId = target, HandCard = 1, HandDelta = -1, Card = CardOf("Your Recall", SimCardType.Skill, Who.You, target) };
                    play.Body.Add(new WhenAction(new TargetImpaledCondition(ByOwner: true), new SimAction[] { new DislodgeAllAction() }));
                    return play;
                }
            }
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var board = PlayedBoard.After(state, before);
        var last = random.Next(teammate ? 6 : 5);
        var at = random.Next(enemies);
        SimPlay lastPlay;
        switch (last)
        {
            case 0 or 1:
                lastPlay = new SimPlay { Name = $"Your Wah Hammer at E{at}", TargetId = at, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf(CardId.WahHammer.Name, SimCardType.Attack, Who.You, at, tags: SimCardTag.Wah) };
                lastPlay.Body.Add(WahHammerHit(baseDamage: 9));
                break;
            case 2:
                lastPlay = new SimPlay { Name = $"Your Wah Hammer+ at E{at}", TargetId = at, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf(CardId.WahHammer.Name, SimCardType.Attack, Who.You, at, upgraded: true, tags: SimCardTag.Wah) };
                lastPlay.Body.Add(WahHammerHit(baseDamage: 11));
                break;
            case 3:
                // Played twice (a replay: Echo Form's, an enchantment's): its first hit can knock the last arrow out of its target.
                lastPlay = new SimPlay { Name = $"Your Wah Hammer x2 at E{at}", TargetId = at, HandCard = 1, HandDelta = -1, IsAttack = true, Plays = 2, Card = CardOf(CardId.WahHammer.Name, SimCardType.Attack, Who.You, at, plays: 2, tags: SimCardTag.Wah) };
                lastPlay.Body.Add(WahHammerHit(baseDamage: 9));
                break;
            case 4:
                lastPlay = new SimPlay { Name = $"Your Strike at E{at}", TargetId = at, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Strike", SimCardType.Attack, Who.You, at) };
                lastPlay.Body.Add(Hits(baseDamage: 6));
                break;
            default:
            {
                var owner = Who.Teammate(teammateIndex: 0);
                lastPlay = new SimPlay { Name = $"Teammate's Wah Hammer at E{at}", TargetId = at, HandCard = 1, HandDelta = 0, IsAttack = true, Card = CardOf(CardId.WahHammer.Name, SimCardType.Attack, owner, at, tags: SimCardTag.Wah) };
                lastPlay.Body.Add(WahHammerHit(baseDamage: 9));
                break;
            }
        }
        return (state, before, lastPlay, SimEngine.IsImpaled(board, at));
    }

    /// <summary>One generated fight: the plays, then each branch's enemies after the last, their Impaled, your arrows, and what's unknown.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last, _) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append($"you arrows {branch.You.Arrows}");
            foreach (var enemy in branch.Enemies) text.Append($" E{enemy.Id} {enemy.Hp}{(SimEngine.IsImpaled(branch, enemy.Id) ? " impaled" : "")}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
