using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The free-card tag's energy saved shows only a cost you could know (decisions #54, #531): a cost change made while the card was masked (a free power
/// or Brilliant Scarf shows it as 0) that a roll could have made, which you couldn't see, hides it, whatever the change lasts. Snecko Oil rolls each card
/// in your hand with SetThisTurnOrUntilPlayed (SneckoOil.OnUse, both decompiles): not a change for the rest of the combat, so the look-alike rule alone
/// left it shown.
/// </summary>
[Collection(GameFightCollection.Name)]
public class FreeCardHiddenCostTests
{
    private static void FreeAttack(GameFight gameFight) =>
        ((PowerModel)ModelDb.Power<FreeAttackPower>().ToMutable()).ApplyInternal(gameFight.Me.Creature, amount: 1);

    /// <summary>Snecko Oil drunk at you this turn, as the game logs it (CombatHistory.PotionUsed).</summary>
    private static void SneckoOilDrunk(GameFight gameFight)
    {
        var potion = ModelDb.Potion<SneckoOil>().ToMutable();
        gameFight.Me.AddPotionInternal(potion);
        GameFight.Log.Add(new PotionUsedEntry(potion, gameFight.Me.Creature, gameFight.Combat.RoundNumber, gameFight.Combat.CurrentSide, CombatManager.Instance.History, gameFight.Combat.Players));
    }

    private static FreeCards.Use OnlyUse(CardModel card, GameFight gameFight) => Assert.Single(FreeCards.Uses(card, gameFight.Me));

    private static void Fresh(Action test)
    {
        GameModels.EnsureLoaded();
        GameFight.Log.Clear();
        try { test(); }
        finally
        {
            GameFight.Log.Clear();
            FreeCards.Observe(new GameFight().Me, new List<CardModel>());
        }
    }

    [Fact]
    public void SneckoOilsRollWhileMaskedHidesACostYouSaw() => Fresh(() =>
    {
        var gameFight = new GameFight();
        var bash = gameFight.Add<Bash>();
        var hand = new List<CardModel> { bash };
        FreeCards.Observe(gameFight.Me, hand); // seen at 2, unmasked
        FreeAttack(gameFight);
        FreeCards.Observe(gameFight.Me, hand);
        Assert.Equal(2, OnlyUse(bash, gameFight).Saved);
        // Snecko Oil's roll under the mask: the game shows 0, the roll is hidden.
        SneckoOilDrunk(gameFight);
        bash.EnergyCost.SetThisTurnOrUntilPlayed(3);
        FreeCards.Observe(gameFight.Me, hand);
        Assert.True(OnlyUse(bash, gameFight).Hidden);
    });

    [Fact]
    public void ACardSneckoOilDrewAndRolledUnderTheMaskIsHidden() => Fresh(() =>
    {
        var gameFight = new GameFight();
        FreeAttack(gameFight);
        SneckoOilDrunk(gameFight);
        // Drawn by the potion and rolled before any frame saw it.
        var bash = gameFight.Add<Bash>();
        bash.EnergyCost.SetThisTurnOrUntilPlayed(0);
        FreeCards.Observe(gameFight.Me, new List<CardModel> { bash });
        Assert.True(OnlyUse(bash, gameFight).Hidden);
        // One drawn after it, with no change on it, costs what it says.
        var later = gameFight.Add<Bash>();
        FreeCards.Observe(gameFight.Me, new List<CardModel> { bash, later });
        Assert.Equal(2, OnlyUse(later, gameFight).Saved);
    });

    [Fact]
    public void ARandomCardMadeFreeUnderTheMaskIsHiddenWhereARollCouldHaveMadeIt() => Fresh(() =>
    {
        // Mummified Hand's SetToFreeThisTurn on a random card of your hand: with it held, a change you didn't see could be its.
        var gameFight = new GameFight();
        gameFight.Me.AddRelicInternal(ModelDb.Relic<MummifiedHand>().ToMutable());
        var bash = gameFight.Add<Bash>();
        var hand = new List<CardModel> { bash };
        FreeCards.Observe(gameFight.Me, hand);
        FreeAttack(gameFight);
        bash.SetToFreeThisTurn();
        FreeCards.Observe(gameFight.Me, hand);
        Assert.True(OnlyUse(bash, gameFight).Hidden);
    });

    [Fact]
    public void AChangeTheGamesRulesMakeOnACostYouKnewStaysKnown() => Fresh(() =>
    {
        // Enlightenment's "reduce to 1 this turn" (SetThisTurnOrUntilPlayed(1, reduceOnly)) with no roll that could have changed it: 1, the energy saved.
        var gameFight = new GameFight();
        var bash = gameFight.Add<Bash>();
        var hand = new List<CardModel> { bash };
        FreeCards.Observe(gameFight.Me, hand);
        FreeAttack(gameFight);
        bash.EnergyCost.SetThisTurnOrUntilPlayed(1, reduceOnly: true);
        FreeCards.Observe(gameFight.Me, hand);
        Assert.Equal(1, OnlyUse(bash, gameFight).Saved);
    });

    private static readonly string[] CostSetters =
    {
        nameof(CardEnergyCost.SetUntilPlayed), nameof(CardEnergyCost.SetThisTurnOrUntilPlayed), nameof(CardEnergyCost.SetThisTurn), nameof(CardEnergyCost.SetThisCombat),
        nameof(CardEnergyCost.AddUntilPlayed), nameof(CardEnergyCost.AddThisTurnOrUntilPlayed), nameof(CardEnergyCost.AddThisTurn), nameof(CardEnergyCost.AddThisCombat),
        nameof(CardModel.SetToFreeThisTurn), nameof(CardModel.SetToFreeThisCombat),
    };

    /// <summary>Whether a class's code (its methods, and its async methods' and lambdas' compiled types) reads a roll stream and sets a card's local cost.</summary>
    private static bool RollsACardsCost(Type type)
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        bool rolls = false, sets = false;
        foreach (var holder in new[] { type }.Concat(type.GetNestedTypes(all)))
            foreach (var method in holder.GetMethods(all))
            {
                List<HarmonyLib.CodeInstruction> code;
                try { code = SpireQoL.Diagnostics.GameCode.Instructions(method); } catch { continue; }
                foreach (var instruction in code)
                {
                    if (instruction.operand is not System.Reflection.MethodInfo called) continue;
                    if (called.Name is "get_CombatEnergyCosts" or "get_CombatCardSelection") rolls = true;
                    if (CostSetters.Contains(called.Name) && called.DeclaringType is { } declaring && (declaring == typeof(CardEnergyCost) || declaring == typeof(CardModel))) sets = true;
                }
            }
        return rolls && sets;
    }

    /// <summary>
    /// Every class in the installed game whose code reads the fight's cost or card-selection roll and sets a card's local cost is a random cost source
    /// FreeCards knows (FreeCards.RandomCostSources) or a reviewed reason it changes no cost you couldn't see (FreeCards.NotRandomCosts), so a new one
    /// hides a masked cost it could have changed before anyone plays it.
    /// </summary>
    [Fact]
    public void EveryClassThatRollsACardsCostIsARandomCostSource()
    {
        GameModels.EnsureLoaded();
        var rolling = typeof(AbstractModel).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(AbstractModel).IsAssignableFrom(type) && RollsACardsCost(type))
            .Select(type => type.Name).Order().ToList();
        Assert.Contains(nameof(SneckoOil), rolling); // the scan finds the known ones
        Assert.Equal(FreeCards.RandomCostSources.Keys.Concat(FreeCards.NotRandomCosts.Keys).Order(), rolling);
    }

    [Fact]
    public void BrilliantScarfsFreeCardMasksTheCost() => Fresh(() =>
    {
        // Brilliant Scarf's next card free (its count one short of its 6): a cost you see only then isn't one you saw.
        var gameFight = new GameFight();
        var scarf = (BrilliantScarf)ModelDb.Relic<BrilliantScarf>().ToMutable();
        gameFight.Me.AddRelicInternal(scarf);
        typeof(BrilliantScarf).GetProperty("CardsPlayedThisTurn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(scarf, scarf.DynamicVars.Cards.IntValue - 1);
        var bash = gameFight.Add<Bash>();
        Assert.True(FreeCards.Masked(bash, gameFight.Me));
        var hand = new List<CardModel> { bash };
        FreeCards.Observe(gameFight.Me, hand);
        SneckoOilDrunk(gameFight);
        bash.EnergyCost.SetThisTurnOrUntilPlayed(1);
        FreeCards.Observe(gameFight.Me, hand);
        Assert.True(FreeCards.CostHidden(bash, gameFight.Me));
    });
}
