using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Diagnostics;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The Play audit's rules for powers that act without a play setting them off, read from their code where the audit had names: a damage cap
/// that flashes as it caps (ProcAudit.Modifier), a power an attack spends (ProcAudit.SpentByAttack).
/// </summary>
public class ProcAuditRuleTests
{
    [Fact]
    public void TheCapsThatFlashAreTheOnesTheCodeSays()
    {
        // Hard to Kill and Intangible (ModifyDamageCap, AfterModifyingDamageAmount), Hardened Shell (ModifyHpLostBeforeOstyLate,
        // AfterModifyingHpLostBeforeOsty): the names the audit kept; Buffer (ModifyHpLostAfterOstyLate, AfterModifyingHpLostAfterOsty) joins them.
        var modifiers = HookReader.Powers(CoverageLedger.ModelTypes()).Where(ProcAudit.Modifier).Select(type => type.Name).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { nameof(BufferPower), nameof(HardToKillPower), nameof(HardenedShellPower), nameof(IntangiblePower) }, modifiers);
    }

    [Fact]
    public void ThePowersAnAttackSpendsAreTheOnesTheCodeSays()
    {
        // Vigor (PowerCmd.ModifyAmount of itself in AfterAttack) and Gigantification (its Decrement): the names the audit kept; Aim and Calcify's
        // kin read from their code too wherever their AfterAttack takes their own stacks.
        var spent = SimModels.Names.Where(ProcAudit.SpentByAttack).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(nameof(VigorPower), spent);
        Assert.Contains(nameof(GigantificationPower), spent);
        Assert.DoesNotContain(nameof(StrengthPower), spent);
    }

    [Fact]
    public void AnAttackAutoPlayedInTheSkillsPlaySpendsWhatAnAttackSpends()
    {
        // A dev review report: Hidden Daggers+ discarded the Ricochet and Memento Mori you picked, both Sly: they played themselves, and Ricochet's
        // attack spent your 8 Vigor. The skill's play had an attack in it all the same.
        GameModels.EnsureLoaded();
        var hiddenDaggers = MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.HiddenDaggers>();
        var ricochet = MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.Ricochet>();
        var survivor = MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.Survivor>();
        Assert.True(ProcAudit.AnAttackPlayed(hiddenDaggers, new[] { ricochet }));
        Assert.False(ProcAudit.AnAttackPlayed(hiddenDaggers, Array.Empty<MegaCrit.Sts2.Core.Models.CardModel>()));
        Assert.False(ProcAudit.AnAttackPlayed(hiddenDaggers, new[] { survivor }));
        Assert.True(ProcAudit.AnAttackPlayed(ricochet, Array.Empty<MegaCrit.Sts2.Core.Models.CardModel>()));
    }

    [Fact]
    public void WhatASourceExplainsIsWhatItsCodeDoesBeyondItsSimulation()
    {
        // A modelled source's card events are its simulation's (Dark Embrace's draws, Juggling's copy): it explains only the powers it applies and the
        // summons it makes (Kunai's Dexterity, Sic 'Em's summon, which the audit's names had left out); a source that plays cards explains everything.
        Assert.Equal(new[] { ProcAudit.Effect.Power }, ProcAudit.EffectsOf(nameof(MegaCrit.Sts2.Core.Models.Relics.Kunai)));
        Assert.Empty(ProcAudit.EffectsOf(nameof(DarkEmbracePower)));
        Assert.Empty(ProcAudit.EffectsOf(nameof(JugglingPower)));
        Assert.Contains(ProcAudit.Effect.Summon, ProcAudit.EffectsOf(nameof(SicEmPower)));
        Assert.Equal(Enum.GetValues<ProcAudit.Effect>(), ProcAudit.EffectsOf(nameof(LostLutePower)));
        Assert.Equal(Enum.GetValues<ProcAudit.Effect>(), ProcAudit.EffectsOf(nameof(ImitationLearningPower)));
        Assert.Empty(ProcAudit.EffectsOf("NotAGameClass"));
    }

    [Fact]
    public void TheStateAfterAPlayHoldsYourHp()
    {
        // A play's prediction of your HP is paired with the HP the play left you (the contract, decision #92): Explosive's blast on you as the
        // play killed the last enemy went unchecked while only the enemies' HP and your block were compared.
        var none = new Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int>();
        var predicted = new SimState { You = { Hp = 10 } };
        var after = new SimState { You = { Hp = 6 } };
        Assert.Contains("after play your HP: predicted 10, actual 6", ProcAudit.StateDifferences(predicted, after, none, none, predicted.You, drawn: null, what: "after play"));
        // The game's HP stops at 0: a play that kills you (the fight lost) is held to 0, whatever the simulation counted on past it.
        predicted.You.Hp = -4;
        after.You.Hp = 0;
        Assert.DoesNotContain(ProcAudit.StateDifferences(predicted, after, none, none, predicted.You, drawn: null, what: "after play"),
            difference => difference.Contains("your HP", StringComparison.Ordinal));
    }
}
