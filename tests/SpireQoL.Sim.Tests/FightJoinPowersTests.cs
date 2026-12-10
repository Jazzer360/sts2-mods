using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The fight's own listeners of Hook.AfterCreatureAddedToCombat (decision #695): a Dread act's dominion and the run's modifiers, on no creature, come after
/// every creature's listener in CombatState's order. The adapter reads what each gives an enemy joining (Kaiser Crab's dominion: Plating 7; Test Subject's
/// and Murderous: Strength 3; Ceremonial Beast's: Ritual 1; Vantom's: Slippery 1) as SimSpawn.JoinPowers, which land on the creature as it joins, applied by
/// no one, once the creatures' own listeners have run (SimEngine.AddedToCombat). Before, any such listener made what followed a creature joining unknown.
/// </summary>
public class FightJoinPowersTests
{
    private static SimPlay Strike(int target, int damage)
    {
        var play = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[target] = damage;
        return play;
    }

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies.AddRange(enemies);
        return state;
    }

    /// <summary>An Axebot at 4 HP whose Stock 2 adds the next Axebot (Stock 1, 90 HP) as it dies, joining with <paramref name="joinPowers"/>.</summary>
    private static SimEnemy Axebot(PowerSet? joinPowers) => new()
    {
        Id = 0, Name = "Axebot", Hp = 4, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 2),
        Spawns = new List<SimSpawn>
        {
            new("Axebot", new[] { 90 })
            {
                Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1), ReadAtAmount = 2,
                JoinPowers = joinPowers,
            },
        },
    };

    [Fact]
    public void ACreatureADeathAddsJoinsWithThePowersTheFightsOwnListenersGive()
    {
        // Kaiser Crab's dominion in a Dread act's fight: DominionModel.AfterCreatureAddedToCombat's AfterEnemiesEnteredCombat, PowerCmd.Apply<PlatingPower>
        // of 7 on the creature added; the enemies' turn's end then takes one off it (PlatingPower, read from its code): 6 after the turn.
        var branch = Assert.Single(SimEngine.Run(Fight(Axebot(PowerSet.Empty.With(PowerId.Plating, amount: 7))), Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        var next = branch.Enemy(id: 1)!;
        Assert.Equal((6, 1, 90), (next.Powers[PowerId.Plating], next.Powers[PowerId.Stock], next.Hp));
    }

    [Fact]
    public void TheFightsOwnPowersLandAfterTheCreaturesListenersAndAddToThem()
    {
        // Philosopher's Stone (a relic: a creature's listener, read from its code) gives the joining enemy 1 Strength; Murderous, a modifier of the run,
        // 3 more after it, applied by no one: 4.
        var axebot = Axebot(PowerSet.Empty.With(PowerId.Strength, amount: 3));
        axebot.Powers = axebot.Powers.With(PowerId.Strength, amount: 1); // the board's enemies have the stone's Strength already
        var state = Fight(axebot);
        state.You.Relics = state.You.Relics.With(RelicId.PhilosophersStone, 0);
        var branch = Assert.Single(SimEngine.Run(state, Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(4, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void ACreatureJoiningWithNoFightPowersJoinsAsItWas()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(Axebot(joinPowers: null)), Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(id: 1)!.Powers.Has(PowerId.Plating));
    }

    [Fact]
    public void ACreatureAMoveAddsJoinsWithThemToo()
    {
        // Fogmog's Illusion move adds an Eye with Teeth in the enemy turn (decision #376): Test Subject's dominion gives it 3 Strength as it joins; it
        // makes no move this turn.
        var eye = new SimSpawn("Eye with Teeth", new[] { 6 })
        {
            Monster = "EyeWithTeeth", Powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1), UniqueFromEarlier = true,
            JoinPowers = PowerSet.Empty.With(PowerId.Strength, amount: 3),
        };
        var fogmog = new SimEnemy { Id = 0, Name = "Fogmog", Monster = "Fogmog", Hp = 70, Move = new SimAction[] { new MoveSpawnAction(eye) } };
        var outcome = SimEngine.Run(Fight(fogmog));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(3, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void AFightListenerTheAdapterCantReadStillMakesTheJoiningUnknown()
    {
        // Waterfall Giant's dominion (its Explosive filtered by Minion, its amount by the encounter: not read): the adapter names it (SimSpawn.JoinUnread),
        // never the creature as it joined with no power.
        var axebot = Axebot(joinPowers: null);
        axebot.Spawns = axebot.Spawns!.Select(spawn => spawn with { JoinUnread = "WaterfallGiantDominion's AfterCreatureAddedToCombat isn't simulated" }).ToList();
        var branch = Assert.Single(SimEngine.Run(Fight(axebot), Strike(target: 0, damage: 6)).Branches);
        Assert.Equal("WaterfallGiantDominion's AfterCreatureAddedToCombat isn't simulated", branch.Unmodelled);
    }
}
