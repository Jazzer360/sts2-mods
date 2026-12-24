using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using SpireQoL.Data;

namespace SpireQoL.Features;

/// <summary>
/// What each card's joining your deck was (decisions #602, #886): every card added to a deck, a transform's too, goes through
/// Hook.ModifyCardBeingAddedToDeck, which returns the card that joins and names the models that changed it (the eggs, Fresnel Lens). An
/// observe-only prefix asks your relics' card rules of the card as it came (a reward's card an egg already upgraded as it was offered has nothing
/// left to upgrade), and a postfix keeps their answers and the models with the card that joined, so the card rule check (RunReminders.CheckCardRules)
/// compares the rule with what the relic did at that moment, not with how the card looks later. Patched as DrawPileMemory is (decision #382):
/// by the first of Event Reminders and Reward Tags to apply, read from the method's patches, never a flag.
/// </summary>
internal static class CardAddModifiers
{
    /// <summary>A card's joining: what the card rule of each of its owner's relics said of it as it came, and the models that changed it (none: it joined as it came).</summary>
    internal sealed record Joining(IReadOnlyDictionary<RelicModel, bool> RulesSay, IReadOnlyList<AbstractModel> ChangedBy);

    private static readonly ConditionalWeakTable<CardModel, Joining> Joined = new();

    /// <summary>The game method whose patches record each joining (null: not in this game version).</summary>
    internal static MethodInfo? HookMethod => AccessTools.Method(typeof(Hook), nameof(Hook.ModifyCardBeingAddedToDeck),
        new[] { typeof(IRunState), typeof(CardModel), typeof(List<AbstractModel>).MakeByRefType() });

    /// <summary>Whether the postfix is on the game's method now, under any feature's Harmony id.</summary>
    internal static bool IsPatched(MethodBase? method) =>
        method != null && (Harmony.GetPatchInfo(method)?.Postfixes.Any(patch => patch.PatchMethod.DeclaringType == typeof(CardAddModifiers)) ?? false);

    public static void Patch(Harmony harmony)
    {
        var method = HookMethod;
        if (method == null)
        {
            ModEntry.Log.Warn("[reminders] Hook.ModifyCardBeingAddedToDeck not found: the card rule check reads a card's change from the card");
            return;
        }
        if (IsPatched(method)) return;
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(CardAddModifiers), nameof(BeforeModify)), postfix: new HarmonyMethod(typeof(CardAddModifiers), nameof(AfterModify)));
    }

    /// <summary>The rules' answers on the card as it came, before any model changes it (the game puts the changed card in the same argument).</summary>
    private static void BeforeModify(CardModel card, out Dictionary<RelicModel, bool>? __state)
    {
        __state = null;
        using var timing = Sts2Mods.Core.Ui.OverlayHost.TimeHook(EventRemindersFeature.FeatureId);
        try
        {
            var say = new Dictionary<RelicModel, bool>(ReferenceEqualityComparer.Instance);
            foreach (var relic in card.Owner.Relics)
                if (CardAffinity.For(relic.GetType().Name) is { Kind: AffinityKind.Modifies } rule) say[relic] = CardAffinity.AppliesTo(rule, card);
            __state = say;
        }
        catch
        {
            // observe-only: the add counts as not seen
        }
    }

    private static void AfterModify(CardModel __result, ref List<AbstractModel> modifyingModels, Dictionary<RelicModel, bool>? __state)
    {
        using var timing = Sts2Mods.Core.Ui.OverlayHost.TimeHook(EventRemindersFeature.FeatureId);
        try { if (__state != null) Joined.AddOrUpdate(__result, new Joining(__state, modifyingModels?.ToArray() ?? Array.Empty<AbstractModel>())); }
        catch
        {
            // observe-only
        }
    }

    /// <summary>How the card joined the deck, or null when its add wasn't seen.</summary>
    internal static Joining? Of(CardModel card) => Joined.TryGetValue(card, out var joining) ? joining : null;
}
