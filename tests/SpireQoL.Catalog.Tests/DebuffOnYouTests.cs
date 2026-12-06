using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's power application is a debuff by its class's type whoever it lands on (decision #495): PowerCmd.Apply tells Hook.AfterPowerAmountChanged's
/// listeners power.GetTypeForAmount(amount) (Sleight of Flesh's test), Artifact and Unsettling Lamp the same, and its tick skip tests power.Type, none of
/// them the target's side. Before, the translation marked a debuff only on enemies, so one on you (No Draw, Weak, Frail) reached them as a buff.
/// </summary>
[Collection(GameFightCollection.Name)]
public class DebuffOnYouTests
{
    private static IEnumerable<SimAction> Flattened(IEnumerable<SimAction> actions) =>
        actions.SelectMany(action => action is WhenAction guarded ? Flattened(guarded.Then).Prepend(action) : new[] { action });

    [Fact]
    public void EveryCardsApplicationToYouIsTypedByItsClass()
    {
        GameModels.EnsureLoaded();
        var debuffClasses = ModelDb.AllPowers.Where(power => power.Type == MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff).Select(power => power.GetType().Name).ToHashSet(StringComparer.Ordinal);
        var wrong = new List<string>();
        var debuffsOnYou = 0;
        foreach (var canon in ModelDb.AllCards)
        {
            var gameFight = new GameFight();
            var card = gameFight.Combat.CreateCard(canon, gameFight.Me);
            PileType.Hand.GetPile(gameFight.Me).AddInternal(card);
            var play = SimAdapter.Play(card, gameFight.Me, gameFight.Combat, new Dictionary<Creature, int>(), targetId: -1, plays: 1);
            foreach (var apply in Flattened(play.Body).OfType<ApplyPowerAction>().Where(apply => apply.To == ApplyPowerAction.Where.You))
            {
                // A temporary stat power lands as its stat (decision #620), typed by its own class (Hyperbeam's HyperbeamFocusDownPower is a debuff, and
                // so is the Focus loss it gives: FocusPower.GetTypeForAmount below 0).
                var debuffClass = debuffClasses.Contains((apply.Temporary ?? apply.Power).Name);
                if (debuffClass) debuffsOnYou++;
                if (apply.Debuff != debuffClass) wrong.Add($"{canon.GetType().Name}: {apply.Power.Name} on you marked {(apply.Debuff ? "a debuff" : "a buff")}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        // The cards that put a debuff on their owner (Battle Trance's and Bullet Time's No Draw among them) are some.
        Assert.True(debuffsOnYou > 0);
    }
}
