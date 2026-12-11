namespace SpireQoL.Sim;

/// <summary>Which hits a class's HP-loss passes (Hook.ModifyHpLost*) can change, read from their code's own owner tests (decision #611).</summary>
public enum HpLossReach
{
    /// <summary>A hit on any creature: no owner test keeps it to its own (or it isn't read).</summary>
    Anyone,
    /// <summary>A hit on its owner only (target == base.Owner, or base.Owner.Creature: Tungsten Rod, Buffer, Intangible, Hardened Shell).</summary>
    ItsOwner,
    /// <summary>A hit its owner or its owner's pet deals only (dealer == base.Owner, or a pet of its: The Boot).</summary>
    ItsOwnersHits,
    /// <summary>No HP-loss pass that changes a hit.</summary>
    None,
}

/// <summary>
/// What a class's HP-loss passes can act on (decision #611), from their programs' ways (HookWays: the first way whose test holds gives the value): a way that
/// changes the HP lost is reached only where every earlier way's test fails and its own holds, so an owner test that sends every other hit back unchanged
/// before it, or that its own test needs, keeps it to its owner's hits.
/// </summary>
public static class HpLossReaches
{
    private static bool IsHpLossPass(HookName hook) =>
        hook is HookName.ModifyHpLostBeforeOsty or HookName.ModifyHpLostBeforeOstyLate or HookName.ModifyHpLostAfterOsty or HookName.ModifyHpLostAfterOstyLate;

    /// <summary>The reach of the HP-loss passes among <paramref name="programs"/> (a class's read hooks): the widest of them.</summary>
    public static HpLossReach Of(IEnumerable<HookProgram> programs)
    {
        var reach = HpLossReach.None;
        foreach (var program in programs)
        {
            if (!IsHpLossPass(program.Hook)) continue;
            var own = OfPass(program.Returns);
            if (own == HpLossReach.None) continue;
            if (reach == HpLossReach.None || reach == own) reach = own;
            else return HpLossReach.Anyone;
        }
        return reach;
    }

    private static readonly HookFact[] OwnerTarget = { HookFact.TargetIsOwner };
    private static readonly HookFact[] OwnerDealer = { HookFact.DealerIsOwner, HookFact.DealerIsOwnersPet };

    /// <summary>One pass's reach: its changing ways each kept to its owner's hits by the same test, or Anyone.</summary>
    private static HpLossReach OfPass(HookValue? returns)
    {
        if (returns == null) return HpLossReach.None;
        // A bound value (decision #777): its binding's ways.
        returns = HookBound.Through(returns);
        var ways = returns is HookWays all ? all.Ways : new[] { new HookWay(new HookConstant(1m), returns) };
        bool anyChange = false, ownerOnly = true, dealerOnly = true;
        for (var i = 0; i < ways.Count; i++)
        {
            if (Unchanged(ways[i].Value)) continue;
            anyChange = true;
            ownerOnly &= Unreached(ways, i, OwnerTarget);
            dealerOnly &= Unreached(ways, i, OwnerDealer);
        }
        return !anyChange ? HpLossReach.None : ownerOnly ? HpLossReach.ItsOwner : dealerOnly ? HpLossReach.ItsOwnersHits : HpLossReach.Anyone;
    }

    /// <summary>The pass gives back the HP lost as it came (Hook.ModifyHpLost*'s amount).</summary>
    private static bool Unchanged(HookValue value) => HookBound.Through(value) is HookFactValue { Fact: HookFact.HpLostSoFar };

    /// <summary>Way <paramref name="index"/> isn't reached when the <paramref name="facts"/> all fail: an earlier way's test then holds, or its own fails.</summary>
    private static bool Unreached(IReadOnlyList<HookWay> ways, int index, IReadOnlyList<HookFact> facts)
    {
        for (var i = 0; i < index; i++)
            if (Forces(ways[i].When, facts, result: true)) return true;
        return Forces(ways[index].When, facts, result: false);
    }

    /// <summary>With every one of <paramref name="facts"/> failing, <paramref name="when"/> is <paramref name="result"/> whatever else holds.</summary>
    private static bool Forces(HookValue? when, IReadOnlyList<HookFact> facts, bool result) => when switch
    {
        HookFactValue fact => facts.Contains(fact.Fact) && !result,
        HookTest test => Forces(test.Test, facts, result),
        HookBound bound => Forces(bound.Value, facts, result),
        HookNot not => Forces(not.Inner, facts, !result),
        HookMath { Operation: HookOperation.And } both => result ? Forces(both.Left, facts, true) && Forces(both.Right, facts, true)
            : Forces(both.Left, facts, false) || Forces(both.Right, facts, false),
        HookMath { Operation: HookOperation.Or } either => result ? Forces(either.Left, facts, true) || Forces(either.Right, facts, true)
            : Forces(either.Left, facts, false) && Forces(either.Right, facts, false),
        _ => false,
    };
}
