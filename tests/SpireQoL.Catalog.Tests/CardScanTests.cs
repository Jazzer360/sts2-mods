using System.Reflection;
using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The card scan (Diagnostics/CardCoverage) against every card in the installed game, at release time instead of only in
/// players' games: each card whose code does something a per-card rule covers (draws, channels, applies a power, removes block,
/// sets off poison, reacts to its kills, draws on a condition...) is counted or reviewed. A card added in a game update fails
/// here before anyone plays it.
/// </summary>
public class CardScanTests
{
    /// <summary>
    /// Cards that act on every player, which the simulator applies to you only: open multiplayer gaps (docs/TRACKER.md), reported
    /// in game only with teammates. A card leaving this list (now simulated) or joining it fails the test, so the list stays true.
    /// </summary>
    private static readonly string[] KnownMultiplayerGaps = Array.Empty<string>();

    private static IReadOnlyDictionary<string, List<string>> Issues()
    {
        Assert.True(GameModels.EnsureLoaded() > 500, "the game's cards didn't load");
        return CardCoverage.Issues;
    }

    [Fact]
    public void EveryCardIsCountedOrReviewed()
    {
        var missing = Issues()
            .Select(entry => (entry.Key, Single: entry.Value.Where(issue => !issue.StartsWith(CardCoverage.TeammatesOnly, StringComparison.Ordinal)).ToList()))
            .Where(keySingle => keySingle.Single.Count > 0)
            .Select(keySingle => $"{keySingle.Key}: {string.Join("; ", keySingle.Single)}").OrderBy(line => line).ToList();
        Assert.True(missing.Count == 0, "Cards the scan flags (count them in their rule, or add a Reviewed reason):\n" + string.Join("\n", missing));
    }

    [Fact]
    public void MultiplayerGapsAreTheKnownOnes()
    {
        var found = Issues().Where(entry => entry.Value.Any(issue => issue.StartsWith(CardCoverage.TeammatesOnly, StringComparison.Ordinal))).Select(entry => entry.Key).OrderBy(name => name).ToArray();
        Assert.Equal(KnownMultiplayerGaps, found);
    }

    /// <summary>
    /// Every card that acts in your hand as the turn ends (HasTurnEndInHandEffect, its own or its upgraded copy's) in the installed game is read from its code
    /// (SimEngine.ActsInHandAtTurnEnd) or reviewed with a reason (CardCoverage.ActsInHandReviewed), never both, and every review names such a card that isn't
    /// read (decision #510): a new one whose OnTurnEndInHand doesn't read whole fails here, before its silent nothing reaches a player.
    /// </summary>
    [Fact]
    public void EveryCardActingInHandIsReadOrReviewed()
    {
        Assert.True(GameModels.EnsureLoaded() > 500, "the game's cards didn't load");
        var acting = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var card in MegaCrit.Sts2.Core.Models.ModelDb.AllCards)
        {
            MegaCrit.Sts2.Core.Models.CardModel? upgraded = null;
            if (card.MaxUpgradeLevel > 0)
                try { upgraded = SpireQoL.Cards.UpgradedCopy.Of(card); }
                catch (InvalidOperationException) { }
            if (!card.HasTurnEndInHandEffect && upgraded?.HasTurnEndInHandEffect != true) continue;
            var name = card.GetType().Name;
            var read = SpireQoL.Sim.SimEngine.ActsInHandAtTurnEnd(name);
            var reviewed = CardCoverage.ActsInHandReviewed.ContainsKey(name);
            acting[name] = (read, reviewed) switch { (true, true) => "read and reviewed", (true, false) => "read", (false, true) => "reviewed", _ => "neither read nor reviewed" };
        }
        var wrong = acting.Where(entry => entry.Value is not ("read" or "reviewed")).Select(entry => $"{entry.Key}: {entry.Value}").ToList();
        var stale = CardCoverage.ActsInHandReviewed.Keys.Where(name => !acting.ContainsKey(name)).Select(name => $"{name}: reviewed, but no card acting in hand").ToList();
        Assert.True(wrong.Count + stale.Count == 0, "Cards acting in hand (read their OnTurnEndInHand, or review them in CardCoverage.ActsInHandReviewed):\n" + string.Join("\n", wrong.Concat(stale)));
        // The scan sees what it looks for: Burn's read, Doubt's reviewed.
        Assert.Equal("read", acting.GetValueOrDefault(SpireQoL.Sim.CardId.Burn.Name));
        Assert.Equal("reviewed", acting.GetValueOrDefault("Doubt"));
        Assert.Equal(11, acting.Count);
    }

    /// <summary>
    /// A card acting in hand that's neither read nor reviewed is unread (decision #510): its spec says why, so a simulation with it in a player's piles is
    /// unknown (SimReaders.CardListenerOf, SimEngine.MarkUnread), never a silent nothing. Its OnTurnEndInHand a gap (GoldLeech's gold), or whether it acts
    /// there at all not a constant (FickleBurn's HasTurnEndInHandEffect => IsUpgraded). A reviewed one (Doubt) is no spec, as before.
    /// </summary>
    [Fact]
    public void ACardActingInHandThatsNeitherReadNorReviewedIsUnread()
    {
        var doubt = typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly.GetTypes().Single(type => type.Name == "Doubt");
        var specs = SpireQoL.Sim.ReadModels.Specs(new[] { typeof(MegaCrit.Sts2.Core.Models.Cards.GoldLeech), typeof(MegaCrit.Sts2.Core.Models.Cards.FickleBurn), doubt }, SpireQoL.Procs.Programs.RuntimeCode.Read)
            .ToDictionary(spec => spec.Name, StringComparer.Ordinal);
        Assert.False(specs.ContainsKey("Doubt"));
        var leech = specs[nameof(MegaCrit.Sts2.Core.Models.Cards.GoldLeech)];
        Assert.StartsWith("GoldLeech acts in your hand as your turn ends, and its code there isn't read", leech.Unread, StringComparison.Ordinal);
        var fickle = specs[nameof(MegaCrit.Sts2.Core.Models.Cards.FickleBurn)];
        Assert.Contains("whether it acts in its owner's hand as the turn ends (its HasTurnEndInHandEffect) isn't a constant", fickle.Unread, StringComparison.Ordinal);
    }

    /// <summary>
    /// An attack aimed with Targeting at a creature its code rolls (decision #769): the game aims every hit at it alone (AttackCommand.SingleTarget), which
    /// the translation would read as the card's targeting (a random enemy per hit, or the card's target). No card does it on either branch
    /// (StepTranslationTests holds every card step on both), so the scan is held to one: Memento Mori's attack aimed at a roll among the enemies you can hit
    /// instead of the least-HP one. The card's target (Mad Science's, through its own method) and the least-HP enemy (Memento Mori's) are followed.
    /// </summary>
    [Fact]
    public void AnAttackAimedAtARolledCreatureIsFlagged()
    {
        GameModels.EnsureLoaded();
        var mementoMori = Procs.Programs.CardPrograms.Of(typeof(MegaCrit.Sts2.Core.Models.Cards.MementoMori));
        var attack = mementoMori.Commands.Single(command => command.Command.FullName == "DamageCmd.Attack");
        var enemies = new Procs.Programs.QueryValue("ICombatState", "HittableEnemies", new Procs.Programs.NamedValue("CombatState"), Array.Empty<Procs.Programs.ProgramValue>(), "IReadOnlyList`1");
        var roll = new Procs.Programs.QueryValue("Rng", "NextItem", new Procs.Programs.NamedValue("CombatTargets"), new Procs.Programs.ProgramValue[] { enemies }, "Creature");
        var rolled = new Procs.Programs.ModelProgram("RolledStrike", new Procs.Programs.ProgramStep[] { attack with { TargetValue = roll } });
        Assert.True(CardCoverage.AimsAtACreatureItPicks(rolled));
        Assert.StartsWith("an attack aimed at a creature its code picks", SpireQoL.Sim.SimAdapter.ShapeNotFollowed(rolled.Commands.Single(), rolled));
        Assert.False(CardCoverage.AimsAtACreatureItPicks(mementoMori));
        Assert.False(CardCoverage.AimsAtACreatureItPicks(typeof(MegaCrit.Sts2.Core.Models.Cards.MadScience)));
        Assert.False(CardCoverage.AimsAtACreatureItPicks(typeof(MegaCrit.Sts2.Core.Models.Cards.StrikeIronclad)));
        Assert.DoesNotContain(Issues(), entry => entry.Value.Any(issue => issue.StartsWith("aims its attack at a creature its code picks", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheScanSeesWhatItsChecksLookFor()
    {
        // An empty scan would pass silently: each check's trigger must be found in a card known to have it.
        GameModels.EnsureLoaded();
        var onPlayCalls = typeof(CardCoverage).GetMethod("OnPlayCalls", BindingFlags.Static | BindingFlags.NonPublic)!;
        HashSet<string> Calls(string card) =>
            (HashSet<string>)onPlayCalls.Invoke(null, new object[] { typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly.GetTypes().Single(type => type.Name == card) })!;
        Assert.Contains("CardPileCmd.Draw", Calls("Impatience"));
        Assert.Contains("DamageResult.get_WasTargetKilled", Calls("EchoingSlash"));
        Assert.Contains("CreatureCmd.LoseBlock", Calls("Expose"));
        Assert.Contains("PoisonPower.Trigger", Calls("Outbreak"));
        Assert.Contains("OrbCmd.Channel", Calls("Zap"));
    }
}
