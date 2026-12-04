using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Juggernaut as a fight gives it: 300 generated fights, one to three enemies (some low enough for its hit to kill), Juggernaut on you, on a teammate,
/// on both or on no one, sometimes Beacon of Hope on a player, Plating (block as your turn ends) or a Frost orb, then a play: none, a Defend, a card
/// gaining block twice, a Strike, or a card giving you Juggernaut and then block. Each scenario's tabs (CardTabs, read as Proc Tags reads them) and each
/// branch's share, enemies, players and Incoming Damage's breakdown of your end of turn are written out (Cases/juggernaut-parity.txt,
/// SPIREQOL_RECORD_JUGGERNAUT=path writes it). Recorded first with the engine's rule inside a block gain (SimEngine.GainBlock), then read from its code
/// (decision #559): the same, but where the game's code ends otherwise (ReviewedOutcomes: each a fix, with the game's line).
/// </summary>
public class JuggernautParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "juggernaut-parity.txt");

    [Fact]
    public void TheFightIsWhatTheEnginesRuleGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_JUGGERNAUT") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
            if (actual[scenario] != expected[scenario] && !ReviewedOutcomes.ContainsKey(scenario)) changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(6))}");
        var stale = ReviewedOutcomes.Keys.Where(scenario => actual[scenario] == expected[scenario]).ToList();
        Assert.True(stale.Count == 0, $"reviewed, but the outcome is as recorded: {string.Join(", ", stale)}");
    }

    /// <summary>
    /// Scenarios the game's code ends otherwise, each a fix: a card's second block gain after its first's Juggernaut hit killed the last enemy.
    /// CreatureCmd.GainBlock's first test, `if (CombatManager.Instance.IsOverOrEnding) return 0`: no block, and no AfterBlockGained (no Beacon of Hope
    /// share), where the engine's rule gave both. Nothing a turn shows reads block after the fight is won.
    /// </summary>
    private static readonly Dictionary<int, string> ReviewedOutcomes = new()
    {
        [118] = "your second 4 block after your Juggernaut killed the only enemy: none (8 to 4)",
        [254] = "your second 5 block after your Juggernaut killed the only enemy: none (10 to 5)",
        [265] = "your second 3 block after your teammate's Juggernaut, on Beacon of Hope's share, killed the only enemy: none, nor its share (6 to 3, theirs 2 to 1)",
    };

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Juggernaut acts: a hit that kills, a roll over enemies, a teammate's, one Beacon of Hope's share sets off,
        // one at your turn's end, one the play gives.
        var scenarios = Enumerable.Range(0, Scenarios).Select(index => (Board: Scenario(index), Line: Outcome(index))).ToList();
        Assert.Contains(scenarios, scenario => scenario.Board.Yours > 0 && scenario.Line.Contains(" dead", StringComparison.Ordinal));
        Assert.Contains(scenarios, scenario => scenario.Board.Yours > 0 && scenario.Board.State.Enemies.Count > 1 && scenario.Line.Contains("w 0.5", StringComparison.Ordinal));
        Assert.Contains(scenarios, scenario => scenario.Board.Teammates > 0 && scenario.Board.Beacon);
        Assert.Contains(scenarios, scenario => scenario.Board.Yours > 0 && scenario.Board.Plating);
        Assert.Contains(scenarios, scenario => scenario.Board.Last?.AddJuggernaut > 0);
        Assert.Contains(scenarios, scenario => scenario.Line.Contains("JuggernautPower", StringComparison.Ordinal) && scenario.Line.Contains("Damage", StringComparison.Ordinal));
    }

    private sealed record Board(SimState State, int Yours, int Teammates, bool Beacon, bool Plating, SimPlay? Last);

    private static Board Scenario(int index)
    {
        var random = new Random(11900 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(2, 31), Hits = new List<int> { random.Next(3, 11) }, IntendsToAttack = random.Next(4) != 0 };
            if (random.Next(4) == 0) enemy.Block = random.Next(1, 6);
            state.Enemies.Add(enemy);
        }
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 4;
        var yours = random.Next(4) == 0 ? 0 : random.Next(1, 9);
        if (yours > 0) state.You.Powers = state.You.Powers.With(PowerId.Juggernaut, yours);
        var plating = random.Next(4) == 0;
        if (plating) state.You.Powers = state.You.Powers.With(PowerId.Plating, random.Next(2, 6));
        if (random.Next(5) == 0)
        {
            state.You.OrbCapacity = 3;
            state.You.Orbs = new List<SimOrb> { new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } };
        }
        var beacon = false;
        var teammates = 0;
        if (random.Next(3) == 0)
        {
            var teammate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3, Energy = 2 };
            teammates = random.Next(3) == 0 ? 0 : random.Next(1, 6);
            if (teammates > 0) teammate.Powers = teammate.Powers.With(PowerId.Juggernaut, teammates);
            if (random.Next(3) == 0) teammate.Powers = teammate.Powers.With(PowerId.Plating, random.Next(2, 6));
            state.Teammates.Add(teammate);
            foreach (var enemy in state.Enemies) enemy.TeammateHits.Add(enemy.Hits);
            if (random.Next(2) == 0)
            {
                beacon = true;
                GiveBeacon(state, random.Next(2) == 0 ? Who.You : Who.Teammate(0));
            }
        }
        // The powers' names as the game shows them (the adapter reads each one's: SimReaders), for Incoming Damage's breakdown.
        foreach (var player in state.PlayerIds)
            foreach (var (power, title) in new[] { (PowerId.Juggernaut, "Juggernaut"), (PowerId.Plating, "Plating"), (PowerId.BeaconOfHope, "Beacon of Hope") })
                state.Titles[$"{player}:{power.Name}"] = title;
        var target = random.Next(enemies);
        SimPlay? last = random.Next(5) switch
        {
            0 => null,
            1 => Defend(block: random.Next(3, 10), gains: 1),
            2 => Defend(block: random.Next(2, 6), gains: 2),
            3 => Strike(target, damage: random.Next(4, 15)),
            _ => Defend(block: random.Next(3, 8), gains: 1),
        };
        if (last != null && random.Next(5) == 0) last.AddJuggernaut = random.Next(1, 6);
        return new Board(state, yours, teammates, beacon, plating, last);
    }

    /// <summary>Beacon of Hope on a player, after their other powers.</summary>
    private static void GiveBeacon(SimState state, int player)
    {
        var simPlayer = state.MutablePlayer(player);
        simPlayer.Powers = simPlayer.Powers.With(PowerId.BeaconOfHope, 1);
    }

    private static SimPlay Strike(int target, int damage) => new()
    {
        Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack), Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    private static SimPlay Defend(int block, int gains) => new()
    {
        Name = "Defend", BlockAmount = block, BlockGains = gains, HandCard = 8, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    /// <summary>One generated fight's turn to the enemies' turn's end: its tabs, then each branch's share, enemies, players and breakdown, as text.</summary>
    private static string Outcome(int index)
    {
        var board = Scenario(index);
        board.State.Log = true;
        var outcome = board.Last is { } last ? SimEngine.Run(board.State, last) : SimEngine.Run(board.State);
        var text = new StringBuilder($"jug {board.Yours} mate {board.Teammates}{(board.Beacon ? " beacon" : "")}{(board.Plating ? " plating" : "")} then {board.Last?.Name ?? "nothing"}: ");
        if (board.Last is { } played)
        {
            var baseline = SimEngine.Run(board.State);
            var sources = new List<TabSource>();
            foreach (var player in board.State.PlayerIds)
                foreach (var power in board.State.Player(player)!.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, player, OutcomePass: 2));
            var tabs = new CardTabs { Chances = true, ProcNumbers = true };
            tabs.Add(sources, board.State, baseline, new[] { outcome });
            TabParityText.AppendTabs(text, tabs);
            text.Append("| ");
        }
        foreach (var branch in outcome.Branches)
        {
            text.Append(System.FormattableString.Invariant($"w {branch.Weight:0.####} "));
            foreach (var enemy in branch.Enemies) text.Append(enemy.Alive ? $"e{enemy.Id} {enemy.Hp}/{enemy.Block} " : $"e{enemy.Id} dead ");
            text.Append($"you {branch.You.Hp}/{branch.You.Block} taken {branch.Taken} at their turn {branch.BlockAtEnemyTurn}");
            foreach (var mate in branch.Teammates) text.Append($" mate {mate.Hp}/{mate.Block}");
            if (branch.EndOfTurnBlock.Count > 0) text.Append(" gained " + string.Join(",", branch.EndOfTurnBlock.Select(entry => $"{entry.Name} {entry.Amount}")));
            if (branch.EndOfTurnDamage.Count > 0) text.Append(" dealt " + string.Join(",", branch.EndOfTurnDamage.Select(entry => $"{entry.Name} {entry.Amount}")));
            text.Append("; ");
        }
        if (outcome.UnmodelledReasons.Count > 0) text.Append(" ?" + outcome.UnmodelledReasons[0]);
        return text.ToString();
    }
}
