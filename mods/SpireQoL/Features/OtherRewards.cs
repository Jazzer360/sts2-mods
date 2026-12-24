using MegaCrit.Sts2.Core.Rewards;

namespace SpireQoL.Features;

/// <summary>
/// The rewards offered beside a card reward (decision #897): the card reward check waits a moment after the pick for what a relic adds (Bing Bong's copy),
/// and another reward taken in that moment gives its own (the card a Thieving Hopper stole, given back; gold; a relic), so what joined isn't the pick's
/// alone. Read from the rewards screen as the card reward opens.
/// </summary>
internal sealed class OtherRewards
{
    private readonly List<Reward> _untaken;

    /// <summary>The rewards of <paramref name="offered"/> not taken yet (a linked set's each), card rewards aside: each opens a screen of its own, with a check of its own.</summary>
    public OtherRewards(IEnumerable<Reward> offered) =>
        _untaken = offered.SelectMany(reward => reward is LinkedRewardSet linked ? linked.Rewards : new[] { reward }).Where(reward => reward is not CardReward && !reward.SuccessfullySelected).ToList();

    /// <summary>One that wasn't taken as the card reward opened has been since.</summary>
    public Reward? Taken => _untaken.FirstOrDefault(reward => reward.SuccessfullySelected);
}
