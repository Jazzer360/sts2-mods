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
    public void EveryTabCountingMadeCardsNamesTheCardsItMakes()
    {
        // Decision #602: with another card maker in the play (Lost Lute's or Imitation Learning's auto-play), the play check holds a tab counting
        // the cards it makes to the made cards of its own classes; a tab of that kind is read from a make into a pile, which names the card.
        var counting = SimModels.Names.Where(name => SimModels.Get(name)?.Tab == TabKind.CardsMade).Order(StringComparer.Ordinal).ToList();
        Assert.Contains(nameof(PersonalHivePower), counting);
        foreach (var name in counting) Assert.True(ProcAudit.MadeClasses(new[] { name }) is { Count: > 0 }, $"{name}: counts the cards it makes, names none");
        Assert.Equal(new[] { nameof(MegaCrit.Sts2.Core.Models.Cards.Dazed) }, ProcAudit.MadeClasses(new[] { nameof(PersonalHivePower) }));
        Assert.Null(ProcAudit.MadeClasses(new[] { nameof(LostLutePower) }));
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
    public void APowerLeftOutByReviewThatTakesItselfOffInAPlayGoesUnflagged()
    {
        // 2.0.1's #623: Trick Shot+ shot your Show Off arrow, its attack ended without a kill, and Show Off came off you (ShowOffPower.AfterAttack:
        // PowerCmd.Remove, no flash). The ledger leaves Show Off out ("ignore:"), so nothing in the play named it and the audit flagged it (decision #815).
        // Every power the rule lets go is listed here: one the simulator models, or one whose code never takes itself off in a play, isn't.
        var removing = CoverageLedger.ReviewedEntries.Keys.Where(ProcAudit.RemovesItselfUnmodelled).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { nameof(ShowOffPower) }, removing);
        Assert.False(ProcAudit.RemovesItselfUnmodelled(nameof(VigorPower)));
        Assert.False(ProcAudit.RemovesItselfUnmodelled(nameof(StrengthPower)));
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
    public void ATabbedPowerWhoseCreatureDiedInThePlayStillExplainsWhatItDid()
    {
        // A dev review's reports (2026-12-05, e7db81, 6f43ba, b0d3fa): Rattle+ with Sic 'Em 3 on its target, the second hit killing it; the game summoned
        // 3 after each hit (SicEmPower.AfterDamageGiven runs before the death takes the dead enemy's powers off), and the tab said 6. The explanation
        // check looked for the tab's source among the models left after the play, where the dead enemy's Sic 'Em was gone: "untracked HP gained: Osty
        // 10→16". A tabbed power present as the play began explains it, whatever became of its creature.
        var tabbed = new HashSet<string>(StringComparer.Ordinal) { nameof(SicEmPower) };
        var explaining = ProcAudit.TabbedSources(present: Array.Empty<MegaCrit.Sts2.Core.Models.AbstractModel>(), powersBefore: new[] { nameof(SicEmPower), nameof(WeakPower) }, tabbed).ToList();
        Assert.Equal(new[] { typeof(SicEmPower) }, explaining);
        // And its code is what makes the change: OstyCmd.Summon raises Osty's HP and max HP.
        Assert.True(CodeIndex.Does(typeof(SicEmPower), new[] { "OstyCmd.Summon*" }, Array.Empty<string>()));
        // No tab, no explanation.
        Assert.Empty(ProcAudit.TabbedSources(present: Array.Empty<MegaCrit.Sts2.Core.Models.AbstractModel>(), powersBefore: new[] { nameof(SicEmPower) },
            new HashSet<string>(StringComparer.Ordinal)));
    }

    [Fact]
    public void APowerThePlayAppliedExplainsTheKeywordsItsCodeGives()
    {
        // 2.0.1's issue #583 (Phantom Blades' play, Silent): the Shivs in your piles gained Retain as Phantom Blades landed (beta: its TryModifyKeywordsInCombat
        // pass; main: its AfterApplied's CardCmd.ApplyKeyword), and the play check found no code that ran to explain it: "untracked card keywords: Shiv
        // [Exhaust]→[Exhaust,Retain] (could be: PhantomBladesPower)". A power the play applied is code that ran (decision #758); one taken away isn't.
        var explaining = ProcAudit.AppliedInThePlay(new[] { (typeof(PhantomBladesPower), 8m), (typeof(WeakPower), -1m), (typeof(PhantomBladesPower), 8m) }).ToList();
        Assert.Equal(new[] { typeof(PhantomBladesPower) }, explaining);
        Assert.True(PlaySnapshot.ChangesKeywords(typeof(PhantomBladesPower)));
        // The card itself doesn't: only its power does.
        Assert.False(PlaySnapshot.ChangesKeywords(typeof(MegaCrit.Sts2.Core.Models.Cards.PhantomBlades)));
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

    [Fact]
    public void ThePowersAfterAPlayAreHeldToTheSimulationsRange()
    {
        // Each creature's powers after the play against the least and the most its simulation gave over its outcomes (decision #482): a wrong amount of a
        // power the simulation runs (Aim) or changed is reported, an amount inside the range a roll could give isn't, and a change the simulation knows
        // nothing of (a power with no model it didn't touch) is the explanation check's (PowerChangeIssues), not this one's.
        var fight = new GameFight();
        var enemy = fight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Seapunk>().ToMutable(),
            MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        var ids = new Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> { [enemy] = 0 };
        Assert.Null(SimModels.Get(PowerId.Furnace.Name));
        SimState Board(int aim, int vulnerable, int confused, int enemyHp = 30)
        {
            var state = new SimState { You = { Hp = 50 }, Enemies = { new SimEnemy { Id = 0, Name = "Seapunk", Hp = enemyHp } } };
            state.You.Powers = state.You.Powers.With(PowerId.Aim, aim).With(PowerId.Furnace, confused);
            state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Vulnerable, vulnerable);
            return state;
        }
        var start = Board(aim: 1, vulnerable: 0, confused: 1);
        var branches = new[] { Board(aim: 2, vulnerable: 2, confused: 1), Board(aim: 4, vulnerable: 2, confused: 1) };
        List<string> Differences(SimState after) => ProcAudit.PowerRangeDifferences(branches, start, after, ids, ids, what: "after play");
        Assert.Empty(Differences(Board(aim: 3, vulnerable: 2, confused: 1)));
        Assert.Contains("after play power: AimPower on you predicted 2 to 4, actual 5", Differences(Board(aim: 5, vulnerable: 2, confused: 1)));
        Assert.Contains("after play power: VulnerablePower on Seapunk predicted 2, actual 1", Differences(Board(aim: 2, vulnerable: 1, confused: 1)));
        Assert.Empty(Differences(Board(aim: 2, vulnerable: 2, confused: 3)));
        // Your Thorns: held to the closest outcome by StateDifferences already, not twice.
        var thorns = Board(aim: 2, vulnerable: 2, confused: 1);
        thorns.You.Powers = thorns.You.Powers.With(PowerId.Thorns, amount: 3);
        Assert.Empty(Differences(thorns));
        // A creature dead after the play: its powers came off (not compared).
        Assert.Empty(Differences(Board(aim: 2, vulnerable: 0, confused: 1, enemyHp: 0)));
    }

    [Fact]
    public void APoisonPlayOnAnIntangibleEnemyIsHeldToItsStacksAndItsPreviewApart()
    {
        // #578 (mod 2.0.1): Haze put 5 Poison on the Test Subject with Intangible 1; the game previews its next tick as 1 (CalculateTotalDamageNextTurn runs
        // each tick through Hook.ModifyDamage, Intangible's cap of 1), the board's SimEnemy.Poison. The preview is held to the simulator's (PoisonPreview),
        // the stacks to the power's amount: a wrong amount shows though the preview is 1 either way.
        var fight = new GameFight();
        var enemy = fight.Combat.CreateCreature(MegaCrit.Sts2.Core.Models.ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Seapunk>().ToMutable(),
            MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        var ids = new Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> { [enemy] = 0 };
        SimState Board(int poison, int preview)
        {
            var state = new SimState { You = { Hp = 50 }, Enemies = { new SimEnemy { Id = 0, Name = "Test Subject", Hp = 308, Poison = preview } } };
            state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Intangible, amount: 1).With(PowerId.Poison, poison);
            return state;
        }
        var start = Board(poison: 0, preview: 0);
        var predicted = Board(poison: 5, preview: 0);
        Assert.Equal(1, SimEngine.PoisonPreview(predicted, creature: 0));
        List<string> Differences(SimState after) =>
            ProcAudit.StateDifferences(predicted, after, ids, ids, predicted.You, drawn: null, what: "after play")
                .Concat(ProcAudit.PowerRangeDifferences(new[] { predicted }, start, after, ids, ids, what: "after play")).ToList();
        Assert.Empty(Differences(Board(poison: 5, preview: 1)));
        Assert.Equal(new[] { "after play power: PoisonPower on Test Subject predicted 5, actual 4" }, Differences(Board(poison: 4, preview: 1)));
        Assert.Equal(new[] { "after play enemy poison: Test Subject predicted 1, actual 5" }, Differences(Board(poison: 5, preview: 5)));
    }

    [Fact]
    public void ATeammatesHandChangesThePlayOnlyWhereItsBranchesDiffer()
    {
        // Decision #901: read from the two searches of the play alone, their hands left out of the comparison itself; a search stopped at a cap counts as
        // changed. A hit of 6 on a board with a teammate's three cards and without them is the same play; one that hit for 9 isn't.
        SimState Board(bool withTheirHand)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "Enemy", Hp = 50 } } };
            var mate = new SimPlayer { Hp = 60, HandCount = 3, Fading = 2 };
            state.Teammates.Add(mate);
            return withTheirHand ? state : state.WithoutTeammateHands();
        }
        static SimPlay Strike(int damage) => new() { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = damage }, Hits = 1 };
        var shown = SimSearch.PlayOnly(Board(withTheirHand: false), Strike(damage: 6)).SearchAll();
        Assert.False(Combat.SimInputs.HandChangesThePlay(shown, SimSearch.PlayOnly(Board(withTheirHand: true), Strike(damage: 6)).SearchAll()));
        Assert.True(Combat.SimInputs.HandChangesThePlay(shown, SimSearch.PlayOnly(Board(withTheirHand: true), Strike(damage: 9)).SearchAll()));
        var stopped = new SimOutcome { Branches = shown.Branches, Truncated = true };
        Assert.True(Combat.SimInputs.HandChangesThePlay(shown, stopped));
    }
}
