using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The poison preview read from PoisonPower.CalculateTotalDamageNextTurn's code (decision #562: a sum over its ticks, each Hook.ModifyDamage, read by the
/// program reader as a value and worked out by Poison's read model: ReadModel.Number) gives what the engine's hand-written preview gave (decision #558,
/// kept here as the reference): on generated boards with poison on enemies and players, Accelerant on either side, dead creatures, and the damage
/// modifiers a tick goes through (Intangible's cap; Vulnerable, which an unpowered tick doesn't take).
/// </summary>
public class PoisonPreviewParityTests
{
    /// <summary>The engine's preview as decision #558 wrote it: each of TriggerCount's ticks through the damage pipeline, the decimals summed, cast once.</summary>
    private static int HandWritten(SimState state, int creature)
    {
        if (Who.IsEnemy(creature) && state.Enemy(creature) is not { Alive: true }) return 0;
        var stacks = SimEngine.PowersOf(state, creature)[PowerId.Poison];
        if (stacks <= 0) return 0;
        var ticks = Math.Min(stacks, 1 + SimEngine.OpponentsPowerAmount(state, creature, PowerId.Accelerant));
        var damage = new DamageCtx(Dealer: null, creature, SimProps.Unblockable | SimProps.Unpowered, Card: null, Play: null);
        var total = 0m;
        for (var i = 0; i < ticks; i++) total += SimEngine.ModifyDamage(state, stacks - i, damage, captured: null, modifiers: null);
        return (int)total;
    }

    private static PowerSet Modified(Random random, PowerSet powers)
    {
        if (random.Next(5) == 0) powers = powers.With(PowerId.Intangible, amount: random.Next(1, 3));
        if (random.Next(4) == 0) powers = powers.With(PowerId.Vulnerable, amount: random.Next(1, 4));
        if (random.Next(3) == 0) powers = powers.With(PowerId.Poison, amount: random.Next(1, 15));
        return powers;
    }

    [Fact]
    public void ThePreviewReadFromItsCodeIsTheHandWrittenOnes()
    {
        var random = new Random(562);
        var compared = 0;
        for (var board = 0; board < 400; board++)
        {
            var state = new SimState();
            var enemies = random.Next(1, 4);
            for (var id = 0; id < enemies; id++)
            {
                var enemy = new SimEnemy { Id = id, Name = $"E{id}", Hp = random.Next(3) == 0 ? 0 : random.Next(5, 60) };
                enemy.Powers = Modified(random, enemy.Powers);
                if (random.Next(5) == 0) enemy.Powers = enemy.Powers.With(PowerId.Accelerant, amount: random.Next(1, 3));
                state.Enemies.Add(enemy);
            }
            state.You.Powers = Modified(random, state.You.Powers);
            if (random.Next(2) == 0) state.You.Powers = state.You.Powers.With(PowerId.Accelerant, amount: random.Next(1, 4));
            if (random.Next(3) == 0)
            {
                var teammate = new SimPlayer { Hp = random.Next(4) == 0 ? 0 : 40, HandCount = -1 };
                teammate.Powers = Modified(random, teammate.Powers);
                if (random.Next(2) == 0) teammate.Powers = teammate.Powers.With(PowerId.Accelerant, amount: random.Next(1, 3));
                state.Teammates.Add(teammate);
            }
            foreach (var creature in state.Enemies.Select(enemy => enemy.Id).Concat(state.PlayerIds))
            {
                var read = SimEngine.PoisonPreview(state, creature);
                Assert.True(read == HandWritten(state, creature), $"board {board}, creature {creature}: read {read}, hand-written {HandWritten(state, creature)}");
                if (read > 0) compared++;
            }
        }
        Assert.True(compared > 200, $"{compared} previews above 0 compared");
    }
}
