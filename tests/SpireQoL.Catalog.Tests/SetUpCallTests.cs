using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A call that sets up an object the same code made, before it's handed to the game, is that object's set-up, not a change to the game (decision #642:
/// ProgramReader's Reader.IsSetUpCall): no step. A call on an object the game gave, or on one already handed over, still counts.
/// </summary>
public class SetUpCallTests
{
    public static TheoryData<string> Branches() => new() { "beta", "main" };

    private static bool OtherCall(string reason) => reason.StartsWith(ProgramReader.OtherCallReason, StringComparison.Ordinal);

    /// <summary>Relics whose code is read, never run: a creature made and set up before it's added, one changed after, one the game gave.</summary>
    private sealed class SetUpRelic : RelicModel
    {
        public override RelicRarity Rarity => RelicRarity.Common;

        public async Task MadeThenSetUp()
        {
            var monster = ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Seapunk>().ToMutable();
            var pet = Owner.Creature.CombatState!.CreateCreature(monster, CombatSide.Player, slot: null);
            pet.SetMaxHpInternal(20);
            pet.SetCurrentHpInternal(12);
            await PlayerCmd.AddPet(pet, Owner);
        }

        public async Task HandedOverThenChanged()
        {
            var monster = ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Seapunk>().ToMutable();
            var pet = Owner.Creature.CombatState!.CreateCreature(monster, CombatSide.Player, slot: null);
            await PlayerCmd.AddPet(pet, Owner);
            pet.SetCurrentHpInternal(12);
        }

        public Task FromTheGame()
        {
            Owner.Creature.SetCurrentHpInternal(12);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void ACallThatSetsUpACreatureTheCodeMadeIsNoStep()
    {
        static List<string> Unknowns(string method) => ProgramReader.Read(typeof(SetUpRelic), RuntimeCode.Read, method).Unknowns.ToList();
        Assert.DoesNotContain(Unknowns(nameof(SetUpRelic.MadeThenSetUp)), OtherCall);
        // Added to the fight first: the HP set is a change to a creature in it.
        Assert.Equal(new[] { ProgramReader.OtherCallReason + "Creature.SetCurrentHpInternal" }, Unknowns(nameof(SetUpRelic.HandedOverThenChanged)).Where(OtherCall));
        // Its owner's creature came from the game.
        Assert.Equal(new[] { ProgramReader.OtherCallReason + "Creature.SetCurrentHpInternal" }, Unknowns(nameof(SetUpRelic.FromTheGame)).Where(OtherCall));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void TheGamesSetUpCallsAreReadOnBothBranches(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        Type Relic(string name) => code.Assembly.GetTypes().Single(type => type.Name == name && type.Namespace == "MegaCrit.Sts2.Core.Models.Relics");
        List<string> Unknowns(string relic, string method) => ProgramReader.Read(Relic(relic), code.Read, method).Unknowns.ToList();
        // Lasting Candy's reward option: a CardCreationResult it makes and marks as its own (ModifyCard) before it adds it to the options.
        Assert.DoesNotContain(Unknowns("LastingCandy", "TryModifyCardRewardOptions"), OtherCall);
        // Fresnel Lens's ModifyCard is on a reward option the game gave it: still a change to the game.
        Assert.Contains(ProgramReader.OtherCallReason + "CardCreationResult.ModifyCard", Unknowns("FresnelLens", "TryModifyCardRewardOptionsLate"));
        // Beta's Wuppy: its pet's HP set as SummonPet makes it, before PlayerCmd.AddPet adds it (reviewed one by one before: decision #637).
        if (branch == "beta") Assert.DoesNotContain(Unknowns("Wuppy", "SummonPet"), OtherCall);
        Assert.DoesNotContain(ProgramReader.OtherCallsOutsideTheFight.Keys, key => key.StartsWith("Wuppy:", StringComparison.Ordinal));
    }
}
