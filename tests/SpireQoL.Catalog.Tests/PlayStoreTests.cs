using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's play and a potion's use are held to decision #429's rule (decision #434): a property their code sets on another of the game's objects is a
/// step of their program (OtherStoreStep), never nothing, and each such step is one the translation reads (SimAdapter.TranslatedStores) or, for a new
/// one, a gap this scan names before anyone plays it. Hidden Gem's, Transfigure's and Soldier's Stew's BaseReplayCount and Monologue's Strength on the
/// power it applied were read as nothing before.
/// </summary>
public class PlayStoreTests
{
    private static IEnumerable<(string Branch, Type Type, ModelProgram Program)> Programs()
    {
        foreach (var (branch, path) in new[] { ("beta", BranchCode.BetaPath), ("main", BranchCode.MainPath) })
        {
            if (!File.Exists(path)) continue;
            var code = BranchCode.Of(path);
            foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && type.Namespace is "MegaCrit.Sts2.Core.Models.Cards" or "MegaCrit.Sts2.Core.Models.Potions"
                                                                         && !type.Name.StartsWith('<') && !type.IsNested))
            {
                ModelProgram program;
                try { program = type.Namespace!.EndsWith("Potions", StringComparison.Ordinal) ? ProgramReader.Read(type, code.Read, "OnUse") : ProgramReader.Read(type, code.Read); }
                catch { continue; }
                yield return (branch, type, program);
            }
        }
    }

    [Fact]
    public void EveryStoreOnAnotherObjectAPlayOrAUseMakesIsOneTheTranslationReads()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var unread = Programs().SelectMany(read => read.Program.All().OfType<OtherStoreStep>()
                .Where(store => !SimAdapter.TranslatedStores.Contains(store.Property)).Select(store => $"{read.Branch} {read.Type.Name}: {store}"))
            .Distinct().Order(StringComparer.Ordinal).ToList();
        Assert.True(unread.Count == 0, "stores on another object a card's play or a potion's use makes that no translation reads (decision #434):\n" + string.Join("\n", unread));
    }

    [Fact]
    public void TheReplayCountsAndMonologuesStrengthAreSteps()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var programs = Programs().Where(read => read.Branch == "beta").ToDictionary(read => read.Type.Name, read => read.Program, StringComparer.Ordinal);
        foreach (var name in new[] { "HiddenGem", "Transfigure", "SoldiersStew" })
            Assert.Contains(programs[name].All(), step => step is OtherStoreStep { Property: "CardModel.BaseReplayCount" });
        Assert.Contains(programs["Monologue"].All(), step => step is OtherStoreStep { Property: "DynamicVar.BaseValue" });
        // Transfigure's and Soldier's Stew's are on each card of their loop: the loop over the pick from your hand, over the target player's Strikes.
        Assert.Contains(programs["Transfigure"].All(), step => step is LoopStep { Body: [OtherStoreStep { On: NamedValue { Name: "each" } }] });
        Assert.Contains(programs["SoldiersStew"].All(), step => step is LoopStep { Body: [OtherStoreStep { On: NamedValue { Name: "each" } }] });
    }
}
