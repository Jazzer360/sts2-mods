using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Howl from Beyond as a fight gives it: 300 generated fights, one to three enemies, none to three copies in your exhaust pile (18 or 24 damage), sometimes
/// a teammate with copies in theirs, sometimes Sloth past its limit or Ripple Basin, then a play: none, a Strike, a Defend. Each branch's enemies, your and
/// your teammate's HP and block, your auto-plays and your discard pile are written out (Cases/howl-from-beyond-parity.txt, SPIREQOL_RECORD_HOWL=path writes
/// it). Recorded first with the engine's rule, then read from its code as a card listener (decision #553): every enemy, HP and block the same, and two
/// differences, each the game's: a copy that plays goes to your discard pile (CardCmd.AutoPlay's OnPlayWrapper, its default result; the engine's rule left it
/// nowhere), and once a copy wins the fight the rest don't play (CardCmd.AutoPlay returns once the fight is ending; the engine's rule counted them played).
/// </summary>
public class HowlFromBeyondParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "howl-from-beyond-parity.txt");

    [Fact]
    public void TheFightIsWhatTheReadModelGives()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_HOWL") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Howl from Beyond acts: a kill, two copies, a teammate's, one Sloth keeps from playing.
        var scenarios = Enumerable.Range(0, Scenarios).Select(index => (Board: Scenario(index), Line: Outcome(index))).ToList();
        Assert.Contains(scenarios, scenario => scenario.Board.Howls.Count >= 2);
        Assert.Contains(scenarios, scenario => scenario.Board.TeammateHowls > 0);
        Assert.Contains(scenarios, scenario => scenario.Board.Howls.Count > 0 && scenario.Board.Sloth);
        Assert.Contains(scenarios, scenario => scenario.Board.Howls.Count > 0 && scenario.Line.Contains(" dead", StringComparison.Ordinal));
    }

    private sealed record Board(SimState State, List<int> Howls, int TeammateHowls, bool Sloth, SimPlay? Last);

    private static Board Scenario(int index)
    {
        var random = new Random(10600 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(5, 61), Hits = new List<int> { random.Next(4, 13) }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 6) }, Discard = { new SimDrawGroup(new SimDrawCard("plain"), Count: random.Next(0, 4)) } };
        var howls = Enumerable.Range(0, random.Next(4) switch { 0 => 0, 1 => 1, 2 => 2, _ => random.Next(1, 4) }).Select(_ => random.Next(3) == 0 ? 24 : 18).ToList();
        foreach (var damage in howls) ScriptBuilder.GiveHowl(state, Who.You, damage);
        var sloth = random.Next(5) == 0;
        if (sloth)
        {
            var amount = random.Next(2, 4);
            state.You.Powers = state.You.Powers.With(PowerId.Sloth, amount);
            var model = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Sloth.Name));
            SimEngine.SetField(state, Who.You, model.FieldKey("_cardsPlayedThisTurn"), random.Next(1, amount + 1));
        }
        if (random.Next(5) == 0) state.WithRelic(Who.You, RelicId.RippleBasin, "Block", value: 4);
        var teammateHowls = 0;
        if (random.Next(3) == 0)
        {
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
            teammateHowls = random.Next(3);
            for (var i = 0; i < teammateHowls; i++) ScriptBuilder.GiveHowl(state, Who.Teammate(teammateIndex: 0), damage: 18);
            foreach (var enemy in state.Enemies) enemy.TeammateHits.Add(enemy.Hits);
        }
        SimPlay? last = random.Next(3) switch
        {
            0 => null,
            1 => Strike(target: random.Next(enemies), damage: random.Next(5, 21)),
            _ => Defend(block: random.Next(3, 9)),
        };
        return new Board(state, howls, teammateHowls, sloth, last);
    }

    private static SimPlay Strike(int target, int damage) => new()
    {
        Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack), Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    private static SimPlay Defend(int block) => new()
    {
        Name = "Defend", BlockAmount = block, BlockGains = 1, HandCard = 8, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    /// <summary>One generated fight's turn to the enemies' turn's end: each branch's enemies, players and piles, as text.</summary>
    private static string Outcome(int index)
    {
        var board = Scenario(index);
        var outcome = board.Last is { } last ? SimEngine.Run(board.State, last) : SimEngine.Run(board.State);
        var text = new StringBuilder($"howls {string.Join(",", board.Howls)} mate {board.TeammateHowls}{(board.Sloth ? " sloth" : "")} then {board.Last?.Name ?? "nothing"}: ");
        foreach (var branch in outcome.Branches)
        {
            text.Append(System.FormattableString.Invariant($"w {branch.Weight:0.####} "));
            foreach (var enemy in branch.Enemies) text.Append(enemy.Alive ? $"e{enemy.Id} {enemy.Hp} " : $"e{enemy.Id} dead ");
            text.Append($"taken {branch.Taken} block {branch.You.Block} hand {branch.You.HandCount} auto {branch.AutoPlayed} discard {branch.You.Draw?.DiscardCount}");
            foreach (var mate in branch.Teammates) text.Append($" mate hp {mate.Hp}");
            text.Append("; ");
        }
        if (outcome.UnmodelledReasons.Count > 0) text.Append(" ?" + outcome.UnmodelledReasons[0]);
        return text.ToString();
    }
}
