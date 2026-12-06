using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Enchantments;
using SpireQoL.Procs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #160: what a card's numbers gain with each play is read from its code and its enchantment's (PlayGrowth), so a replay
/// has the numbers the game gives it. Every card and enchantment of the installed game is read here: a new one whose play changes
/// its own numbers shows up as a difference to review (readable growth, or not modelled on a replay).
/// </summary>
[Collection(GameFightCollection.Name)]
public class PlayGrowthTests
{
    [Fact]
    public void CardsWhosePlayChangesTheirOwnDamage()
    {
        GameModels.EnsureLoaded();
        var reads = ModelDb.AllCards.Select(card => card.GetType()).Distinct()
            .Select(type => (type.Name, Read: PlayGrowth.ReadOf(type))).Where(read => read.Read != "None")
            .OrderBy(read => read.Name).Select(read => $"{read.Name}: {read.Read}").ToList();
        // Claw and Maul grow every card of their class in the fight (AllCards.OfType, decision #609), the rest only themselves; The Scythe and Genetic
        // Algorithm through their own property's setter (read since decision #609: before, their replays had their first play's numbers).
        Assert.Equal(new[]
        {
            "Claw: DamageByIncrease, every copy", "GeneticAlgorithm: BlockByIncrease", "Maul: DamageByIncrease, every copy", "Rampage: DamageByIncrease",
            "TheBall: DamageByIncrease", "TheScythe: DamageByIncrease", "Thrash: Unreadable",
        }, reads);
    }

    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>
    /// Decision #613: every change a card's play makes to its own damage or block (or every copy's), found by a walk wider and deeper than the reader's (the
    /// card's own methods, its nested types and the classes it's built on, at any depth: PlayGrowth.PlayChanges), is one the reader counts on that branch. A
    /// card whose growth sits past what the reader follows, or that it reads as no growth, fails here, not silently in a replay's number.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryChangeAPlayMakesToItsOwnDamageOrBlockIsOneTheReaderCounts(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var changes = code.Cards().Select(type => (Card: type, Changes: PlayGrowth.PlayChanges(type, code.Read))).Where(entry => entry.Changes.Count > 0)
            .OrderBy(entry => entry.Card.Name, StringComparer.Ordinal).ToList();
        var own = changes.Where(entry => entry.Changes.Any(change => change.StartsWith("Damage of CardModel", StringComparison.Ordinal) || change.StartsWith("Block of CardModel", StringComparison.Ordinal) || change.StartsWith('?'))).ToList();
        var uncounted = own.Where(entry => PlayGrowth.ReadOf(entry.Card, code.Read) == "None").Select(entry => $"{entry.Card.Name}: {string.Join("; ", entry.Changes)}").ToList();
        Assert.True(uncounted.Count == 0, "A card's play changes its own damage or block where the reader (PlayGrowth.ReadCard) doesn't count it:\n" + string.Join("\n", uncounted));
        // What the scan finds: The Scythe and Genetic Algorithm three calls below their play (their property's setter), Claw and Maul one (their helper, on every
        // copy); Monologue changes its power's Strength, not a number of its own.
        Assert.Equal(new[]
        {
            "Claw: Damage of CardModel at depth 1 (Claw.BuffFromClawPlay)",
            "GeneticAlgorithm: Block of CardModel at depth 3 (GeneticAlgorithm.set_CurrentBlock)",
            "Maul: Damage of CardModel at depth 1 (Maul.BuffFromMaulPlay)",
            "Monologue: Strength of PowerModel at depth 0 (<OnPlay>d__6.MoveNext)",
            "Rampage: Damage of CardModel at depth 0 (<OnPlay>d__8.MoveNext)",
            "TheBall: Damage of CardModel at depth 0 (<OnPlay>d__10.MoveNext)",
            "TheScythe: Damage of CardModel at depth 3 (TheScythe.set_CurrentDamage)",
            "Thrash: Damage of CardModel at depth 0 (<OnPlay>d__9.MoveNext)",
        }, changes.Select(entry => $"{entry.Card.Name}: {string.Join("; ", entry.Changes)}"));
        // The reader on this branch's code reads them as the loaded game's does.
        Assert.Equal("TheScythe DamageByIncrease, GeneticAlgorithm BlockByIncrease, Claw DamageByIncrease, every copy",
            string.Join(", ", new[] { "TheScythe", "GeneticAlgorithm", "Claw" }.Select(name => $"{name} {PlayGrowth.ReadOf(changes.First(entry => entry.Card.Name == name).Card, code.Read)}")));
    }

    [Fact]
    public void EnchantmentsWhosePlayChangesTheirNumber()
    {
        GameModels.EnsureLoaded();
        var reads = typeof(EnchantmentModel).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(EnchantmentModel).IsAssignableFrom(type) && type.Namespace == typeof(Goopy).Namespace)
            .Select(type => (type.Name, Read: PlayGrowth.EnchantmentRead(type))).Where(read => read.Read != null)
            .OrderBy(read => read.Name).Select(read => $"{read.Name}: {read.Read}").ToList();
        // Vigorous turns itself off after a play (Status Disabled, and its bonus reads its Status): its replay loses the bonus.
        Assert.Equal(new[] { "Goopy: block by 1", "Momentum: damage by Amount", "Vigorous: damage on the first play only" }, reads);
    }
}
