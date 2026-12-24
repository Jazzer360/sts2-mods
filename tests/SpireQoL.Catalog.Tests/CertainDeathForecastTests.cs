using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The Intent Forecast past an enemy's certain death (decision #909), from the game's own monsters: what the others do once it's gone, by their own move
/// rules and their powers' AfterDeath.
/// </summary>
[Collection(GameFightCollection.Name)]
public class CertainDeathForecastTests
{
    private static Creature Enemy<T>(GameFight fight, string moveId, int hp) where T : MonsterModel
    {
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        creature.SetMaxHpInternal(60);
        creature.SetCurrentHpInternal(hp);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var move = (MoveState)monster.MoveStateMachine!.States[moveId];
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, move);
        monster.MoveStateMachine.ForceCurrentState(move);
        monster.MoveStateMachine.StateLog.Add(move);
        return creature;
    }

    private static void Give<T>(Creature creature, int amount) where T : PowerModel => ModelDb.Power<T>().ToMutable().ApplyInternal(creature, amount);

    /// <summary>The enemy's later turns: each move with what lands on you (nothing for a move with no hit known).</summary>
    private static string Turns(GameFight fight, Creature enemy)
    {
        var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
        var projection = SimEngine.Project(input.State, input.Turns, input.Rules, input.Joining);
        var id = input.Ids[enemy];
        return string.Join(" | ", projection.Shown(id).Select((turn, index) => string.Join(" or ", turn.Moves.Select(option =>
            $"{option.Move} {(projection.Of(index, id, option.Move) is { Lands: { } lands } ? string.Join("+", lands) : "?")}"))));
    }

    [Fact]
    public void TheLivingShieldSmashesOnceTheTurretsPoisonKillsIt()
    {
        // LivingShield's SHIELD_SLAM_BRANCH: SMASH_MOVE once GetAllyCount() is 0, its Strength each time.
        foreach (var (poison, expected) in new[] { (0, "SHIELD_SLAM_MOVE 6 | SHIELD_SLAM_MOVE 6 | SHIELD_SLAM_MOVE 6"), (9, "SMASH_MOVE 16 | SMASH_MOVE 19 | SMASH_MOVE 22") })
        {
            var fight = new GameFight();
            var shield = Enemy<LivingShield>(fight, "SHIELD_SLAM_MOVE", hp: 50);
            var turret = Enemy<TurretOperator>(fight, "UNLOAD_MOVE", hp: 9);
            if (poison > 0) Give<PoisonPower>(turret, poison);
            Assert.Equal(expected, Turns(fight, shield));
        }
    }

    [Fact]
    public void ACorpseSlugStunnedByAnothersDeathGoesOnFromItsStun()
    {
        // RavenousPower.AfterDeath: the slug is stunned for the enemy turn, with its amount in Strength on what it does after.
        foreach (var (poison, expected) in new[] { (0, "GLOMP_MOVE 8 | GOOP_MOVE  | WHIP_SLAP_MOVE 3+3"), (9, "WHIP_SLAP_MOVE 7+7 | GLOMP_MOVE 12 | GOOP_MOVE ") })
        {
            var fight = new GameFight();
            var slug = Enemy<CorpseSlug>(fight, "WHIP_SLAP_MOVE", hp: 25);
            var dying = Enemy<CorpseSlug>(fight, "GLOMP_MOVE", hp: 9);
            Give<RavenousPower>(slug, amount: 4);
            Give<RavenousPower>(dying, amount: 4);
            if (poison > 0) Give<PoisonPower>(dying, poison);
            Assert.Equal(expected, Turns(fight, slug));
        }
    }
}
