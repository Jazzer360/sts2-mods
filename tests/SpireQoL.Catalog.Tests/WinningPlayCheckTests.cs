using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Cards;
using SpireQoL.Diagnostics;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card whose play wins the fight at one enemy and not at the other: its tab is aimed (it's for the other), and what the play check holds the winning
/// play to is what the simulation did there. Issues #75, #535 and #547, each board as its report shows it: the tab was right, and the check held the
/// play to a source that had nothing to do once the fight was won (decision #895).
/// </summary>
[Collection(GameFightCollection.Name)]
public class WinningPlayCheckTests
{
    private static Creature Enemy<T>(GameFight gameFight, int hp) where T : MonsterModel
    {
        var enemy = gameFight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(hp);
        enemy.SetCurrentHpInternal(hp);
        return enemy;
    }

    private static void Power<T>(Creature creature, int amount) where T : PowerModel => ((T)ModelDb.Power<T>().ToMutable()).ApplyInternal(creature, amount);

    private static T Relic<T>(GameFight gameFight) where T : RelicModel
    {
        var relic = (T)ModelDb.Relic<T>().ToMutable();
        gameFight.Me.AddRelicInternal(relic);
        return relic;
    }

    /// <summary>The source's tab on the card, and the outcomes of playing it at each enemy, in the enemies' order.</summary>
    private static (SourceTab Tab, (bool[] Every, bool[] Any) Held, SimOutcome[] Outcomes) Tabbed(GameFight gameFight, CardModel card, string source, bool relic, int arrows = 0)
    {
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        start.You.Arrows = arrows;
        var outcomes = ids.Values.Select(id => SimEngine.Run(start, SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, id, plays: 1))).ToArray();
        var tabs = new CardTabs { Indirect = true, Chances = true, ProcNumbers = true };
        tabs.Add([new TabSource(source, source, Owner: null, OutcomePass: relic ? 1 : 2)], start, SimEngine.Run(start), outcomes);
        return (tabs.Tabs["proc:" + source], tabs.FiresBy[source], outcomes);
    }

    [Fact]
    public void AStrikeThatWinsTheFightIsntHeldToKusarigamasFlash()
    {
        // #75: the turn's third Attack at Living Fog (2 HP), whose Gas Bomb (Minion) goes with it. Kusarigama.AfterCardPlayed runs (Hook.AfterCardPlayed
        // reaches every listener), but its roll over the hittable enemies finds no one, and its Flash is under `if (creature != null)`.
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 2;
        AccessTools.PropertySetter(typeof(Kusarigama), "AttacksPlayedThisTurn").Invoke(Relic<Kusarigama>(gameFight), new object[] { 2 });
        Power<MinionPower>(Enemy<GasBomb>(gameFight, hp: 8), amount: 1);
        Enemy<LivingFog>(gameFight, hp: 2);
        var (tab, held, _) = Tabbed(gameFight, gameFight.Add<StrikeRegent>(), nameof(Kusarigama), relic: true);
        Assert.True(tab.Aimed);
        Assert.Equal(6, tab.Amount);
        Assert.Equal([true, false], held.Every);
        Assert.Equal([true, false], held.Any);
    }

    [Fact]
    public void ObsidianViceFlashesOnlyWithAnEnemyToHit()
    {
        // The other source flashing under its roll's null test (ObsidianVice.BeforeSideTurnEnd): as your turn ends with every enemy
        // between two of its lives, there's no one to roll.
        var spec = Assert.IsType<ReadModel>(SimModels.Get(nameof(ObsidianVice))).Spec;
        var flash = Assert.Single(spec.Steps().OfType<FlashStep>());
        Assert.Null(flash.Unknown);
        Assert.Contains(nameof(HookFact.HittableEnemyCount), flash.When!.ToString());
    }

    [Fact]
    public void ATwinShotThatWinsTheFightIsntHeldToYahsFlash()
    {
        // #535: Twin Shot+ kills the Exoskeleton with 10 HP, Explosive Arrows the one with 3: Hook.AfterArrowDislodged reaches no one. At the one with 3
        // the other lives through the explosion, and Yah gives its 2.
        var gameFight = new GameFight();
        foreach (var hp in new[] { 3, 10 }) Power<HardToKillPower>(Enemy<Exoskeleton>(gameFight, hp), amount: 9);
        Power<YahPower>(gameFight.Me.Creature, amount: 2);
        Power<ExplosiveArrowsPower>(gameFight.Me.Creature, amount: 11);
        Power<AimPower>(gameFight.Me.Creature, amount: 8);
        var card = gameFight.Add<TwinShot>();
        card.UpgradeInternal();
        var (tab, held, _) = Tabbed(gameFight, card, nameof(YahPower), relic: false, arrows: 3);
        Assert.True(tab.Aimed);
        Assert.Equal((0, 2), (tab.AuditMin, tab.AuditMax));
        Assert.Equal([true, false], held.Every);
        Assert.Equal([true, false], held.Any);
    }

    [Fact]
    public void AnAttackThatWinsTheFightIsntHeldToSpendingItsVigor()
    {
        // #547: Celestial Might+ kills The Obscura (13 HP), its Parafright goes with it, and no AfterAttack runs: Vigor stays. At the Parafright the fight
        // goes on and Vigor is spent, so its tab is aimed. Vigor never flashes: the check reads what the play log says at the target played at.
        var gameFight = new GameFight();
        var parafright = Enemy<Parafright>(gameFight, hp: 21);
        Power<IllusionPower>(parafright, amount: 1);
        Power<MinionPower>(parafright, amount: 1);
        Enemy<TheObscura>(gameFight, hp: 13);
        Power<VigorPower>(gameFight.Me.Creature, amount: 2);
        Power<StrengthPower>(gameFight.Me.Creature, amount: 1);
        var card = gameFight.Add<CelestialMight>();
        card.UpgradeInternal();
        var (tab, _, outcomes) = Tabbed(gameFight, card, nameof(VigorPower), relic: false);
        Assert.True(tab.Aimed);
        var shown = new TabSpec(tab.Key, Icon: null, Aimed: tab.Aimed);
        bool? At(int aim) => ProcAudit.TabbedAt(shown, (outcomes[aim].PlayFiredEvery[nameof(VigorPower)], outcomes[aim].PlayFiredAny[nameof(VigorPower)]));
        Assert.True(At(aim: 0));
        Assert.False(At(aim: 1));
    }

    [Fact]
    public void AnAimedTabIsReadAtTheTargetPlayedAt()
    {
        var aimed = new TabSpec("proc:VigorPower", Icon: null, Aimed: true);
        Assert.False(ProcAudit.TabbedAt(tab: null, atTarget: (1, 1)));
        Assert.True(ProcAudit.TabbedAt(aimed with { Aimed = false }, atTarget: null));
        Assert.Null(ProcAudit.TabbedAt(aimed, atTarget: null));
        Assert.Null(ProcAudit.TabbedAt(aimed, atTarget: (0, 1)));
    }
}
