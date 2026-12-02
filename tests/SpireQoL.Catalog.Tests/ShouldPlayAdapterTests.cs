using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// I Am Invincible playing itself off the top of your draw pile carries its card where a listener answers Hook.ShouldPlay (decision #476), read from the
/// game's own objects (GameFight): Smoggy on you afflicts your Skills with Smog as you play one, I Am Invincible among them, and its ShouldPlay then keeps it
/// from playing as your turn ends. The prediction was unknown there, the card's type not held.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ShouldPlayAdapterTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IAmInvincibleOnTopDoesntPlayOnceYourSkillPutSmogOnIt(bool smoggy)
    {
        var fight = new GameFight();
        var defend = fight.Add<DefendIronclad>();
        fight.Add<IAmInvincible>(PileType.Draw);
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        if (smoggy) ModelDb.Power<SmoggyPower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 1);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(defend, fight.Me, fight.Combat, ids, targetId: Who.None);
        var outcome = SimEngine.Run(start, play);
        Assert.Empty(outcome.UnmodelledReasons);
        // Defend's 5 alone with Smog on I Am Invincible; its 10 on top without Smoggy.
        Assert.All(outcome.Branches, branch => Assert.Equal(smoggy ? 5 : 15, branch.BlockAtEnemyTurn));
    }
}
