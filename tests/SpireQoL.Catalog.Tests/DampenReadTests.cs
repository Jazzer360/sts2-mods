using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Dampen's own data as the adapter reads it (decision #723): its dictionary of the cards it took the upgrades off, by its count, and each card of it
/// in your hand under its hand id, so the simulation can tell whether the card being played is one it gives the upgrades back to as it goes.
/// </summary>
[Collection(GameFightCollection.Name)]
public class DampenReadTests
{
    [Fact]
    public void ItsDowngradedCardsAreReadByCountAndEachInYourHandByItsId()
    {
        var gameFight = new GameFight();
        var downgradedInHand = gameFight.Add<StrikeIronclad>();
        var plainInHand = gameFight.Add<StrikeIronclad>();
        var downgradedInDrawPile = gameFight.Add<DefendIronclad>(PileType.Draw);
        var dampen = (DampenPower)ModelDb.Power<DampenPower>().ToMutable();
        dampen.ApplyInternal(gameFight.Me.Creature, amount: 1);
        // DampenPower.Data.downgradedCardsToOldUpgradeLevels, as its AfterApplied fills it (each card and the upgrade level it had).
        var data = typeof(PowerModel).GetField("_internalData", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dampen)!;
        var downgraded = (Dictionary<CardModel, int>)data.GetType().GetField("downgradedCardsToOldUpgradeLevels", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(data)!;
        downgraded.Add(downgradedInHand, 1);
        downgraded.Add(downgradedInDrawPile, 1);

        var fields = SimReaders.Fields(gameFight.Me.Creature.Powers);
        const string Data = "downgradedCardsToOldUpgradeLevels";
        Assert.Equal(2, fields[SimKeys.OwnDataCount(PowerId.Dampen.Name, Data)]);
        Assert.Equal(1, fields[SimKeys.PerHandCard(PowerId.Dampen.Name, Data, SimAdapter.HandId(downgradedInHand))]);
        Assert.Equal(0, fields[SimKeys.PerHandCard(PowerId.Dampen.Name, Data, SimAdapter.HandId(plainInHand))]);
        Assert.Equal(0, fields[SimKeys.PerHandCard(PowerId.Dampen.Name, Data, SimAdapter.HandId(downgradedInDrawPile))]);
    }
}
