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
        // listening (you're killed only once the enemy's damage is over), gives the living teammate its energy, and again for your own death (v0.115.0:
        // every death not held back, told before a dead creature's powers come off: CreatureCmd.Kill). A second enemy keeps the fight going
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
        Assert.Equal(2, after.Teammates[0].Energy);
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
        // comes (its attack stops once it's dead). The orders of their HPs are one (decision #580): the five sets of four of 17 to 21.
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Thorns = 5;
        state.Enemies.Add(Parasite(hp: 3, hits: [4, 4]));
        var outcome = SimEngine.Run(state);
        Assert.Equal(5, outcome.Branches.Count);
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
        state.Teammates.Add(new SimPlayer { Hp = 40, Plating = 6 }.WithBeaconOfHope());
        Assert.Equal(10, SimEngine.Run(state).TakenMax);
    }

    [Fact]
    public void ADeadYouOnTheBoardGainsNoBlockFromYourRelics()
    {
        // Dead on the board while your teammate plays on (2.0.1's report: Ripple Basin's 4 block forecast at your turn's end, the game's 0): the game
        // put you out at your death (Player.DeactivateHooks: IsActiveForHooks false, which the adapter reads as SimPlayer.HooksDeactivated), so
        // your relics hear no turn's end. With your hooks on, the same board gives Ripple Basin's 4.
        static int BlockGained(bool hooksOff)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, TeammateHits = new() { new List<int>() } } } };
            state.You.Hp = 0;
            state.You.HooksDeactivated = hooksOff;
            state.Teammates.Add(new SimPlayer { Hp = 40 });
            ArtOfWarRippleBasinParityTests.WithRippleBasin(state, owner: Who.You);
            return Assert.Single(SimEngine.Run(state).Branches).You.Block;
        }
        Assert.Equal(0, BlockGained(hooksOff: true));
        Assert.Equal(4, BlockGained(hooksOff: false));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCreaturesADeathInsideAnEnemysHitAddsJoinBeforeTheHitOnTheNextPlayer(bool main)
    {
        // The Phrog Parasite's hit lands on you, then on your teammate (one CreatureCmd.Damage of every living player). Your Thorns kills it inside
        // the hit on you, and InfestedPower.AfterDeath adds its four Wrigglers there (CreatureCmd.Add inside CreatureCmd.Kill). The hit goes on to
        // your teammate with the fight still on, so their Self-Forming Clay hears the HP they lose and its power lands (PowerCmd.Apply returns only
        // once the fight is ending, which it isn't with the Wrigglers in it). On main the Parasite's Infested goes as it dies (CreatureCmd.Kill), so
        // only the Wrigglers keep the fight going; on beta it stays to the move's end and holds the fight open too.
        var state = new SimState { TurnNumber = 1 };
        if (main) state.MainRules |= MainRule.PowersGoAtDeath;
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Thorns = 5;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0 });
        state.Teammates[0].Relics = state.Teammates[0].Relics.With(RelicId.SelfFormingClay, 0);
        var parasite = Parasite(hp: 3, hits: [4]);
        parasite.TeammateHits = new() { new List<int> { 4 } };
        state.Enemies.Add(parasite);
        var outcome = SimEngine.Run(state);
        Assert.Equal(5, outcome.Branches.Count); // the five sets of the Wrigglers' HPs (decision #580)
        Assert.All(outcome.Branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(4, branch.Enemies.Count(enemy => enemy.Alive));
            Assert.Equal(36, branch.Teammates[0].Hp);
            Assert.True(branch.Teammates[0].Powers.Has(PowerId.SelfFormingClay));
        });
    }

    [Fact]
    public void AStoppedMovesPlaceCantBeChangedOnceKept()
    {
        // The branches that go on from a stopped move share its place (SimState.MoveStoppedAt): every part of it is read-only, so nothing a branch
        // does can change where another goes on from or what the move asked as it started. The attack it stopped inside (decision #773) is a record of
        // values set as it's made: a monster's attack has no card. Its steps (decision #935) are the enemy's own list, which nothing changes.
        foreach (var property in typeof(MovePlace).GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
        {
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            Assert.True(type.IsPrimitive || type == typeof(System.Collections.Immutable.ImmutableArray<int>) || type == typeof(IReadOnlyDictionary<WhenAction, bool?>)
                || type == typeof(AttackInfo) || type == typeof(IReadOnlyList<SimAction>) || property.Name == "EqualityContract", $"MovePlace.{property.Name} is a {type.Name}");
        }
        foreach (var property in typeof(AttackInfo).GetProperties().Where(property => property.Name != "EqualityContract"))
            Assert.True(property.SetMethod == null || property.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)),
                $"AttackInfo.{property.Name} can be set once it's made");
        var asked = new Dictionary<WhenAction, bool?>(ReferenceEqualityComparer.Instance) { [new WhenAction(Condition: null!, Then: Array.Empty<SimAction>())] = true };
        Assert.IsNotType<Dictionary<WhenAction, bool?>>(MovePlace.Frozen(asked));
        Assert.Null(MovePlace.Frozen(asked: null));
    }

    [Fact]
    public void WhatADeathInsideAnEnemysHitSetsOffRunsBeforeTheHitOnTheNextPlayer()
    {
        // The enemy's hit lands on you, then on your teammate (one CreatureCmd.Damage of every living player, each target's damage worked out as its
        // turn comes). Your Thorns breaks its 3 block (HandDrill.AfterBlockBroken: Vulnerable on it), Sleight of Flesh hears that debuff and deals its
        // 10: the enemy dies inside the hit on you. On main its powers go as it dies (CreatureCmd.Kill), its Strength with them, so the hit on your
        // teammate is 6, not 9; on beta they stay to its move's end.
        static int TeammateTaken(bool main)
        {
            var state = new SimState { TurnNumber = 1 };
            if (main) state.MainRules |= MainRule.PowersGoAtDeath;
            state.You.Hp = 50;
            state.You.MaxHp = 70;
            state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 5).With(PowerId.SleightOfFlesh, amount: 10);
            state.You.Relics = state.You.Relics.With(RelicId.HandDrill, 0);
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0 });
            state.Enemies.Add(new SimEnemy
            {
                Id = 0, Name = "E0", Hp = 12, Hits = new() { 9 }, Intent = new List<IntentHit> { new(Base: 6) }, IntendsToAttack = true,
                TeammateHits = new() { new List<int> { 9 } }, Powers = PowerSet.Empty.With(PowerId.Strength, amount: 3),
                Move = new SimAction[] { new MoveBlockAction(Amount: 3, To: new[] { 0 }), new MoveAttackAction(FirstHit: 0, Hits: 1) },
            });
            state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 30 });
            var after = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(after.Unmodelled);
            Assert.False(after.Enemy(id: 0)!.Alive);
            Assert.Equal(9, after.You.Taken);
            return 40 - after.Teammates[0].Hp;
        }
        Assert.Equal(9, TeammateTaken(main: false));
        Assert.Equal(6, TeammateTaken(main: true));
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
