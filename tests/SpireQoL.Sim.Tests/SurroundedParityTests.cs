using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Surrounded as a fight gives it: 300 generated fights, you facing right or left with the Kaiser Crab's Crusher (BackAttackLeft) and Rocket
/// (BackAttackRight), sometimes a third enemy with neither, at HP a play can take or not, sometimes a teammate, a play or two before (your Strike
/// at an enemy, a Defend at no one, a Cleave at every enemy, a Fire Potion at an enemy, a Block Potion at no one, a teammate's Strike at a crab),
/// then the last. Each branch's facing and enemies' HP after the last play, and what you take in each branch of the turn's end (the crab behind
/// you hits 1.5×), are written out. Recorded with the hand-written model (Cases/surrounded-parity.txt, SPIREQOL_RECORD_SURROUNDED=path writes it):
/// read from its code it gives the same in every scenario.
/// </summary>
public class SurroundedParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "surrounded-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_SURROUNDED") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Surrounded acts: a play or a potion turning you, a death turning you, a crab hitting from behind and
        // one hitting from the front.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("before facing left | facing right", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("before facing right | facing left", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Fire Potion", StringComparison.Ordinal) && line.Contains("| facing left", StringComparison.Ordinal) && line.Contains("before facing right", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("dead", StringComparison.Ordinal) && line.Contains("then Cleave", StringComparison.Ordinal) && line.Contains("before facing left | facing right", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("before facing left | facing left", StringComparison.Ordinal));
    }

    /// <summary>An attack card of a player's at one enemy (none: every enemy).</summary>
    private static SimPlay Attack(string name, int owner, int target, int damage)
    {
        var all = target == Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = true };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Attack) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.Add(new AttackAction(Hits: 1, all ? SimPlay.Target.All : SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move)));
        return play;
    }

    /// <summary>A Skill of yours at no one.</summary>
    private static SimPlay Defend()
    {
        var play = new SimPlay { Name = "Defend", TargetId = Who.None, HandCard = 1, HandDelta = -1 };
        play.Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill) { Energy = 1 }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        return play;
    }

    /// <summary>A potion of yours, at an enemy (Fire Potion's damage) or at no one (Block Potion's block).</summary>
    private static SimPlay Potion(int target, int damage)
    {
        if (target == Who.None)
        {
            var block = new SimPlay { Name = "Block Potion", TargetId = Who.None, Potion = new SimPotionUse("BlockPotion", Who.You, Who.None) };
            block.Body.Add(new GainBlockAction(Times: 1, Base: 12, SimProps.Unpowered) { To = Who.You });
            return block;
        }
        var fire = new SimPlay { Name = "Fire Potion", TargetId = target, Potion = new SimPotionUse("FirePotion", Who.You, target) };
        fire.Body.Add(new DamageAction(new DamageSpec(damage, SimProps.Unpowered)) { TargetId = target });
        return fire;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8100 + index);
        var state = new SimState { TurnNumber = 1 };
        int Hp() => random.Next(3) == 0 ? random.Next(3, 10) : random.Next(30, 60);
        var enemies = new List<SimEnemy>
        {
            new() { Name = "Crusher", Hp = Hp(), Hits = new List<int> { 8 }, Intent = new() { new(Base: 8) }, IntendsToAttack = true, Powers = PowerSet.Empty.With(PowerId.BackAttackLeft, amount: 1) },
            new() { Name = "Rocket", Hp = Hp(), Hits = new List<int> { 10 }, Intent = new() { new(Base: 10) }, IntendsToAttack = true, Powers = PowerSet.Empty.With(PowerId.BackAttackRight, amount: 1) },
        };
        if (random.Next(3) == 0) enemies.Insert(random.Next(3), new SimEnemy { Name = "Add", Hp = Hp(), Hits = new List<int> { 3 }, Intent = new() { new(Base: 3) }, IntendsToAttack = true });
        for (var i = 0; i < enemies.Count; i++)
        {
            enemies[i].Id = i;
            state.Enemies.Add(enemies[i]);
        }
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.You.Potions = 2;
        var teammates = random.Next(4) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        if (random.Next(10) != 0) ScriptBuilder.GiveSurrounded(state, facingLeft: random.Next(2) == 1);
        int Enemy() => state.Enemies[random.Next(state.Enemies.Count)].Id;
        int Damage() => random.Next(3, 12);
        SimPlay Pick() => random.Next(teammates > 0 ? 7 : 6) switch
        {
            0 or 1 => Attack("Strike", Who.You, Enemy(), Damage()),
            2 => Defend(),
            3 => Attack("Cleave", Who.You, Who.None, Damage()),
            4 => Potion(Enemy(), Damage()),
            5 => Potion(Who.None, damage: 0),
            _ => Attack("Teammate's Strike", Who.Teammate(teammateIndex: 0), Enemy(), Damage()),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>The way you face in a branch, as either model keeps it ("none" without Surrounded).</summary>
    private static string Facing(SimState branch) => ScriptBuilder.SurroundedFacing(branch) switch
    {
        null => "none",
        true => "left",
        false => "right",
    };

    /// <summary>One generated fight: the plays, then each branch's facing and enemies after the last, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"from {Facing(start)} " + string.Join(", ", before.Select(play => play.Name + (play.TargetId >= 0 ? " at " + play.TargetId : ""))) + " then "
            + last.Name + (last.TargetId >= 0 ? " at " + last.TargetId : "") + $": before facing {Facing(state)} | ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
            text.Append($"facing {Facing(branch)} enemies {string.Join(" ", branch.Enemies.Select(enemy => enemy.Alive ? enemy.Hp.ToString(System.Globalization.CultureInfo.InvariantCulture) : "dead"))}; ");
        var outcome = SimEngine.Run(state, last);
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
