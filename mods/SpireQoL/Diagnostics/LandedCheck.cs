namespace SpireQoL.Diagnostics;

/// <summary>
/// The intent check's projection held to what its move dealt (decision #610): pure, so its rule can be tested outside the game. The Intent Forecast
/// shows a projected move's hits as they land (ProjectedHits.Lands: each hit through the damage math as it lands, before your block and the HP-loss
/// changes); the game's hits on you in that turn's window are read the same way, each before your block took any of it.
/// </summary>
public static class LandedCheck
{
    /// <summary>
    /// A hit on you before your block, from the game's record of it (DamageResult): what your block took and what was meant for your HP after it
    /// (<paramref name="intendedHpLoss"/>, beta's IntendedHpLoss: after block, before ModifyHpLost). Main records only the HP lost after the HP-loss
    /// changes (<paramref name="hpLost"/> and its <paramref name="overkill"/>), which is the same number unless something changed it; where something
    /// could (<paramref name="hpLossChanged"/>: Tungsten Rod, Intangible, Buffer...) it's unknown there.
    /// </summary>
    public static int? BeforeBlock(int blocked, int? intendedHpLoss, int hpLost, int overkill, bool hpLossChanged) =>
        intendedHpLoss is { } intended ? blocked + intended
        : hpLossChanged ? null
        : blocked + hpLost + overkill;

    /// <summary>How a creature took a share of a hit meant for you (CreatureCmd.GetDamageResults on beta), told by the redirect hook its powers' code answers.</summary>
    public enum ShareWay
    {
        /// <summary>Before your block (Hook.ModifyPreBlockDamageTarget: Wuppy's Loyalty): its result's IntendedHpLoss is the whole hit.</summary>
        BeforeBlock,
        /// <summary>After your block (Hook.ModifyUnblockedDamageTarget: Osty's Die For You): its result's IntendedHpLoss is what got past your block.</summary>
        AfterBlock,
        /// <summary>Its powers answer neither hook, or both: which share it took can't be told.</summary>
        Unknown,
    }

    /// <summary>A share of a hit meant for you another creature took (its result's OriginalTarget is you), and the HP its result meant to take (IntendedHpLoss).</summary>
    public readonly record struct Share(ShareWay Way, int IntendedHpLoss);

    /// <summary>
    /// A hit on you before your block on beta (decision #612), with the shares other creatures took (CreatureCmd.GetDamageResults: each result's OriginalTarget
    /// is you): Wuppy's, taken before your block, is the whole hit (its IntendedHpLoss is the damage as it came; what it didn't take went on to your block);
    /// Osty's, taken after it, is what got past your block (its IntendedHpLoss), on top of what your block took (yours, <paramref name="blocked"/>: your own
    /// result's IntendedHpLoss is then only Osty's overkill); with none, your block's and your HP's (<paramref name="intendedHpLoss"/>). Null where a share
    /// can't be told (<see cref="ShareWay.Unknown"/>, or two of a kind).
    /// </summary>
    public static int? BeforeBlockWithShares(int blocked, int intendedHpLoss, IReadOnlyList<Share> shares)
    {
        if (shares.Count == 0) return blocked + intendedHpLoss;
        if (shares.Any(share => share.Way == ShareWay.Unknown)) return null;
        var before = shares.Where(share => share.Way == ShareWay.BeforeBlock).ToList();
        var after = shares.Where(share => share.Way == ShareWay.AfterBlock).ToList();
        if (before.Count > 1 || after.Count > 1) return null;
        if (before.Count == 1) return before[0].IntendedHpLoss;
        return blocked + after[0].IntendedHpLoss;
    }

    /// <summary>
    /// Main only: a listener's HP-loss passes (<paramref name="reach"/>, read from their code: HpLossReaches) can change a hit an enemy deals you, so the HP it
    /// took can't be read back before them (decision #611). A pass kept to its owner's hits acts on yours only when it's yours (<paramref name="ownedByYou"/>:
    /// Tungsten Rod, your Buffer; an enemy's Hardened Shell doesn't); one kept to the hits its owner deals, only when its owner is an enemy
    /// (<paramref name="ownedByAnEnemy"/>: your Boot doesn't).
    /// </summary>
    public static bool ActsOnAHitOnYou(Sim.HpLossReach reach, bool ownedByYou, bool ownedByAnEnemy) => reach switch
    {
        Sim.HpLossReach.None => false,
        Sim.HpLossReach.ItsOwner => ownedByYou,
        Sim.HpLossReach.ItsOwnersHits => ownedByAnEnemy,
        _ => true,
    };

    /// <summary>
    /// What tells the hits the projection showed as they land (<paramref name="shown"/>) from the game's (<paramref name="dealt"/>), in words, or null
    /// when they're the same hits: as many, each the same number, in order.
    /// </summary>
    public static string? Differs(IReadOnlyList<int> shown, IReadOnlyList<int> dealt)
    {
        if (shown.Count != dealt.Count) return $"{shown.Count} hit(s) shown, {dealt.Count} landed";
        for (var hit = 0; hit < shown.Count; hit++)
            if (shown[hit] != dealt[hit]) return $"hit {hit + 1}: {shown[hit]} shown, {dealt[hit]} landed";
        return null;
    }
}
