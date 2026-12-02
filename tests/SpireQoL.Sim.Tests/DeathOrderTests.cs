using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The deaths a damage causes are taken at the end of that damage, in the game's order (CreatureCmd.Damage kills the creatures its results loop found
/// dead, in the results' order, then CreatureCmd.Kill runs Hook.AfterDeath for each: both branches). A damage another one sets off (Thorns, Flame
/// Barrier or Reflect hitting back, a death's) is a command of its own: its kills are told as it ends, before the deaths of the damage it came from.
/// What a death in the enemies' turn sets off (a creature it adds, a card event) runs before the next enemy moves. A dead player takes no part in
/// what their side does while another lives.
/// </summary>
public class DeathOrderTests
{
    private static SimEnemy Attacker(int id, int hp, int hit, int teammates) => new()
    {
        Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true,
        TeammateHits = Enumerable.Range(0, teammates).Select(_ => new List<int> { hit }).ToList(),
    };

    [Fact]
    public void AHitBackKillTellsItsDeathBeforeThePlayersTheHitKilled()
    {
        // The enemy's hit lands on you, then on your teammate (one CreatureCmd.Damage of every living player). It kills you (5 HP); your teammate's
        // Thorns kills the 3-HP enemy before their result (its own command, killing it as it ends). The enemy's death comes first: your Compost, still
        // listening (you're killed only once the enemy's damage is over), gives the living teammate its energy. A second enemy keeps the fight going
        // (PlayerCmd.GainEnergy gives nothing once the fight is ending).
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 5;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(PowerId.Compost, amount: 1);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0, Energy = 0 });
        state.Teammates[0].Thorns = 5;
        state.Enemies.Add(Attacker(id: 0, hp: 3, hit: 10, teammates: 1));
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 30 });
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.You.Died);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(1, after.Teammates[0].Energy);
    }

    private static SimEnemy Parasite(int hp, params int[] hits) => new()
    {
        Id = 0, Name = "Phrog Parasite", Hp = hp, Hits = hits.ToList(), IntendsToAttack = hits.Length > 0, Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1),
        Spawns = Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 17, 18, 19, 20, 21 }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true }).ToList(),
    };

    [Fact]
    public void AnInfestedEnemyYourThornsKillsInItsMoveBringsItsWrigglersIn()
    {
        // InfestedPower.AfterDeath adds four Wrigglers as its owner dies (CreatureCmd.Add inside CreatureCmd.Kill), whoever kills it and whenever: your
        // Thorns killing the Phrog Parasite during its attack keeps the fight going with them (each its HP, a branch per order). Its second hit never
        // comes (its attack stops once it's dead).
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Thorns = 5;
        state.Enemies.Add(Parasite(hp: 3, hits: [4, 4]));
        var outcome = SimEngine.Run(state);
        Assert.Equal(120, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.False(branch.HasPending);
            Assert.Equal(4, branch.Enemies.Count(enemy => enemy.Alive));
            Assert.Equal(4, branch.You.Taken);
        });
    }

    [Fact]
    public void ADeadYouTakesNoBlockFromATeammatesBeaconOfHope()
    {
        // BeaconOfHopePower.AfterBlockGained shares with the other players taking part: dead while your teammate lives, you're out of the fight
        // (decision #456), so their Plating's 6 gives you none, and what Incoming Damage counts on you is the enemy's 10 whole.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 }, TeammateHits = new() { new List<int> { 10 } } } } };
        state.You.Hp = 0;
        state.You.Died = true;
        state.You.DeathTold = true;
        state.You.HooksDeactivated = true;
        state.Teammates.Add(new SimPlayer { Hp = 40, Plating = 6, BeaconOfHope = true });
        Assert.Equal(10, SimEngine.Run(state).TakenMax);
    }

    private static SimPlay AttackOnEveryEnemy(int damage, params int[] targets)
    {
        var play = new SimPlay { Name = "Cleave", IsAttack = true, HitTarget = SimPlay.Target.All, TargetId = targets[0], Hits = 1,
            Card = new SimCardPlay(new SimCard("Cleave", SimCardType.Attack) { Energy = 1 }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        foreach (var target in targets) play.HitDamage[target] = damage;
        return play;
    }

    [Fact]
    public void AnEnemyAnOuterDamageKilledDiesAsThatDamageEndsNotAsADamageItSetOffEnds()
    {
        // One CreatureCmd.Damage of every enemy: the first enemy dies to it, then the second's Thorns hits you back (its BeforeDamageReceived), your
        // Inferno hits every enemy for that (a damage of its own, inside the attack's), and the third takes the attack's 10. The first's death comes as
        // the attack's damage ends, after every target's result: Crab Rage's 99 block comes after the third's 10, not before it (the Inferno damage's
        // end isn't the attack's).
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(PowerId.Inferno, amount: 5);
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 1 });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 50, Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 3) });
        state.Enemies.Add(new SimEnemy { Id = 2, Name = "E2", Hp = 50, Powers = PowerSet.Empty.With(PowerId.CrabRage, amount: 1) });
        var after = Assert.Single(SimEngine.Run(state, AttackOnEveryEnemy(damage: 10, targets: [0, 1, 2])).Branches);
        Assert.Null(after.Unmodelled);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(50 - 5 - 10, after.Enemy(id: 1)!.Hp);
        Assert.Equal(50 - 5 - 10, after.Enemy(id: 2)!.Hp);
        Assert.Equal(99, after.Enemy(id: 2)!.Block);
    }

    [Fact]
    public void AHitBacksChainThatKillsTheAttackerEndsItsAttack()
    {
        // The enemy's move gains it 3 block, then attacks three times. Its first hit: your Thorns breaks the block (HandDrill.AfterBlockBroken: Vulnerable
        // on it, applied by you, told as it lands), and Sleight of Flesh hears that debuff (AfterPowerAmountChanged, inside the Thorns damage) and deals
        // its 10: the enemy dies inside its first hit, so its other two never come.
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 5).With(PowerId.SleightOfFlesh, amount: 10);
        state.You.Relics = state.You.Relics.With(RelicId.HandDrill, 0);
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "E0", Hp = 12, Hits = new() { 4, 4, 4 }, IntendsToAttack = true,
            Move = new SimAction[] { new MoveBlockAction(Amount: 3, To: new[] { 0 }), new MoveAttackAction(FirstHit: 0, Hits: 3) },
        });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 30 });
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(after.Unmodelled);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(4, after.You.Taken);
    }
}
