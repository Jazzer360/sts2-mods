using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace SpireQoL.Features;

/// <summary>
/// Which models changed each card as it joined your deck (decision #602): every card added to a deck, a transform's too, goes through
/// Hook.ModifyCardBeingAddedToDeck, which returns the card that joins and names the models that changed it (the eggs, Fresnel Lens). An
/// observe-only postfix keeps them for the card that joined, so the card rule check (RunReminders.CheckCardRules) asks whether the relic changed
/// the card, not whether the card looks changed (a reward's upgrade roll, an event's own enchantment). Patched as DrawPileMemory is (decision #382):
/// by the first of Event Reminders and Reward Tags to apply, read from the method's patches, never a flag.
/// </summary>
internal static class CardAddModifiers
{
    private static readonly ConditionalWeakTable<CardModel, AbstractModel[]> ChangedBy = new();

    /// <summary>The game method whose postfix records the models (null: not in this game version).</summary>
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
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(CardAddModifiers), nameof(AfterModify)));
    }

    private static void AfterModify(CardModel __result, ref List<AbstractModel> modifyingModels)
    {
        using var timing = Sts2Mods.Core.Ui.OverlayHost.TimeHook(EventRemindersFeature.FeatureId);
        try { ChangedBy.AddOrUpdate(__result, modifyingModels?.ToArray() ?? Array.Empty<AbstractModel>()); }
        catch
        {
            // observe-only
        }
    }

    /// <summary>The models that changed the card as it joined the deck (none: it joined as it came), or null when its add wasn't seen.</summary>
    internal static IReadOnlyList<AbstractModel>? Of(CardModel card) => ChangedBy.TryGetValue(card, out var models) ? models : null;
}
