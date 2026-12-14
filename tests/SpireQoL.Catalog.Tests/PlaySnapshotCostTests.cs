using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check's card costs (PlaySnapshot.Unexplained): a card's "this turn or until played" cost (Bullet Time's, Splash's, Bookmark's) is cleared
/// as any play of it ends (CardModel's play: CardEnergyCost.AfterCardPlayedCleanup once the card has reached its pile), an auto-play's too. Issue
/// #629: Survivor discarding Ricochet, free from Bullet Time, played it (Sly), and Ricochet's cost went back to 2, which the check reported as a
/// change nothing explained ("untracked card cost: Ricochet 0→2").
/// </summary>
[Collection(GameFightCollection.Name)]
public class PlaySnapshotCostTests
{
    private static CardPlay PlayOf(CardModel card, Player player, bool auto) => new()
    {
        Card = card, Player = player, Target = null, ResultPile = PileType.Discard, IsAutoPlay = auto, PlayIndex = 0, PlayCount = 1,
        Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 },
    };

    private static PlaySnapshot Snapshot(params (CardModel Card, PileType Pile, int Cost)[] cards)
    {
        var snapshot = new PlaySnapshot();
        foreach (var (card, pile, cost) in cards) snapshot.Cards[card] = (pile, cost, false, "", "", "");
        return snapshot;
    }

    [Fact]
    public void AnAutoPlayedCardsUntilPlayedCostClearedByItsPlayIsExplained()
    {
        var gameFight = new GameFight();
        var me = gameFight.Me;
        var combat = gameFight.Combat;
        var survivor = gameFight.Add<Survivor>();
        var ricochet = gameFight.Add<Ricochet>();
        var history = CombatManager.Instance.History;
        var (round, side, players) = (combat.RoundNumber, combat.CurrentSide, combat.Players);
        var before = Snapshot((survivor, PileType.Hand, 0), (ricochet, PileType.Hand, 0));
        var after = Snapshot((survivor, PileType.Discard, 0), (ricochet, PileType.Discard, 2));
        var discarded = new CardDiscardedEntry(ricochet, round, side, history, players);
        List<string> Issues(params MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry[] entries) =>
            PlaySnapshot.Unexplained(before, after, survivor, entries.ToList(), shuffles: 0, explainers: new[] { typeof(Survivor) },
                present: Array.Empty<AbstractModel>(), me, tabbedOrTracked: new HashSet<string>());
        Assert.Empty(Issues(new CardPlayStartedEntry(PlayOf(survivor, me, auto: false), round, side, history, players), discarded,
            new CardPlayStartedEntry(PlayOf(ricochet, me, auto: true), round, side, history, players)));
        // Not played in the window, its cost changing is still something to explain.
        Assert.Contains(Issues(new CardPlayStartedEntry(PlayOf(survivor, me, auto: false), round, side, history, players), discarded),
            issue => issue.StartsWith("untracked card cost: Ricochet 0→2", StringComparison.Ordinal));
    }
}
