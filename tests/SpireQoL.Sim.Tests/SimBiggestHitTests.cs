using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Mighty Wings (decompile v0.113.1), read from its code: a powered attack hit of yours or Osty's whose DamageResult.TotalDamage (blocked plus
/// unblocked; unblocked stops at the HP the enemy had) is at least 30 gives 2 Strength (HookFact.HitTotal). Another enemy stays alive in each
/// board, so the fight doesn't end before the hit's hooks run.
/// </summary>
public class SimBiggestHitTests
{
    private static SimState Board(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.Enemies.AddRange(enemies);
        state.You.Relics = state.You.Relics.With(RelicId.MightyWings, 0);
        return state;
    }

    private static int[] StrengthAfter(SimState state, SimScript play) =>
        SimEngine.Run(state, play).Branches.Select(branch => branch.You.Powers[PowerId.Strength]).Order().ToArray();

    [Fact]
    public void BlockCountsTowardTheHit()
    {
        // 32 into 12 block and 50 HP: 12 blocked plus 20 lost, 32 dealt.
        var state = Board(Enemy(id: 1, hp: 50, block: 12));
        Assert.Equal(new[] { 2 }, StrengthAfter(state, Play(Card("Bludgeon"), target: 1, plays: 1, Attack(baseDamage: 32))));
    }

    [Fact]
    public void OverkillDoesnt()
    {
        // 32 into 20 HP and no block: 20 dealt, not enough.
        var state = Board(Enemy(id: 1, hp: 20), Enemy(id: 2, hp: 50));
        Assert.Equal(new[] { 0 }, StrengthAfter(state, Play(Card("Bludgeon"), target: 1, plays: 1, Attack(baseDamage: 32))));
    }

    [Fact]
    public void ARandomHitGivesItOnlyWhereItLandsOnEnough()
    {
        // 30 at a random enemy: 30 on the 50-HP one, 10 on the 10-HP one.
        var state = Board(Enemy(id: 1, hp: 50), Enemy(id: 2, hp: 10));
        Assert.Equal(new[] { 0, 2 }, StrengthAfter(state, Play(Card("Sword Boomerang"), target: Who.None, plays: 1, Attack(baseDamage: 30, mode: SimPlay.Target.Random))));
    }
}
