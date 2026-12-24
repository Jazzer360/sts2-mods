using HarmonyLib;
using SpireQoL.Features;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #602: the card rule check's postfix on Hook.ModifyCardBeingAddedToDeck (which models changed a card as it joined your deck) is patched
/// as the draw pile's is (decision #382), by the first of Event Reminders and Reward Tags to apply, and again by the next when that one's patches
/// are undone. In the game fights' collection, which runs alone: nothing calls the game's method while it's patched.
/// </summary>
[Collection(GameFightCollection.Name)]
public class CardAddModifiersPatchTests
{
    private const string Failing = "spireqol-test.card-add.fails";
    private const string Applying = "spireqol-test.card-add.applies";
    private const string AlsoApplying = "spireqol-test.card-add.also-applies";

    private static List<string> Owners(System.Reflection.MethodBase method) =>
        (Harmony.GetPatchInfo(method)?.Postfixes ?? Enumerable.Empty<Patch>())
        .Where(patch => patch.PatchMethod.DeclaringType == typeof(CardAddModifiers))
        .Select(patch => patch.owner).ToList();

    [Fact]
    public void TheHookIsPatchedOnceAndAgainWhenTheFirstOnesApplyIsUndone()
    {
        var hook = CardAddModifiers.HookMethod;
        Assert.NotNull(hook);
        Assert.False(CardAddModifiers.IsPatched(hook));
        try
        {
            var failing = new Harmony(Failing);
            CardAddModifiers.Patch(failing);
            Assert.Equal(new[] { Failing }, Owners(hook!));
            failing.UnpatchAll(Failing);
            Assert.False(CardAddModifiers.IsPatched(hook));

            CardAddModifiers.Patch(new Harmony(Applying));
            CardAddModifiers.Patch(new Harmony(AlsoApplying));
            Assert.Equal(new[] { Applying }, Owners(hook!));
        }
        finally
        {
            foreach (var id in new[] { Failing, Applying, AlsoApplying }) new Harmony(id).UnpatchAll(id);
        }
        Assert.False(CardAddModifiers.IsPatched(hook));
    }

    [Fact]
    public void TheCardThatJoinsNamesTheModelsThatChangedIt()
    {
        // Frozen Egg upgrades a Power joining your deck (its clone: TryModifyCardBeingAddedToDeck); an Attack joins as it came.
        var fight = new GameFight();
        var egg = MegaCrit.Sts2.Core.Models.ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.FrozenEgg>().ToMutable();
        fight.Me.AddRelicInternal(egg);
        var power = fight.Combat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Inflame>(fight.Me);
        var attack = fight.Combat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Bash>(fight.Me);
        Assert.Null(CardAddModifiers.Of(attack));
        try
        {
            CardAddModifiers.Patch(new Harmony(Applying));
            var joined = MegaCrit.Sts2.Core.Hooks.Hook.ModifyCardBeingAddedToDeck(fight.Run, power, out _);
            Assert.NotSame(power, joined);
            Assert.Equal(new MegaCrit.Sts2.Core.Models.AbstractModel[] { egg }, CardAddModifiers.Of(joined)!.ChangedBy);
            Assert.Equal((Predicted: true, Changed: true), RunReminders.JoiningWith(egg, joined));
            var asItCame = MegaCrit.Sts2.Core.Hooks.Hook.ModifyCardBeingAddedToDeck(fight.Run, attack, out _);
            Assert.Same(attack, asItCame);
            Assert.Empty(CardAddModifiers.Of(attack)!.ChangedBy);
            Assert.Equal((Predicted: false, Changed: false), RunReminders.JoiningWith(egg, attack));
        }
        finally
        {
            new Harmony(Applying).UnpatchAll(Applying);
        }
    }

    [Fact]
    public void ACardAnEggUpgradedAsItWasOfferedIsOneItDoesNotChangeAsItJoins()
    {
        // A dev review (five reports: Flak Cannon, Meteor Strike, Momentum Strike, Claw, Go for the Eyes; and six from players with Toxic and Frozen Egg):
        // an egg upgrades a reward's cards as they're offered (TryModifyCardRewardOptionsLate), and its TryModifyCardBeingAddedToDeck passes a card
        // already upgraded (CurrentUpgradeLevel >= 1), so the card joins as it came. The check asked the rule of the card before any upgrade.
        var fight = new GameFight();
        var egg = MegaCrit.Sts2.Core.Models.ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.MoltenEgg>().ToMutable();
        fight.Me.AddRelicInternal(egg);
        var offered = new List<MegaCrit.Sts2.Core.Entities.Cards.CardCreationResult> { new(fight.Run.CreateCard<MegaCrit.Sts2.Core.Models.Cards.FlakCannon>(fight.Me)) };
        MegaCrit.Sts2.Core.Helpers.Models.EggRelicHelper.UpgradeValidCards(offered, MegaCrit.Sts2.Core.Entities.Cards.CardType.Attack, egg);
        var taken = offered[0].Card;
        Assert.True(taken.IsUpgraded);
        try
        {
            CardAddModifiers.Patch(new Harmony(Applying));
            var joined = MegaCrit.Sts2.Core.Hooks.Hook.ModifyCardBeingAddedToDeck(fight.Run, taken, out _);
            Assert.Equal((Predicted: false, Changed: false), RunReminders.JoiningWith(egg, joined));
        }
        finally
        {
            new Harmony(Applying).UnpatchAll(Applying);
        }
    }
}
