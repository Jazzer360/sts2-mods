using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Stampede and Simpleton as a fight gives them: 300 generated fights, each power at 0 to 2 on you, in either order, and sometimes on a teammate, a hand of
/// Attacks, Skills, an X-cost Attack, a card with a rolled cost and the Simpleton card, sometimes Howl from Beyond in your exhaust pile or I Am Invincible
/// on top of your draw pile (the phase's other listeners, after the powers), then a play: none, a Strike from your hand, a Simpleton or Stampede card
/// giving the power this turn. Each branch's weight, enemies, what you took, your block, your auto-plays and picks, and your teammate's picks are written
/// out, the teammate's boards also as what's shown (their hand left out: decision #729) (Cases/stampede-simpleton-parity.txt, SPIREQOL_RECORD_STAMPEDE=path
/// writes it). Recorded with the engine's rule as decision #755 left it (each in its power's order on its owner, the ones on them as the phase starts,
/// each to its amount read each round).
/// </summary>
public class StampedeSimpletonParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "stampede-simpleton-parity.txt");

    [Fact]
    public void TheFightIsWhatTheRecordingGives()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_STAMPEDE") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where the two act: both on you in each order, two of one, a teammate's, a pick shown as unknown, a kill, a power
        // given by the play, and the phase's other listeners after them.
        var boards = Enumerable.Range(0, Scenarios).Select(index => (Board: Scenario(index), Line: Outcome(index))).ToList();
        Assert.Contains(boards, board => board.Board.On.StartsWith("Simpleton", StringComparison.Ordinal) && board.Board.On.Contains("Stampede", StringComparison.Ordinal) && board.Line.Contains("auto 2", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Board.On.StartsWith("Stampede", StringComparison.Ordinal) && board.Board.On.Contains("Simpleton", StringComparison.Ordinal) && board.Line.Contains("auto 2", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Board.On.Contains("x2", StringComparison.Ordinal) && board.Line.Contains("auto 2", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Line.Contains("mate picks 1", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Line.Contains(SimEngine.TeammatesPickUnknown, StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Line.Contains(" dead", StringComparison.Ordinal) && board.Line.Contains("auto 1", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Board.Last?.Name.StartsWith("Given", StringComparison.Ordinal) == true && board.Line.Contains("auto 1", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Board.On.Contains("howl", StringComparison.Ordinal) && board.Line.Contains("auto 2", StringComparison.Ordinal));
        Assert.Contains(boards, board => board.Board.On.Contains("invincible", StringComparison.Ordinal) && board.Line.Contains("auto 2", StringComparison.Ordinal));
    }

    private sealed record Board(SimState State, string On, SimPlay? Last);

    private static readonly PowerId[] AutoPlayPowers = [PowerId.Stampede, PowerId.Simpleton];

    /// <summary>Stampede and Simpleton on a player, each 0 to 2, in a random order; what was put on them, in order.</summary>
    private static string GivePowers(Random random, SimPlayer player)
    {
        var order = random.Next(2) == 0 ? AutoPlayPowers : AutoPlayPowers.Reverse().ToArray();
        var on = new List<string>();
        foreach (var power in order)
        {
            var amount = random.Next(4) switch { 0 => 0, 1 => 2, _ => 1 };
            if (amount == 0) continue;
            player.Powers = player.Powers.With(power, amount);
            on.Add(amount == 2 ? $"{power.Name[..^5]} x2" : power.Name[..^5]);
        }
        return string.Join(" then ", on);
    }

    private static Board Scenario(int index)
    {
        var random = new Random(20300 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(5, 41), Hits = new List<int> { random.Next(4, 13) }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        var on = GivePowers(random, state.You);
        var nextId = 11;
        state.You.AutoHand = Enumerable.Range(0, random.Next(0, 5)).Select(_ => HandCard(random, nextId++, Who.You, enemies)).ToList();
        state.You.HandCount = state.You.AutoHand.Count + 1;
        if (random.Next(5) == 0)
        {
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 4) } };
            ScriptBuilder.GiveHowl(state, Who.You, damage: 12);
            on += " howl";
        }
        else if (random.Next(5) == 0)
        {
            state.You.InvincibleTop = ScriptBuilder.Invincible(block: 6);
            state.You.InvincibleDrawPile = 1;
            on += " invincible";
        }
        if (random.Next(3) == 0)
        {
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, Energy = 2 };
            state.Teammates.Add(mate);
            var mateOn = GivePowers(random, mate);
            mate.AutoHand = Enumerable.Range(0, random.Next(0, 3)).Select(_ => HandCard(random, nextId++, Who.Teammate(teammateIndex: 0), enemies)).ToList();
            mate.HandCount = mate.AutoHand.Count;
            foreach (var enemy in state.Enemies) enemy.TeammateHits.Add(enemy.Hits);
            on += $" mate {mateOn} hand {mate.HandCount}";
        }
        SimPlay? last = random.Next(4) switch
        {
            0 when state.You.AutoHand.Count > 0 => state.You.AutoHand[0].Plays[0].AsHandCard(state.You.AutoHand[0].Id),
            1 => PowerCard(random.Next(2) == 0 ? PowerId.Stampede : PowerId.Simpleton, handCard: 99, owner: Who.You, autoPlay: false),
            _ => null,
        };
        if (last != null && last.HandCard != 99) last = Played(last);
        return new Board(state, on, last);
    }

    /// <summary>A card of the hand played by you, not auto-played.</summary>
    private static SimPlay Played(SimPlay play)
    {
        play.Card = play.Card! with { AutoPlay = false };
        play.AutoPlay = false;
        return play;
    }

    /// <summary>A random card of a player's hand an auto-play can pick: a Strike, a Defend, an X-cost Attack, a Defend with a rolled cost, the Simpleton card.</summary>
    private static SimHandCard HandCard(Random random, int id, int owner, int enemies)
    {
        var cost = random.Next(0, 3);
        switch (random.Next(6))
        {
            case 0:
            case 1:
            {
                var damage = random.Next(4, 13);
                return new SimHandCard { Id = id, Name = $"Strike{cost}", IsAttack = true, Cost = cost, LocalCost = cost, Plays = Enumerable.Range(0, enemies).Select(target => Strike(id, owner, target, damage)).ToList() };
            }
            case 2:
                return new SimHandCard { Id = id, Name = $"Defend{cost}", Cost = cost, LocalCost = cost, Plays = { Defend(id, owner, block: random.Next(3, 9)) } };
            case 3:
                return new SimHandCard { Id = id, Name = "Whirlwind", IsAttack = true, Cost = 999999999, Plays = Enumerable.Range(0, enemies).Select(target => Strike(id, owner, target, damage: 5)).ToList() };
            case 4:
                return new SimHandCard { Id = id, Name = "Rolled", Cost = 1, LocalCost = 1, Plays = { Defend(id, owner, block: 4) } }.WithRolledCosts([0, 1, 2, 3]);
            default:
                return new SimHandCard { Id = id, Name = "Simpleton", Cost = 2, LocalCost = 2, Plays = { PowerCard(PowerId.Simpleton, handCard: id, owner, autoPlay: true) } };
        }
    }

    private static SimPlay Strike(int handCard, int owner, int target, int damage) => new()
    {
        Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack), owner, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
    };

    private static SimPlay Defend(int handCard, int owner, int block) => new()
    {
        Name = "Defend", BlockAmount = block, BlockGains = 1, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill), owner, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
    };

    /// <summary>A Power card giving its owner Stampede or Simpleton 1 (the Stampede and Simpleton cards).</summary>
    private static SimPlay PowerCard(PowerId power, int handCard, int owner, bool autoPlay)
    {
        var name = autoPlay ? power.Name[..^5] : "Given " + power.Name[..^5];
        var play = new SimPlay { Name = name, TargetId = Who.None, HandCard = handCard, HandDelta = -1, AutoPlay = autoPlay };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Power) { Energy = 2 }, owner, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: autoPlay);
        play.Body.Add(new ApplyPowerAction(power, Amount: 1) { To = ApplyPowerAction.Where.You });
        return play;
    }

    /// <summary>One generated fight's turn to the enemies' turn's end: each branch's weight, enemies, you and your picks, as text; a teammate's board as shown too.</summary>
    private static string Outcome(int index)
    {
        var board = Scenario(index);
        var text = new StringBuilder($"{board.On} then {board.Last?.Name ?? "nothing"}: ");
        Write(text, board.Last is { } last ? SimEngine.Run(board.State, last) : SimEngine.Run(board.State));
        if (board.State.Teammates.Count > 0)
        {
            text.Append(" | shown: ");
            var shown = board.State.WithoutTeammateHands();
            Write(text, board.Last is { } shownLast ? SimEngine.Run(shown, shownLast) : SimEngine.Run(shown));
        }
        return text.ToString();
    }

    private static void Write(StringBuilder text, SimOutcome outcome)
    {
        foreach (var branch in outcome.Branches)
        {
            text.Append(string.Create(CultureInfo.InvariantCulture, $"w {branch.Weight:0.####} "));
            foreach (var enemy in branch.Enemies) text.Append(enemy.Alive ? $"e{enemy.Id} {enemy.Hp} " : $"e{enemy.Id} dead ");
            text.Append($"taken {branch.Taken} block {branch.You.Block} auto {branch.AutoPlayed} picks {string.Join(",", branch.AutoPicks.Select(pick => $"{pick.Card.Name}@{pick.Target}"))}");
            text.Append($" mate picks {branch.TeammateAutoPicks.Count}");
            foreach (var mate in branch.Teammates) text.Append($" mate hp {mate.Hp} block {mate.Block}");
            if (branch.AutoPlaysUnknown) text.Append(" lost");
            text.Append("; ");
        }
        if (outcome.UnmodelledReasons.Count > 0) text.Append(" ?" + string.Join(" / ", outcome.UnmodelledReasons));
    }
}
