namespace SpireQoL.Sim;

/// <summary>
/// What a potion's use does with the cards it gives to a hand that can't hold them all (decision #584, PotionTabs.HandFull): the cards a full hand turns away
/// to the discard pile, the least and the most over its outcomes, and the crossed tag's: the most likely count where some outcome turns one away (null where
/// none does: no tag), and whether none of its cards fit there (the cross alone) or some did (the count shown as a negative number, the owner's call).
/// <paramref name="Unknown"/>: some outcome met something not modelled, or the search stopped at a cap; past that a count isn't known.
/// <paramref name="SkippedLeast"/> and <paramref name="SkippedMost"/>: the same range where you skip every pick you may skip (decision #408: the game makes
/// no card, so none of those is turned away), for the potion check when you skipped. <paramref name="SkipNotFollowed"/>: some outcome went on past a pick
/// you may skip that what followed depends on (SimEngine.SkippedPickUnknown, SkippedPickActedOn: a later card's room in your hand), so the outcome where
/// you skip isn't known there.
/// </summary>
public sealed record HandFullOutcome(int Least, int Most, int? Shown, bool NoneFit, bool Unknown, int SkippedLeast = 0, int SkippedMost = 0, bool SkipNotFollowed = false)
{
    /// <summary>The tag's number: how many you don't get, negative, where some of the cards fit; null for the cross alone or no tag.</summary>
    public int? Number => Shown is { } count && !NoneFit ? -count : null;

    /// <summary>The game turning <paramref name="turnedAway"/> cards away is one of the outcomes' counts (or past what's modelled).</summary>
    public bool Allows(int turnedAway) => turnedAway >= Least && turnedAway <= Most || Unknown && turnedAway >= Least;

    /// <summary>
    /// The same where you skipped every pick you may skip: the cards those picks would have made aren't turned away. A pick that joined the hand and so
    /// left a later card no room makes that outcome unknown (SimEngine.RoomFor's SkippedPickUnknown: SkipNotFollowed, which the check doesn't compare), so
    /// the range holds every other outcome exactly.
    /// </summary>
    public bool AllowsSkipped(int turnedAway) => turnedAway >= SkippedLeast && turnedAway <= SkippedMost || Unknown && turnedAway >= SkippedLeast;
}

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
            var model = SimModels.Get(name);
            if (model == null) continue;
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
    /// The cards a use gives to <paramref name="hand"/>'s hand that a full hand turns away to their discard pile (decision #584: the owner's crossed potion tag,
    /// CardPileCmd.Add's isFullHandAdd), from the use's log (SimKeys.TurnedAwayFromHand, SimKeys.JoinedHand under the hand's owner): the least and the most
    /// over its outcomes (each merged branch from what every lineage turned away to what some did), and where some outcome turns one away, the most likely
    /// count of those that do (a tie to the higher count, as decision #124's), and whether none of its cards joined the hand there. A branch's count holds
    /// what was turned away before anything it doesn't model (its Unknown), never after. With it, the range where you skip every pick you may skip
    /// (SimKeys.TurnedAwayIfTaken left out: the potion check's, when you skipped).
    /// </summary>
    public static HandFullOutcome HandFull(SimOutcome use, int hand)
    {
        var turnedAwayKey = SimKeys.Logged(SimKeys.TurnedAwayFromHand, hand);
        var joinedKey = SimKeys.Logged(SimKeys.JoinedHand, hand);
        var ifTakenKey = SimKeys.Logged(SimKeys.TurnedAwayIfTaken, hand);
        int least = int.MaxValue, most = 0, skippedLeast = int.MaxValue, skippedMost = 0;
        var skipNotFollowed = false;
        // Each (count, none fit) some outcome gives, with its weight.
        var weights = new Dictionary<(int Count, bool NoneFit), double>();
        for (var i = 0; i < use.Branches.Count; i++)
        {
            var branch = use.Branches[i];
            least = Math.Min(least, branch.Fired[turnedAwayKey]);
            var count = branch.FiredAny[turnedAwayKey];
            most = Math.Max(most, count);
            // Skipped: a merged branch's fewest turned away less the most a skippable pick turned away, to its most less the fewest.
            skippedLeast = Math.Min(skippedLeast, Math.Max(0, branch.Fired[turnedAwayKey] - branch.FiredAny[ifTakenKey]));
            skippedMost = Math.Max(skippedMost, Math.Max(0, count - branch.Fired[ifTakenKey]));
            skipNotFollowed |= branch.Unmodelled is SimEngine.SkippedPickUnknown or SimEngine.SkippedPickActedOn;
            if (count <= 0) continue;
            var key = (count, !branch.FiredAny.Has(joinedKey));
            weights[key] = weights.GetValueOrDefault(key) + branch.Weight;
        }
        if (use.Branches.Count == 0) least = skippedLeast = 0;
        (int Count, bool NoneFit)? likeliest = null;
        var best = double.MinValue;
        foreach (var (key, weight) in weights)
            if (weight > best || weight == best && key.Count > likeliest!.Value.Count)
            {
                best = weight;
                likeliest = key;
            }
        return new HandFullOutcome(least, most, likeliest?.Count, likeliest?.NoneFit ?? false, Unknown: use.Truncated || use.AnyUnmodelled, skippedLeast, skippedMost, skipNotFollowed);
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
