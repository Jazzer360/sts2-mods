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
