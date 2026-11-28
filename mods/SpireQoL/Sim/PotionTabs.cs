namespace SpireQoL.Sim;

/// <summary>
/// Potion Tags (decision #41) from a potion's simulated use (decision #318), as a card's proc tabs come from its play's log (CardTabs): the use alone
/// (SimSearch.PlayOnly: it leaves the belt, Hook.BeforePotionUsed, its body, Hook.AfterPotionUsed), and of the relics of yours that listen to a
/// potion's hooks (read from their code: Reptile Trinket's and Belt Buckle's AfterPotionUsed), the ones its log shows acting. A read model by where
/// its code flashes (its flash log, as the game shows a relic acting), a hand-written one by its acting log; a plain tag where it acts in every
/// branch, a crossed one where its effect is against you and it acts in some. A relic whose bonus a use can give up is judged on the use too
/// (JudgedOnTheUse: Red Skull's Strength, taken back by a heal past its threshold, decision #432): a crossed tag where some branch of the use gives it
/// up. Pure: the tests run the same rule the game shows.
/// </summary>
public static class PotionTabs
{
    /// <summary>
    /// The model listens to a potion's use (Hook.BeforePotionUsed or AfterPotionUsed, read from its code or written by hand): what drinking a potion
    /// can set off, and so the relics a potion's tags are chosen from.
    /// </summary>
    public static bool ListensToPotions(SimModel model) =>
        model.Overrides(nameof(SimModel.BeforePotionUsed)) || model.Overrides(nameof(SimModel.AfterPotionUsed));

    /// <summary>
    /// A relic's bonus the use can give up, judged on what the use leaves (decision #432): a read model whose code gives its owner a power at low HP and
    /// takes it back above that (HookOutcome.GivesAtLowHp: Red Skull), so a potion's heal past its threshold. The relics a potion's tags are chosen from
    /// too.
    /// </summary>
    public static bool JudgedOnTheUse(SimModel model) => model is ReadModel { Spec.Outcome: HookOutcome.GivesAtLowHp };

    /// <summary>A model a potion's tags can come from: it listens to a potion's use, or a use can give its bonus up.</summary>
    public static bool Tags(SimModel model) => ListensToPotions(model) || JudgedOnTheUse(model);

    /// <summary>
    /// Of <paramref name="models"/> (your relics' models, in your relics' order), the ones the use (<paramref name="use"/>, a play-only search's
    /// outcome from <paramref name="start"/>) sets off, in that order, each crossed or not. One the simulator doesn't model sets off nothing it can tell.
    /// </summary>
    public static List<(string Model, bool Crossed)> SetOff(SimState start, SimOutcome use, IReadOnlyList<string> models)
    {
        var tabs = new List<(string, bool)>();
        foreach (var name in models)
        {
            if (SimModels.Get(name) is not { } model) continue;
            if (JudgedOnTheUse(model))
            {
                if (((ReadModel)model).HealedPast(start, Who.You) is { } rule && rule.SetOff(use)) tabs.Add((name, true));
                continue;
            }
            if (!ListensToPotions(model)) continue;
            var key = SimKeys.Logged(name, owner: null);
            var flashes = model is ReadModel;
            var crossed = model.HarmfulFor(Who.You);
            var log = (flashes, crossed) switch
            {
                (true, true) => use.PlayFlashedAny,
                (true, false) => use.PlayFlashedEvery,
                (false, true) => use.PlayFiredAny,
                _ => use.PlayFiredEvery,
            };
            if (log.Has(key)) tabs.Add((name, crossed));
        }
        return tabs;
    }

    /// <summary>
    /// Whether the use makes a relic judged on it flash in every outcome and in some (its code's flash log: Red Skull flashes as it takes its Strength
    /// back, and as it gives it), for the potion check: a flash no outcome makes is a mismatch, and one every outcome makes must show.
    /// </summary>
    public static (bool Every, bool Any) Flashes(SimOutcome use, string model)
    {
        var key = SimKeys.Logged(model, owner: null);
        return (use.PlayFlashedEvery.Has(key), use.PlayFlashedAny.Has(key) || use.PlayFlashedAny.Has(SimKeys.UnknownFlash(key)));
    }
}
