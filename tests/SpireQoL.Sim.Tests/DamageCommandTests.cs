using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's damage that isn't an attack (CreatureCmd.Damage: DamageAction): its amount through the game's damage math unless the adapter read it final
/// (DamageSpec.Fixed), and its result's WasTargetKilled (SimTest.AttackKilled), as an attack's hit records it.
/// </summary>
public class DamageCommandTests
{
    private static SimState Board(int enemyHp)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: enemyHp), Enemy(id: 1, hp: 30) } }; // the second keeps the fight going
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Vulnerable, amount: 2);
        return state;
    }

    private static SimScript Damaging(DamageSpec damage, params SimAction[] more) =>
        Play(Card("Smite", SimCardType.Skill), target: 0, plays: 1, new SimAction[] { new DamageAction(damage) }.Concat(more).ToArray());

    [Theory]
    [InlineData(false, 35)]
    [InlineData(true, 40)]
    public void ItsDamageGoesThroughTheGamesMathUnlessItsFinal(bool final, int hpLeft)
    {
        // A powered damage at a Vulnerable enemy: 10 × 1.5 through Hook.ModifyDamage; one the adapter read final (its own numbers) stays 10.
        var after = Assert.Single(After(Board(enemyHp: 50), Damaging(new DamageSpec(Base: 10, SimProps.Move) { Fixed = final })));
        Assert.Equal(hpLeft, after.Enemy(id: 0)!.Hp);
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(16, false)]
    public void ItsResultSaysWhetherItKilled(int enemyHp, bool killed)
    {
        // Its DamageResult's WasTargetKilled, read by what the card does after it (a card's own test of it): 15 at 15 HP kills, at 16 it doesn't.
        var reward = new WhenAction(new AttackKilledCondition(), new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 2) });
        var state = Board(enemyHp);
        var after = Assert.Single(After(state, Damaging(new DamageSpec(Base: 10, SimProps.Move), reward)));
        Assert.Equal(killed, !after.Enemy(id: 0)!.Alive);
        Assert.Equal(state.You.Energy + (killed ? 2 : 0), after.You.Energy);
    }
}
