using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A dev review of the owner's multiplayer run: Thieving Hopper's Flutter showed 5 on its intent and landed 12. PowerCmd.Apply scales a power with
/// ShouldScaleInMultiplayer on an enemy in a fight of more than one player (GetScaledAmountForMultiplayer); Intent Details shows the amount it lands.
/// </summary>
[Collection(GameFightCollection.Name)]
public class MovePowerScalingTests
{
    private static decimal? Flutter(int teammates)
    {
        var fight = new GameFight(teammates);
        var hopper = fight.Combat.CreateCreature(ModelDb.Monster<ThievingHopper>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(hopper);
        hopper.Monster!.SetUpForCombat();
        var move = hopper.Monster!.MoveStateMachine!.States.Values.OfType<MoveState>().Single(state => state.Id == "FLUTTER_MOVE");
        return MovePowers.Of(hopper.Monster, move).Single(applied => applied.Power == typeof(FlutterPower)).Amount;
    }

    [Fact]
    public void AMovesBuffIsShownAsItLandsForThePlayersInTheFight()
    {
        Assert.Equal(5m, Flutter(teammates: 0));
        var scaled = Flutter(teammates: 1);
        Assert.NotNull(scaled);
        Assert.True(scaled > 5m, $"two players: {scaled}");
    }

    /// <summary>The Ceremonial Beast's Stamp (PowerCmd.Apply&lt;PlowPower&gt;(ctx, base.Creature, PlowAmount, base.Creature, null)) in a fight of <paramref name="teammates"/> + 1 players.</summary>
    private static (decimal? Shown, decimal Landed) Plow(int teammates)
    {
        var fight = new GameFight(teammates);
        var beast = fight.Combat.CreateCreature(ModelDb.Monster<CeremonialBeast>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(beast);
        beast.Monster!.SetUpForCombat();
        var move = beast.Monster!.MoveStateMachine!.States.Values.OfType<MoveState>().Single(state => state.Id == "STAMP_MOVE");
        var shown = MovePowers.Of(beast.Monster, move).Single(applied => applied.Power == typeof(PlowPower)).Amount;
        // What PowerCmd.Apply lands on an enemy in a fight of more than one player (its ShouldScaleInMultiplayer, whatever the power's type).
        var plow = ModelDb.Power<PlowPower>();
        var given = MovePowers.Of(ModelDb.Monster<CeremonialBeast>(), move).Single(applied => applied.Power == typeof(PlowPower)).Amount!.Value;
        var landed = teammates == 0 ? given : plow.GetScaledAmountForMultiplayer(fight.Combat, beast, given, beast, cardSource: null);
        return (shown, landed);
    }

    [Fact]
    public void AMovesDebuffOnItsOwnMonsterIsShownAsItLandsForThePlayersInTheFight()
    {
        // Issue #635: Plow is a debuff the Stamp gives the Beast itself, and PowerCmd.Apply scales it there as it scales a buff: shown 150, landed 330.
        var alone = Plow(teammates: 0);
        Assert.Equal(alone.Landed, alone.Shown);
        var two = Plow(teammates: 1);
        Assert.True(two.Landed > alone.Landed, $"two players: {two.Landed}");
        Assert.Equal(two.Landed, two.Shown);
    }

    [Fact]
    public void EveryDebuffAMoveGivesItsOwnMonsterIsKnown()
    {
        // The moves whose debuff the change scales (read as given to base.Creature): every other debuff a move applies goes to its targets, the players.
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var monster in typeof(MonsterModel).Assembly.GetTypes().Where(type => typeof(MonsterModel).IsAssignableFrom(type) && !type.IsAbstract))
            foreach (var perform in SpireQoL.Procs.Programs.MonsterCode.Moves(monster))
                foreach (var call in MovePowers.CallsOf(perform))
                    if (call.OnItsOwnCreature && ModelDb.GetById<PowerModel>(ModelDb.GetId(call.Power)).Type == MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff)
                        found.Add($"{monster.Name}: {call.Power.Name}");
        Assert.Equal(new[] { "CeremonialBeast: PlowPower" }, found);
    }
}
