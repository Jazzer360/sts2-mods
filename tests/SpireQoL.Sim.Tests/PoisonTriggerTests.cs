using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Outbreak setting off every enemy's poison during the play (Outbreak.OnPlay: PoisonPower.Trigger on each, run from PoisonPower's own code:
/// ModelCommandAction, decision #210), and Accelerant's extra ticks: PoisonPower.TriggerCount is 1 + every living player's Accelerant, at most
/// the stacks (decompile v0.113.1). The preview of the next tick (SimEngine.PoisonPreview) is worked out from the state: its stacks and the living players' Accelerant.
/// </summary>
public class PoisonTriggerTests
{
    private static SimEnemy Poisoned(int id, int hp, int stacks)
    {
        var enemy = Enemy(id, hp);
        enemy.AddPoison(stacks);
        return enemy;
    }

    private static SimScript Outbreak(int poison) => Play(Card("Outbreak", SimCardType.Skill), target: Who.None, plays: 1,
        new ApplyPowerAction(PowerId.Poison, poison) { Debuff = true, To = ApplyPowerAction.Where.AllEnemies }, new ModelCommandAction(PowerId.Poison.Name, Method: "Trigger"));

    /// <summary>A board with the Accelerant on you that makes each enemy's poison tick <paramref name="triggers"/> times.</summary>
    private static SimState WithAccelerant(SimState state, int triggers)
    {
        if (triggers > 1) state.You.Powers = state.You.Powers.With(PowerId.Accelerant, amount: triggers - 1);
        return state;
    }

    [Fact]
    public void OutbreakTicksEveryEnemysPoisonOnce()
    {
        // The report's Decimillipede: poison 3, 7 and 3, then Outbreak's 9 on each: hits of 12, 16 and 12, a stack less each.
        var state = new SimState { Enemies = { Poisoned(id: 0, hp: 33, stacks: 3), Poisoned(id: 1, hp: 44, stacks: 7), Poisoned(id: 2, hp: 47, stacks: 3) } };
        var after = After(state, Outbreak(poison: 9)).Single();
        Assert.Equal(new[] { 21, 28, 35 }, after.Enemies.Select(enemy => enemy.Hp));
        Assert.Equal(new[] { 11, 15, 11 }, after.Enemies.Select(enemy => enemy.PoisonStacks));
        Assert.Equal(new int?[] { 11, 15, 11 }, after.Enemies.Select(enemy => SimEngine.PoisonPreview(after, enemy.Id))); // the next tick
    }

    [Fact]
    public void AccelerantTicksItMoreTimesEvenOnAnUnpoisonedEnemy()
    {
        // Accelerant 2 (from any players): 3 ticks per trigger. A fresh 9 poison hits 9, 8, 7 and leaves 6.
        var state = WithAccelerant(new SimState { Enemies = { Poisoned(id: 0, hp: 50, stacks: 0) } }, triggers: 3);
        var after = After(state, Outbreak(poison: 9)).Single();
        Assert.Equal(26, after.Enemy(id: 0)!.Hp);
        Assert.Equal(6, after.Enemy(id: 0)!.PoisonStacks);
        Assert.Equal(6 + 5 + 4, SimEngine.PoisonPreview(after, creature: 0));
    }

    [Fact]
    public void TicksStopAtTheStacksAndAtDeath()
    {
        var state = WithAccelerant(new SimState { Enemies = { Poisoned(id: 0, hp: 50, stacks: 0), Poisoned(id: 1, hp: 3, stacks: 0) } }, triggers: 5);
        var after = After(state, Outbreak(poison: 2)).Single();
        Assert.Equal(47, after.Enemy(id: 0)!.Hp); // 2 + 1: two stacks, two ticks
        Assert.Equal(0, after.Enemy(id: 0)!.PoisonStacks);
        Assert.False(after.Enemy(id: 1)!.Alive); // 3 HP: 2, then 1
    }

    [Fact]
    public void GainingAccelerantAddsTicksForEveryEnemy()
    {
        // Your Accelerant (or a teammate's) raises every enemy's trigger count: poison 5 ticks 5 + 4 with 1 Accelerant.
        var state = new SimState { Enemies = { Poisoned(id: 0, hp: 50, stacks: 5), Poisoned(id: 1, hp: 50, stacks: 0) } };
        var after = After(state, Play(Card("Accelerant", SimCardType.Power), target: Who.None, plays: 1, new ApplyPowerAction(PowerId.Accelerant, Amount: 1) { To = ApplyPowerAction.Where.You })).Single();
        Assert.Equal(9, SimEngine.PoisonPreview(after, creature: 0));
        Assert.Equal(0, SimEngine.PoisonPreview(after, creature: 1)); // no stacks, no tick
        after.MutableEnemy(id: 1)!.AddPoison(stacks: 3);
        Assert.Equal(3 + 2, SimEngine.PoisonPreview(after, creature: 1)); // stacks it gets later tick twice too
        Assert.Equal(1, after.You.Powers[PowerId.Accelerant]);
    }

    [Fact]
    public void ThePreviewRunsEachTickThroughTheDamageModifiers()
    {
        // CalculateTotalDamageNextTurn runs Hook.ModifyDamage on each tick (no dealer, Unblockable | Unpowered): Intangible caps each at 1, so 6 stacks
        // ticking 3 times preview 1 + 1 + 1, not 6 + 5 + 4; a play adding stacks leaves it there. Vulnerable is only on powered attacks: no change.
        var state = WithAccelerant(new SimState { Enemies = { Poisoned(id: 0, hp: 50, stacks: 6) } }, triggers: 3);
        Assert.Equal(6 + 5 + 4, SimEngine.PoisonPreview(state, creature: 0));
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Vulnerable, amount: 2);
        Assert.Equal(6 + 5 + 4, SimEngine.PoisonPreview(state, creature: 0));
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Intangible, amount: 1);
        Assert.Equal(3, SimEngine.PoisonPreview(state, creature: 0));
        var after = After(state, Play(Card("Deadly Poison", SimCardType.Skill), target: 0, plays: 1, new ApplyPowerAction(PowerId.Poison, Amount: 5) { Debuff = true })).Single();
        Assert.Equal(11, after.Enemy(id: 0)!.PoisonStacks);
        Assert.Equal(3, SimEngine.PoisonPreview(after, creature: 0));
    }

    [Fact]
    public void HazeOnAnIntangibleEnemyAddsItsStacksPreviewsOneAndTicksOne()
    {
        // #578's board (mod 2.0.1): Haze on the Test Subject with Intangible 1 and Snecko Skull. The game left PoisonPower 5 on it and previewed its next tick
        // as 1 (CalculateTotalDamageNextTurn: Hook.ModifyDamage on each tick, Intangible's ModifyDamageCap of 1). 2.0.1 held the stacks to that preview;
        // the play check holds the preview to SimEngine.PoisonPreview and the stacks to the power's amount (ProcAudit.PowerRangeDifferences). The tick
        // itself goes through the HP loss pipeline as the enemies' turn starts (Intangible's ModifyHpLostAfterOsty): 1 HP, and 4 stacks left.
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", "haze-poison-on-intangible-test-subject.json")));
        var state = SimState.FromJson(json.RootElement.GetProperty("state").GetRawText());
        var haze = Play(Card("Haze", SimCardType.Skill), target: Who.None, plays: 1,
            new ApplyPowerAction(PowerId.Poison, Amount: 4) { Debuff = true, To = ApplyPowerAction.Where.AllEnemies },
            new ApplyPowerAction(PowerId.Weak, Amount: 1) { Debuff = true, To = ApplyPowerAction.Where.AllEnemies });
        var after = Assert.Single(After(state, haze));
        var subject = after.Enemy(id: 0)!;
        Assert.Equal(5, subject.PoisonStacks);
        Assert.Equal(1, SimEngine.PoisonPreview(after, creature: 0));
        Assert.Equal(308, subject.Hp); // Serpent Form's 4 on the skill, capped at 1 as the game dealt it
        // The forecast: its poison ticks for 1 as the enemies' turn starts, whatever its stacks.
        var outcome = SimEngine.Run(state, haze);
        Assert.NotEmpty(outcome.Branches);
        Assert.All(outcome.Branches, branch =>
        {
            Assert.Equal(307, branch.Enemy(id: 0)!.Hp);
            Assert.Equal(4, branch.Enemy(id: 0)!.PoisonStacks);
        });
    }

    [Fact]
    public void ADeadEnemyHasNoPreview()
    {
        // Its powers go at its death (Creature.RemoveAllPowersAfterDeath), its Poison with them.
        var state = new SimState { Enemies = { Poisoned(id: 0, hp: 5, stacks: 4) } };
        var after = After(state, Play(Card("Strike", SimCardType.Attack), target: 0, plays: 1, Attack(baseDamage: 6))).Single();
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(0, SimEngine.PoisonPreview(after, creature: 0));
    }

    [Fact]
    public void AnOlderReportsTriggerPoisonActionRunsAsTheCommand()
    {
        var state = new SimState { Enemies = { Poisoned(id: 0, hp: 33, stacks: 3) } };
        var after = After(state, Play(Card("Outbreak", SimCardType.Skill), target: Who.None, plays: 1, new TriggerPoisonAction())).Single();
        Assert.Equal(30, after.Enemy(id: 0)!.Hp);
        Assert.Equal(2, after.Enemy(id: 0)!.PoisonStacks);
    }

    [Fact]
    public void ADeadPlayersAccelerantAddsNoTick()
    {
        // TriggerCount sums the living opponents' Accelerant (Where(c => c.IsAlive)): a teammate who died adds none.
        var state = new SimState { Enemies = { Poisoned(id: 0, hp: 50, stacks: 0) } };
        state.Teammates.Add(new SimPlayer { Hp = 0, Died = true });
        state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Accelerant, amount: 2);
        var after = After(state, Outbreak(poison: 5)).Single();
        Assert.Equal(45, after.Enemy(id: 0)!.Hp);
        Assert.Equal(4, after.Enemy(id: 0)!.PoisonStacks);
    }
}
