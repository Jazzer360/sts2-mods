using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Whose powers they are, read from the game's code: which model classes name each power in a PowerCmd.Apply or a ModelDb.Power, so a sweep puts a power
/// only where a fight can (Skittish on the enemy that has it, never on you; a power no code applies nowhere). A monster's buff is its own and its debuff
/// yours; what your cards, relics and potions apply is yours when it's a buff and either side's when it's a debuff; what a power applies goes where that
/// power can be. A card only a multiplayer run offers (Soulbound, on another player) puts nothing on a board of one player.
/// </summary>
internal static class PowerReach
{
    private static readonly Lazy<Dictionary<Type, HashSet<Type>>> Appliers = new(() =>
    {
        var appliers = new Dictionary<Type, HashSet<Type>>();
        foreach (var type in typeof(AbstractModel).Assembly.GetTypes().Where(type => type.Namespace?.Contains(".Models", StringComparison.Ordinal) == true && type.Namespace?.Contains("Mocks", StringComparison.Ordinal) != true))
        {
            var model = type;
            while (model.DeclaringType != null) model = model.DeclaringType;
            if (!typeof(AbstractModel).IsAssignableFrom(model)) continue;
            foreach (var method in type.GetMethods(AccessTools.all).Where(method => method.DeclaringType == type && method.GetMethodBody() != null && !method.ContainsGenericParameters))
                foreach (var instruction in PatchProcessor.GetOriginalInstructions(method))
                    if (instruction.operand is MethodInfo { IsGenericMethod: true } called && called.DeclaringType?.Name is "PowerCmd" or "ModelDb" && called.Name is "Apply" or "Power"
                        && called.GetGenericArguments()[0] is var power && typeof(PowerModel).IsAssignableFrom(power))
                    {
                        if (!appliers.TryGetValue(power, out var models)) appliers[power] = models = new HashSet<Type>();
                        models.Add(model);
                    }
        }
        return appliers;
    });

    private static readonly Dictionary<Type, MonsterModel?> Monsters = new();

    /// <summary>
    /// The monster whose own code gives it to itself (its class's powers may read it as that monster), the first by name that can join a fight on its own
    /// (some need what their encounter tells them); null for none.
    /// </summary>
    public static MonsterModel? MonsterOf(PowerModel power)
    {
        if (power.Type == PowerType.Debuff) return null;
        if (!Monsters.TryGetValue(power.GetType(), out var kept))
            Monsters[power.GetType()] = kept = ModelDb.Monsters.Where(monster => Appliers.Value.GetValueOrDefault(power.GetType())?.Contains(monster.GetType()) == true)
                .OrderBy(monster => monster.GetType().Name, StringComparer.Ordinal).FirstOrDefault(Joins);
        return kept;
    }

    private static bool Joins(MonsterModel monster)
    {
        try
        {
            using var fight = new HeadlessFight(ModelDb.Character<MegaCrit.Sts2.Core.Models.Characters.Ironclad>(), "JOINS", new[] { (monster, 50) });
            // One whose death asks for its partner (the Crusher's) can't be there alone.
            HeadlessFight.Finished(MegaCrit.Sts2.Core.Commands.CreatureCmd.Kill(fight.Combat.Enemies[0]));
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>The sides a creature with the power can be on.</summary>
    public static IReadOnlySet<CombatSide> SidesOf(PowerModel power) => SidesOf(power.GetType(), power.Type, new HashSet<Type>());

    private static HashSet<CombatSide> SidesOf(Type power, PowerType kind, HashSet<Type> asked)
    {
        var sides = new HashSet<CombatSide>();
        if (!asked.Add(power)) return sides;
        foreach (var applier in Appliers.Value.GetValueOrDefault(power) ?? new())
        {
            if (typeof(PowerModel).IsAssignableFrom(applier))
            {
                var from = SidesOf(applier, ModelDb.AllPowers.FirstOrDefault(model => model.GetType() == applier)?.Type ?? PowerType.None, asked);
                sides.UnionWith(from);
                if (kind == PowerType.Debuff && from.Count > 0) sides.UnionWith(new[] { CombatSide.Player, CombatSide.Enemy });
            }
            else if (typeof(CardModel).IsAssignableFrom(applier) && ModelDb.AllCards.FirstOrDefault(card => card.GetType() == applier)?.MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly) { }
            else if (typeof(MonsterModel).IsAssignableFrom(applier)) sides.Add(kind == PowerType.Debuff ? CombatSide.Player : CombatSide.Enemy);
            else
            {
                sides.Add(CombatSide.Player);
                if (kind == PowerType.Debuff) sides.Add(CombatSide.Enemy);
            }
        }
        return sides;
    }
}
