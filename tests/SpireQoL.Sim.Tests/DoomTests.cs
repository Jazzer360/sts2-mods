using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Doom's kill, read from its code (decision #310): DoomPower.BeforeSideTurnEnd (side != CombatSide.Player) and AfterSideTurnEnd (side !=
/// CombatSide.Enemy), each on ShouldDoomTrigger (the fight not ending, its owner taking part, alive, doomed: CurrentHp &lt;= Amount, and the first doomed
/// creature of its side), DoomKill(GetDoomedCreatures(side)): CreatureCmd.Kill of each creature of the side ending whose own Doom is at least its HP
/// (DoomPower.IsOwnerDoomed, ModelSpec.Tests), then Hook.AfterDiedToDoom told that list (Book Repair Knife's heal for each enemy whose death sets off
/// Fatal). End of Days' play runs the same kill over the hittable enemies after its Doom (KillEachAction).
/// </summary>
public class DoomTests
{
    private static SimEnemy Attacker(int id, int hp, int hit) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 60;
        state.You.MaxHp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static SimState AfterTheTurn(SimState state) => Assert.Single(SimEngine.Run(state).Branches);

    private static SimEnemy Doomed(SimEnemy enemy, int doom)
    {
        enemy.Powers = enemy.Powers.With(PowerId.Doom, amount: doom);
        return enemy;
    }

    [Fact]
    public void TheEnemiesTurnEndKillsTheDoomedAndSparesTheRest()
    {
        // Both attack first (Doom doesn't stop an attack); as their side's turn ends, E0 (10 HP, 12 Doom) dies and E1 (30 HP, 12 Doom) lives.
        var state = Fight(Doomed(Attacker(id: 0, hp: 10, hit: 6), doom: 12), Doomed(Attacker(id: 1, hp: 30, hit: 4), doom: 12));
        var after = AfterTheTurn(state);
        Assert.Equal(10, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.True(after.Enemy(id: 1)!.Alive);
        Assert.Null(after.Unmodelled);
        Assert.Null(after.UnmodelledAtTheirTurnEnd);
    }

    [Fact]
    public void DoomAtExactlyItsHpKills()
    {
        // IsOwnerDoomed: base.Owner.CurrentHp <= base.Amount: 12 HP under 12 Doom dies; 13 HP doesn't.
        Assert.False(AfterTheTurn(WithBystander(Fight(Doomed(Attacker(id: 0, hp: 12, hit: 1), doom: 12)))).Enemy(id: 0)!.Alive);
        Assert.True(AfterTheTurn(WithBystander(Fight(Doomed(Attacker(id: 0, hp: 13, hit: 1), doom: 12)))).Enemy(id: 0)!.Alive);
    }

    [Fact]
    public void KillingTheLastEnemyEndsTheFight()
    {
        var after = AfterTheTurn(Fight(Doomed(Attacker(id: 0, hp: 10, hit: 6), doom: 12)));
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.True(SimEngine.FightOver(after));
    }

    [Fact]
    public void TheFirstDoomedKillsEveryDoomedOfItsSideOnce()
    {
        // Each doomed enemy's Doom hears the turn's end; only the first doomed of the side acts (ShouldDoomTrigger), and its kill takes both: Book
        // Repair Knife is told once, with both, and heals 3 for each (54 after the hits, 60 after the heal).
        var state = WithBystander(Fight(Doomed(Attacker(id: 0, hp: 5, hit: 3), doom: 9), Doomed(Attacker(id: 1, hp: 7, hit: 3), doom: 9)));
        state.You.Relics = state.You.Relics.With(RelicId.BookRepairKnife, 0);
        var after = AfterTheTurn(state);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.False(after.Enemy(id: 1)!.Alive);
        Assert.Equal(60, after.You.Hp);
    }

    [Fact]
    public void BookRepairKnifeHealsOnlyForADeathThatSetsOffFatal()
    {
        // BookRepairKnife.AfterDiedToDoom counts the enemies whose every power answers ShouldOwnerDeathTriggerFatal true: a Minion's death doesn't
        // (MinionPower's false, as the adapter reads it: SimEnemy.DeathSetsOffFatal), so no heal; one whose answer can't be read is unknown.
        SimState Board(bool? fatal)
        {
            var state = WithBystander(Fight(Doomed(Attacker(id: 0, hp: 5, hit: 6), doom: 9)));
            state.Enemies[0].DeathSetsOffFatal = fatal;
            state.You.Relics = state.You.Relics.With(RelicId.BookRepairKnife, 0);
            return state;
        }
        Assert.Equal(57, AfterTheTurn(Board(fatal: true)).You.Hp);
        Assert.Equal(54, AfterTheTurn(Board(fatal: false)).You.Hp);
        var unknown = AfterTheTurn(Board(fatal: null));
        Assert.Contains(RelicId.BookRepairKnife.Name, unknown.UnmodelledAtTheirTurnEnd, StringComparison.Ordinal);
    }

    [Fact]
    public void EachDeathsHooksRunBeforeTheKillTellsItsList()
    {
        // DoomPower.DoomKill: CreatureCmd.Kill of each in turn, each running Hook.AfterDeath as it dies (Explosive's 10 to every living player),
        // then Hook.AfterDiedToDoom of the list (Book Repair Knife's 3). At full HP, 80 - 10 + 3 = 73; told first, the heal was lost to the cap
        // and the explosion left 70.
        var doomed = Doomed(new SimEnemy { Id = 0, Name = "E0", Hp = 5 }, doom: 9);
        doomed.Powers = doomed.Powers.With(PowerId.Explosive, amount: 10);
        var state = WithBystander(Fight(doomed));
        state.You.Hp = 80;
        state.You.Relics = state.You.Relics.With(RelicId.BookRepairKnife, 0);
        var after = AfterTheTurn(state);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(73, after.You.Hp);
    }

    [Fact]
    public void EndOfDaysRunsEachDeathsHooksBeforeTellingItsList()
    {
        // The same order in End of Days' play: its kill of E0 sets off Explosive's 10 before Book Repair Knife's 3.
        var exploding = Attacker(id: 0, hp: 20, hit: 6);
        exploding.Powers = exploding.Powers.With(PowerId.Explosive, amount: 10);
        var state = Fight(exploding, Attacker(id: 1, hp: 40, hit: 4));
        state.You.Hp = 80;
        state.You.Relics = state.You.Relics.With(RelicId.BookRepairKnife, 0);
        var play = Play(Card("EndOfDays", SimCardType.Skill), target: -1, plays: 1,
            new ApplyPowerAction(PowerId.Doom, Amount: 29) { To = ApplyPowerAction.Where.AllEnemies, Debuff = true },
            new KillEachAction(PowerId.Doom, "IsOwnerDoomed") { TellsDiedToDoom = true });
        var after = Assert.Single(After(state, play));
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.Equal(73, after.You.Hp);
    }

    [Fact]
    public void DoomOnYouKillsYouAsYourTurnEnds()
    {
        // DoomPower.AfterSideTurnEnd: side != CombatSide.Enemy, so a player's Doom (Neurosurge's) kills them as the players' side's turn ends, before
        // the enemy turn: 5 HP under 10 Doom.
        var state = Fight(Attacker(id: 0, hp: 40, hit: 6));
        state.You.Hp = 5;
        state.You.Powers = state.You.Powers.With(PowerId.Doom, amount: 10);
        var after = AfterTheTurn(state);
        Assert.True(after.You.Died);
    }

    [Fact]
    public void AnEnemysDoomWaitsForItsOwnSidesTurnEnd()
    {
        // As the players' side's turn ends, an enemy's Doom doesn't act (AfterSideTurnEnd: side != CombatSide.Enemy, but its owner doesn't take part):
        // the doomed enemy makes its attack, then dies as its own side's turn ends.
        var after = AfterTheTurn(WithBystander(Fight(Doomed(Attacker(id: 0, hp: 4, hit: 7), doom: 20))));
        Assert.Equal(7, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Alive);
    }

    /// <summary>You at 60 HP and a doomed teammate (4 HP, 10 Doom) whose Doom is the first doomed of the players' side, with an enemy that doesn't attack.</summary>
    private static SimState WithDoomedTeammate()
    {
        var state = Fight(new SimEnemy { Id = 0, Name = "E0", Hp = 40 });
        state.Teammates.Add(new SimPlayer { Hp = 4, MaxHp = 60, HandCount = 0 });
        state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Doom, amount: 10);
        return state;
    }

    [Fact]
    public void ADoomKillTakesADoomedOsty()
    {
        // DoomPower.AfterSideTurnEnd as the players' side ends: the teammate's Doom (a participant, doomed, the first doomed of CombatState.Allies) kills
        // each doomed creature of that side (GetDoomedCreatures(Allies): the players, then the pets), your Osty too (5 HP under 9 Doom). A pet isn't a
        // participant, so his own Doom never acts; he dies as CreatureCmd.Kill takes a pet (decision #621): his HP lost, his death, Die For You keeping
        // him in the fight. Before, the kill of a pet was unknown.
        var state = WithDoomedTeammate();
        state.You.WithOsty(hp: 5);
        state.You.OstyMaxHp = 5;
        state.You.OstyPowers = state.You.OstyPowers.With(PowerId.Doom, amount: 9);
        var after = AfterTheTurn(state);
        Assert.True(after.Teammates[0].Died);
        Assert.Equal(0, after.You.OstyHp);
        Assert.True(after.You.OstyShields);
        Assert.False(after.You.Died);
        Assert.Null(after.Unmodelled);
        Assert.Null(after.UnmodelledAtTheirTurnEnd);
        // 6 HP is more than his Doom: he lives.
        var spared = WithDoomedTeammate();
        spared.You.WithOsty(hp: 10);
        spared.You.OstyMaxHp = 10;
        spared.You.OstyPowers = spared.You.OstyPowers.With(PowerId.Doom, amount: 9);
        Assert.Equal(10, AfterTheTurn(spared).You.OstyHp);
    }

    [Fact]
    public void ADoomKillTakesADoomedWuppy()
    {
        // The same kill takes a doomed Wuppy (6 HP under 8 Doom): CreatureCmd.Kill of a pet, Creature.LoseHpInternal of all its HP, then its death.
        var state = WithDoomedTeammate();
        state.You.WithWuppy(hp: 6);
        state.You.WuppyPowers = state.You.WuppyPowers.With(PowerId.Doom, amount: 8);
        var after = AfterTheTurn(state);
        Assert.Equal(0, after.You.WuppyHp);
        Assert.False(after.You.Died);
        Assert.Null(after.Unmodelled);
        Assert.Null(after.UnmodelledAtTheirTurnEnd);
    }

    [Fact]
    public void BookRepairKnifeAsksReattachWhetherEverySegmentIsDead()
    {
        // (A segment kept dead makes the move its board sets, which these don't: KeptDeadTests has that. Only Fatal's answer is held here.)
        // ReattachPower.ShouldOwnerDeathTriggerFatal is AreAllOtherSegmentsDead(), read from its code and asked as Book Repair Knife's AfterDiedToDoom runs
        // (decision #622: SimEngine.DeathSetsOffFatal), after the kill: two doomed segments both die, so each one's other segments are dead and both
        // count (54 after the hits, 60 after 2 × 3). Where only one dies, the other segment lives: its death sets off no Fatal, and no heal.
        SimEnemy Segment(int id, int hp)
        {
            var segment = Doomed(Attacker(id, hp, hit: 3), doom: 9);
            segment.Powers = segment.Powers.With(PowerId.Reattach, amount: 25);
            segment.DeathSetsOffFatal = null; // the adapter's reading of a power whose answer isn't a constant
            return segment;
        }
        var both = Fight(Segment(id: 0, hp: 5), Segment(id: 1, hp: 7));
        both.You.Relics = both.You.Relics.With(RelicId.BookRepairKnife, 0);
        var after = AfterTheTurn(both);
        Assert.Equal(60, after.You.Hp);
        Assert.DoesNotContain("Fatal", after.UnmodelledAtTheirTurnEnd ?? "", StringComparison.Ordinal);
        var one = Fight(Segment(id: 0, hp: 5), Segment(id: 1, hp: 30));
        one.You.Relics = one.You.Relics.With(RelicId.BookRepairKnife, 0);
        var onlyOne = AfterTheTurn(one);
        Assert.False(onlyOne.Enemy(id: 0)!.Alive);
        Assert.Equal(54, onlyOne.You.Hp);
        Assert.DoesNotContain("Fatal", onlyOne.UnmodelledAtTheirTurnEnd ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void WhatADoomKillsDeathGivesComesBeforeTheNextKill()
    {
        // DoomPower.DoomKill awaits a CreatureCmd.Kill per doomed enemy: Gremlin Horn's energy for the first comes while the second keeps the fight going;
        // the second's kill wins it, and gives nothing more.
        var state = Fight(Attacker(id: 0, hp: 20, hit: 6), Attacker(id: 1, hp: 20, hit: 4));
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, amount: 0);
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Energy"] = 1;
        state.You.Energy = 2;
        var after = Assert.Single(After(state, Play(Card("EndOfDays", SimCardType.Skill), target: -1, plays: 1,
            new ApplyPowerAction(PowerId.Doom, Amount: 29) { To = ApplyPowerAction.Where.AllEnemies, Debuff = true },
            new KillEachAction(PowerId.Doom, "IsOwnerDoomed") { TellsDiedToDoom = true })));
        Assert.All(after.Enemies, enemy => Assert.False(enemy.Alive));
        Assert.Equal(3, after.You.Energy);
    }

    [Fact]
    public void EndOfDaysKillsEachHittableEnemyItsDoomTakes()
    {
        // EndOfDays.OnPlay: 29 Doom on each hittable enemy, then DoomPower.DoomKill(GetDoomedCreatures(HittableEnemies)): E0 (20 HP) dies at once,
        // E1 (40 HP) lives; Book Repair Knife heals 3 for the one.
        var state = Fight(Attacker(id: 0, hp: 20, hit: 6), Attacker(id: 1, hp: 40, hit: 4));
        state.You.Relics = state.You.Relics.With(RelicId.BookRepairKnife, 0);
        var play = Play(Card("EndOfDays", SimCardType.Skill), target: -1, plays: 1,
            new ApplyPowerAction(PowerId.Doom, Amount: 29) { To = ApplyPowerAction.Where.AllEnemies, Debuff = true },
            new KillEachAction(PowerId.Doom, "IsOwnerDoomed") { TellsDiedToDoom = true });
        var after = Assert.Single(After(state, play));
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.True(after.Enemy(id: 1)!.Alive);
        Assert.Equal(63, after.You.Hp);
        Assert.Null(after.Unmodelled);
    }
}
