using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Potions;
using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A report's combat history (Snapshot's combat_history, decision #869): #642's section read "(unavailable: Object reference not set to an instance of
/// an object.)" because the game's own description of one entry threw, and the whole section went with it.
/// </summary>
[Collection(GameFightCollection.Name)]
public class SnapshotHistoryTests
{
    [Fact]
    public void AnEntryTheGameCantDescribeIsNamedAndTheRestShow()
    {
        // PotionUsedEntry.Description reads Target.Monster.Id: a potion drunk at a player (Skill Potion's TargetType.AnyPlayer, #642's) has no
        // monster there, so the game's own HumanReadableString throws. Each line is read on its own: that one is named by its type.
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        GameFight.Log.Clear();
        try
        {
            var potion = ModelDb.Potion<SkillPotion>().ToMutable();
            gameFight.Me.AddPotionInternal(potion);
            var drunk = new PotionUsedEntry(potion, gameFight.Me.Creature, gameFight.Combat.RoundNumber, gameFight.Combat.CurrentSide, CombatManager.Instance.History, gameFight.Combat.Players);
            Assert.Throws<NullReferenceException>(() => drunk.HumanReadableString);
            Assert.Equal("PotionUsedEntry (its description failed: NullReferenceException)", Snapshot.HistoryLine(drunk));

            var untargeted = new PotionUsedEntry(potion, target: null, gameFight.Combat.RoundNumber, gameFight.Combat.CurrentSide, CombatManager.Instance.History, gameFight.Combat.Players);
            Assert.Equal(untargeted.HumanReadableString, Snapshot.HistoryLine(untargeted));
        }
        finally { GameFight.Log.Clear(); }
    }
}
