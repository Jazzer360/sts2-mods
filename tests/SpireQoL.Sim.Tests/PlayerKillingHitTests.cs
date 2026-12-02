using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// CreatureCmd.Damage's results loop tells AfterDamageReceived only `if (!result.WasTargetKilled || !originalTarget.IsDead)`, else the target is among
/// the killed (both branches), for a player as for an enemy (decision #402's rule): a hit that takes a player's HP to 0 isn't told to it, a death
/// Fairy in a Bottle or Lizard Tail holds back included (the player is at 0 until CreatureCmd.Kill heals them: decision #460). AfterDamageGiven is told.
/// </summary>
public class PlayerKillingHitTests
{
    private static SimState Board(int yourHp, int teammates)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = yourHp;
        state.You.MaxHp = 70;
        state.You.FlameBarrier = 4;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0 });
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "E0", Hp = 30, Hits = new() { 10 }, Intent = new List<IntentHit> { new(Base: 10) }, IntendsToAttack = true,
            TeammateHits = Enumerable.Range(0, teammates).Select(_ => new List<int> { 10 }).ToList(),
        });
        return state;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheHitThatKillsYouIsntToldToYourFlameBarrier(int teammates)
    {
        // Flame Barrier hits back in AfterDamageReceived: the 10 that kills you (5 HP) isn't told to it, alone or with a teammate alive.
        var after = Assert.Single(SimEngine.Run(Board(yourHp: 5, teammates)).Branches);
        Assert.True(after.You.Died);
        Assert.Equal(30, after.Enemy(id: 0)!.Hp);
        // One that leaves you alive is.
        var survived = Assert.Single(SimEngine.Run(Board(yourHp: 50, teammates)).Branches);
        Assert.Equal(26, survived.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AHitWhoseDeathIsHeldBackIsntToldEither()
    {
        // Fairy in a Bottle holds the death back, but the hit took you to 0 (WasTargetKilled, IsDead): no AfterDamageReceived, so no Flame Barrier.
        var state = Board(yourHp: 5, teammates: 0);
        state.You.Fairies = 1;
        state.You.FairyHeal = 20;
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.False(after.You.Died);
        Assert.Equal(20, after.You.Hp);
        Assert.Equal(30, after.Enemy(id: 0)!.Hp);
    }
}
