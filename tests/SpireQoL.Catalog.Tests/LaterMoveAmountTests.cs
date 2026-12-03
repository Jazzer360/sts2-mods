using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A later move's power amounts (Intent Forecast's corners: MovePowers.Of, now false) read from a number of the monster's own that a move before it
/// changes (decision #511). Aeonglass's Increasing Intensity applies IncreasingIntensityTotalStrength Strength (its base, 3, plus AdditionalStrength),
/// then AdditionalStrength++: the next one gives one more. Read now, the forecast's next Increasing Intensity showed this one's amount.
/// </summary>
[Collection(GameFightCollection.Name)]
public class LaterMoveAmountTests
{
    private static (Aeonglass Monster, Func<string, MoveState> Move) Aeonglass()
    {
        var fight = new GameFight();
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<Aeonglass>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var monster = (Aeonglass)creature.Monster!;
        monster.SetUpForCombat();
        return (monster, id => (MoveState)monster.MoveStateMachine!.States[id]);
    }

    private static decimal? StrengthOf(IEnumerable<MovePowers.Applied> powers) => Assert.Single(powers, applied => applied.Power == typeof(StrengthPower)).Amount;

    [Fact]
    public void AnAmountAMoveBeforeItChangesHasNoNumber()
    {
        var (monster, move) = Aeonglass();
        var intensity = move("INCREASING_INTENSITY_MOVE");
        // On screen Increasing Intensity, then Ebb and Eye Lasers: the forecast's next Increasing Intensity gives 4 in the game, not the 3 read now.
        Assert.Null(StrengthOf(MovePowers.Of(monster, intensity, now: false, before: new[] { intensity, move("EBB_MOVE"), move("EYE_LASERS_MOVE") })));
        // On screen Eye Lasers: nothing before it changes AdditionalStrength, so its 3 stands.
        Assert.Equal(3m, StrengthOf(MovePowers.Of(monster, intensity, now: false, before: new[] { move("EYE_LASERS_MOVE") })));
        // The move on screen (Intent Details) as before.
        Assert.Equal(3m, StrengthOf(MovePowers.Of(monster, intensity)));
        // Ebb's block is a constant: what Increasing Intensity changes doesn't touch it.
        Assert.Equal(33, MovePowers.BlockOf(monster, move("EBB_MOVE"), now: false, before: new[] { intensity }));
    }
}
