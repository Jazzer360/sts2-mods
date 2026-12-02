using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Unmovable as a fight gives it: 300 generated fights, you (and sometimes a teammate) with Unmovable at one to three stacks or none, some card plays
/// that gained block earlier this turn; a few cards played in turn (a block card, one gaining block twice, one replayed, an Attack, an unpowered gain, a
/// card shielding a teammate), each player's block in each branch written out. Recorded with the hand-written model (Cases/unmovable-parity.txt,
/// SPIREQOL_RECORD_UNMOVABLE=path writes it): read from its code (decision #457) it gives the same in every scenario.
/// </summary>
public class UnmovableParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "unmovable-parity.txt");

    /// <summary>
    /// UnmovablePower.ModifyBlockMultiplicative's question as its code reads (beta): its owner's card plays' block gains of a card or move this turn,
    /// each play once, the play its block is asked about left out.
    /// </summary>
    private static readonly HistoryQuery BlockPlays = new(HistoryKind.BlockGained, HistoryScope.ThisTurn, HistoryWhose.OwnersPlay)
    {
        Details = HistoryDetail.CardOrMove, PerCardPlay = true, ExceptThisPlay = true,
    };

    [Fact]
    public void ItsQuestionIsWhatItsCodeAsks()
    {
        var unmovable = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Unmovable.Name));
        Assert.Equal(BlockPlays, Assert.Single(unmovable.Spec.Values().OfType<HookHistory>().Select(history => history.Query).Distinct()));
    }

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_UNMOVABLE") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Unmovable acts: a block doubled, one past its amount not, a play gaining block twice counted once.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("then Defend: p-1 block 10;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Defend: p-1 block 5;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Twice, Defend then", StringComparison.Ordinal) && line.Contains("unmovable 2", StringComparison.Ordinal));
    }

    /// <summary>A card played by <paramref name="owner"/> from their hand.</summary>
    private static SimScript ByOwner(string name, SimCardType type, int owner, int plays, params SimAction[] body) => new()
    {
        Name = name,
        Actions = { new CardPlayAction(new SimCardPlay(Card(name, type), owner, Who.None, PlayIndex: 0, plays, AutoPlay: false), body) },
    };

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimScript> Before, SimScript Last) Scenario(int index)
    {
        var random = new Random(7400 + index);
        var state = new SimState { TurnNumber = 1, Enemies = { Enemy(id: 0, hp: 100) } };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        if (random.Next(3) == 0) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4 });
        foreach (var player in state.PlayerIds)
        {
            if (random.Next(4) != 0) SimEngine.SetPowers(state, player, SimEngine.PowersOf(state, player).With(PowerId.Unmovable, random.Next(1, 4)));
            // The card plays of theirs that gained block earlier this turn, as the adapter seeds the ledger from the fight's log (HistoryLedger.Seed: its
            // question's count; the hand-written model read it as SimKeys.CardBlock).
            var earlier = random.Next(0, 3);
            if (earlier > 0) state.MutablePlayer(player).Turn = state.Player(player)!.Turn.Add(BlockPlays.Key, earlier);
        }
        state.History = new[] { BlockPlays };
        SimScript Pick()
        {
            var teammate = state.Teammates.Count > 0 ? Who.Teammate(teammateIndex: 0) : Who.You;
            return random.Next(8) switch
            {
                0 or 1 => ByOwner("Defend", SimCardType.Skill, Who.You, plays: 1, Block(baseBlock: 5)),
                2 => ByOwner("Twice", SimCardType.Skill, Who.You, plays: 1, Block(baseBlock: 3), Block(baseBlock: 4)),
                3 => ByOwner("Replayed Defend", SimCardType.Skill, Who.You, plays: 2, Block(baseBlock: 5)),
                4 => ByOwner("Strike", SimCardType.Attack, Who.You, plays: 1, Attack(baseDamage: 6)),
                5 => ByOwner("Unpowered", SimCardType.Skill, Who.You, plays: 1, new GainBlockAction(Times: 1, Base: 4, SimProps.Unpowered)),
                6 => ByOwner("Shield", SimCardType.Skill, Who.You, plays: 1, Block(baseBlock: 6) with { To = teammate }),
                _ => ByOwner("Shield and Defend", SimCardType.Skill, Who.You, plays: 1, Block(baseBlock: 2) with { To = teammate }, Block(baseBlock: 3)),
            };
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>One generated fight: the plays, and each player's block and Unmovable in each branch after the last, as text.</summary>
    private static string Outcome(int index)
    {
        var (state, before, last) = Scenario(index);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var script = new SimScript { Name = "plays" };
        foreach (var play in before.Append(last)) script.Actions.AddRange(play.Actions);
        SimEngine.RunScriptTo(state, script, out var played, out _);
        foreach (var branch in played)
        {
            foreach (var player in state.PlayerIds) text.Append($"p{player} block {branch.Player(player)!.Block}; ");
            text.Append($"unmovable {SimEngine.PowerOn(branch, Who.You, PowerId.Unmovable)}; ");
            if (branch.Unmodelled is { } why) text.Append(" ?" + why);
        }
        return text.ToString();
    }
}
