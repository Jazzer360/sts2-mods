using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every calculated value the simulator asks as it runs, checked against the game's own number on a board in progress (decision #667): a damage, block
/// or hit count whose multiplier is a count the simulator keeps (CardEffects.KeptCountOf: decisions #662 to #666), and a block gain whose base is read
/// as the gain runs (CardEffects.BlockBaseOf: a target's or the owner's block, a power summed over the living enemies: decisions #655, #661). What the
/// adapter's play gives (its CalculationBase plus its extra times the count the simulator reads as the play runs) is the game's
/// CalculatedVar.Calculate(target) on that board. A scan over every card in the installed game (its branch's: the other branch's cards are read from
/// code, not loaded), not a list: a card counted that this can't check needs a Reviewed reason. Round 157 found Bully and Ashen Strike counting the
/// wrong extra, which tests building the simulator's actions by hand missed; this reads the game's card, the adapter's play and the engine's count
/// together.
/// </summary>
[Collection(GameFightCollection.Name)]
public class KeptCountCheckTests
{
    /// <summary>A card the scan finds counted but can't check this way, and why. Each one must still be counted (a stale entry fails).</summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        // A plain CalculatedVar (a count of block gains, of cards drawn), which this check doesn't read; its count is the game's own in
        // HistoryLedgerTests.TheMelodiesHeldAreAKeptCountOfTheGamesOwn, on a turn that holds a melody (this board holds none).
        ["HarmonicShield"] = "its block gains, MelodyCmd.MelodyCount: checked against the game's in HistoryLedgerTests on a board holding a melody",
        ["SteadyCadence"] = "its cards drawn, MelodyCmd.MelodyCount: checked against the game's in HistoryLedgerTests on a board holding a melody",
    };

    /// <summary>The block bases a gain reads from a calculated value as it runs (not the board's number).</summary>
    private static readonly SimBlockBase[] AskedAsItRuns = { SimBlockBase.TargetBlock, SimBlockBase.OwnerBlock, SimBlockBase.EnemiesPower };

    /// <summary>
    /// The board makes every count the simulator keeps nonzero: your block 7, the target's 2 Vulnerable, 3 Weak, 5 Doom, 4 Poison, −2 Strength and
    /// 2 Piercing Wail (a temporary debuff), 3 cards in your draw pile, 2 in your discard and exhaust piles, 2 others in your hand, 2 orbs, Osty at 5 of 12,
    /// and a teammate with 4 block where the card is aimed at one. The enemy's HP is high enough that nothing dies. Each card unupgraded and upgraded.
    /// </summary>
    [Fact]
    public void EveryCountAskedAsItRunsIsTheGamesCalculatedValueOnABoardInProgress()
    {
        GameModels.EnsureLoaded();
        var failures = new List<string>();
        var checkedValues = new List<string>();
        var reviewedSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var canon in ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal).ToList())
        {
            var type = canon.GetType();
            var keys = AskedKeys(type);
            if (keys.Count == 0) continue;
            if (Reviewed.ContainsKey(type.Name))
            {
                reviewedSeen.Add(type.Name);
                continue;
            }
            foreach (var key in keys)
                foreach (var upgraded in new[] { false, true })
                {
                    if (upgraded && canon.MaxUpgradeLevel < 1) continue;
                    var name = $"{type.Name}{(upgraded ? "+" : "")}.{key}";
                    try
                    {
                        if (Check(canon, key, upgraded) is { } failure) failures.Add($"{name}: {failure}");
                        else checkedValues.Add(name);
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{name}: {ex.GetType().Name} {ex.Message}");
                    }
                }
        }
        Assert.Empty(failures);
        Assert.All(Reviewed.Keys, card => Assert.Contains(card, reviewedSeen));
        Assert.NotEmpty(checkedValues);
    }

    /// <summary>The card's calculated values the simulator asks as it runs: a kept count's, and a block gain's read as it runs.</summary>
    private static List<string> AskedKeys(Type type)
    {
        var multipliers = ProgramReader.CalculatedMultipliers(type, RuntimeCode.Read);
        var keys = multipliers.Keys.Where(key => CardEffects.KeptCountOf(type, key) != null).ToHashSet(StringComparer.Ordinal);
        foreach (var gain in CardEffects.BlockGains(type))
            if (AskedAsItRuns.Contains(CardEffects.BlockBaseOf(gain.Command, type)))
                foreach (var key in gain.Command.Values.Skip(1).Take(1).SelectMany(value => value.Parts()).OfType<CardValue>().Select(value => value.Key))
                    if (multipliers.ContainsKey(key)) keys.Add(key);
        return keys.OrderBy(key => key, StringComparer.Ordinal).ToList();
    }

    /// <summary>The card's value <paramref name="key"/> on the board: null where the adapter's play gives the game's number, else what differs.</summary>
    private static string? Check(CardModel canon, string key, bool upgraded)
    {
        var aimsAtAlly = canon.TargetType == TargetType.AnyAlly;
        var fight = new GameFight(teammates: aimsAtAlly ? 1 : 0);
        using var inProgress = fight.InProgress();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(500);
        enemy.SetCurrentHpInternal(500);
        ModelDb.Power<VulnerablePower>().ToMutable().ApplyInternal(enemy, amount: 2);
        ModelDb.Power<WeakPower>().ToMutable().ApplyInternal(enemy, amount: 3);
        ModelDb.Power<DoomPower>().ToMutable().ApplyInternal(enemy, amount: 5);
        ModelDb.Power<PoisonPower>().ToMutable().ApplyInternal(enemy, amount: 4);
        // A Strength loss (a debuff below 0) and a temporary one (Piercing Wail's: a debuff, but an ITemporaryPower: Rend leaves it out).
        ModelDb.Power<StrengthPower>().ToMutable().ApplyInternal(enemy, amount: -2);
        ModelDb.Power<PiercingWailPower>().ToMutable().ApplyInternal(enemy, amount: 2);
        foreach (var player in fight.Teammates.Prepend(fight.Me))
        {
            player.Creature.SetMaxHpInternal(80);
            player.Creature.SetCurrentHpInternal(80);
            player.PlayerCombatState!.Energy = 3;
        }
        fight.Me.Creature.GainBlockInternal(7);
        foreach (var teammate in fight.Teammates) teammate.Creature.GainBlockInternal(4);
        fight.AddOsty(hp: 5, maxHp: 12);
        // 2 orbs in 3 slots (Barrage's hits).
        var orbs = fight.Me.PlayerCombatState!.OrbQueue;
        orbs.AddCapacity(3);
        for (var i = 0; i < 2; i++)
        {
            var orb = ModelDb.Orb<LightningOrb>().ToMutable();
            orb.Owner = fight.Me;
            orbs.Insert(i, orb);
        }
        var card = fight.Combat.CreateCard(canon, fight.Me);
        if (upgraded)
        {
            card.UpgradeInternal();
            card.FinalizeUpgradeInternal();
        }
        PileType.Hand.GetPile(fight.Me).AddInternal(card);
        fight.Add<StrikeIronclad>();
        fight.Add<DefendIronclad>();
        for (var i = 0; i < 3; i++) fight.Add<StrikeIronclad>(PileType.Draw);
        fight.Add<StrikeIronclad>(PileType.Discard);
        fight.Add<DefendIronclad>(PileType.Discard);
        fight.Add<StrikeIronclad>(PileType.Exhaust);
        fight.Add<DefendIronclad>(PileType.Exhaust);

        var aimed = card.TargetType switch
        {
            TargetType.AnyEnemy => enemy,
            TargetType.AnyAlly => fight.Teammates[0].Creature,
            _ => null,
        };
        if (card.DynamicVars[key] is not CalculatedVar calculated) return "not a calculated value";
        var game = calculated.Calculate(aimed);

        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var targetId = card.TargetType switch
        {
            TargetType.AnyEnemy => ids[enemy],
            TargetType.AnyAlly => Who.Teammate(teammateIndex: 0),
            _ => Who.None,
        };
        var play = SimAdapter.Play(card, fight.Me, fight.Combat, ids, targetId);
        decimal simulated;
        if (calculated is CalculatedDamageVar or CalculatedHitCountVar)
        {
            // The attack carrying the count, its damage taken as the base alone (no damage terms: the board's Vulnerable and Weak are there for the
            // counts), and no board's number to fall back on: a count the simulator can't tell gives the CalculationBase, which shows.
            var probed = 0;
            play.Body = Probed(play.Body, ref probed);
            if (probed != 1) return $"the adapter's play carries {probed} attacks with the count";
            SimEngine.ApplyPlayTo(start, play, out var branches, out _);
            var dealt = branches.Select(branch => enemy.CurrentHp - branch.Enemy(ids[enemy])!.Hp).Distinct().ToList();
            if (dealt.Count != 1) return $"the branches deal {string.Join(", ", dealt)}";
            simulated = dealt[0];
            // A hit count: the hits its damage, each its base alone, made (no hit-count hook on the board: the game's count is its hits).
            if (calculated is CalculatedHitCountVar)
                simulated = Flattened(play.Body).OfType<AttackAction>().Single(attack => attack.HitsKept != null).Damage.Base is var each and > 0 ? dealt[0] / each : -1;
            // Damage below 0 deals nothing, as the game's does.
            game = Math.Max(0, game);
        }
        else if (calculated is CalculatedBlockVar)
        {
            // The block the players gain on a board where nothing changes a block gain.
            SimEngine.ApplyPlayTo(start, play, out var branches, out _);
            var before = fight.Teammates.Prepend(fight.Me).Sum(player => (int)player.Creature.Block);
            var gained = branches.Select(branch => branch.Teammates.Prepend(branch.You).Sum(player => player.Block) - before).Distinct().ToList();
            if (gained.Count != 1) return $"the branches gain {string.Join(", ", gained)}";
            simulated = gained[0];
        }
        else return $"a {calculated.GetType().Name} the check doesn't read";
        return simulated == game ? null : $"the simulator gives {simulated}, the game {game}";
    }

    /// <summary>The actions and those inside them.</summary>
    private static IEnumerable<SimAction> Flattened(IEnumerable<SimAction> actions) =>
        actions.SelectMany(action => action is WhenAction guarded ? Flattened(guarded.Then).Prepend(action) : new[] { action });

    /// <summary>
    /// The actions, each attack carrying a kept count (DamageSpec.Multiplied, or its hits: AttackAction.HitsKept) dealing its base alone: Fixed, without
    /// the board's numbers.
    /// </summary>
    private static List<SimAction> Probed(IReadOnlyList<SimAction> actions, ref int probed)
    {
        var result = new List<SimAction>();
        foreach (var action in actions)
            switch (action)
            {
                case AttackAction attack when attack.Damage.Multiplied != null || attack.HitsKept != null:
                    probed++;
                    result.Add(attack with { Damage = attack.Damage with { Fixed = true, BaseOn = null, Captured = null } });
                    break;
                case WhenAction guarded:
                    result.Add(guarded with { Then = Probed(guarded.Then, ref probed) });
                    break;
                default:
                    result.Add(action);
                    break;
            }
        return result;
    }
}
