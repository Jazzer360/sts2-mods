using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Runs;
using SpireQoL.Features;
using Xunit;
using OpCodes = System.Reflection.Emit.OpCodes;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The card reading reads the cards an option's code names by class and the pools it uses without a reward from its program (decision #772): a property
/// or a method of its model's own read as its own program (the Trash Heap's Cards, Archaic Tooth's TranscendenceUpgrades), a pool in no reward (the
/// Museum's curses). Before, those were read from the code's instructions, every body the reading read with the calls it makes into its own model's
/// code. That walk is kept here as the check: over every event option and every relic's obtaining on the installed game, the program names the same
/// cards and the same pools, in the same order, for each character, but where it reads the code closer than the walk could, each such difference
/// reviewed with its reason (<see cref="Deliberate"/>, decision #775).
/// </summary>
[Collection(GameFightCollection.Name)]
public class OptionCardsCodeTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>What the instructions name: the cards by class, and each pool used without a reward with the call that gave its character (null: none).</summary>
    private sealed class Named
    {
        public readonly HashSet<Type> Cards = new();
        public readonly List<(MethodBase Pool, MethodBase? Character, Type? In)> Pools = new();
    }

    private static Type? OuterType(MethodBase body)
    {
        var type = body.DeclaringType;
        while (type?.DeclaringType != null) type = type.DeclaringType;
        return type;
    }

    private static bool IsWithin(Type type, Type owner)
    {
        var root = owner;
        while (root.DeclaringType != null) root = root.DeclaringType;
        for (var other = type; other != null; other = other.DeclaringType)
            if (other == root) return true;
        return false;
    }

    /// <summary>The walk the card reading made before decision #772: every body of the game's models' code the reading read, each with its calls into its own model's code.</summary>
    private static Named NamedInCode(OptionReading reading)
    {
        var named = new Named();
        var seen = new HashSet<MethodBase>();
        foreach (var code in reading.Code)
            if (OuterType(code.Body)?.Namespace is { } space && (space.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) || space.StartsWith("MegaCrit.Sts2.Core.Events", StringComparison.Ordinal)))
                NamedIn(code.Body, OuterType(code.Body)!, named, seen, depth: 0);
        return named;
    }

    private static void NamedIn(MethodBase method, Type owner, Named named, HashSet<MethodBase> seen, int depth)
    {
        var body = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType.GetMethod("MoveNext", Instance) ?? method;
        if (depth > 6 || !seen.Add(body)) return;
        List<CodeInstruction> code;
        try { code = SpireQoL.Diagnostics.GameCode.Instructions(body); }
        catch { return; }
        var pools = new List<(MethodBase, MethodBase?, Type?)>();
        MethodBase? character = null;
        for (var index = 0; index < code.Count; index++)
        {
            var ins = code[index];
            if (ins.operand is not MethodBase called || called.DeclaringType is not { } type) continue;
            if (ins.opcode != OpCodes.Call && ins.opcode != OpCodes.Callvirt && ins.opcode != OpCodes.Newobj) continue;
            if (called.Name == "get_CardPool" && typeof(CharacterModel).IsAssignableFrom(type)) { if (!Compared(code, index) && !Returned(code, index)) pools.Add((called, character, OuterType(body))); }
            else if (type == typeof(ModelDb) && called is MethodInfo { IsGenericMethod: true } poolMethod && poolMethod.Name == nameof(ModelDb.CardPool)) pools.Add((called, null, OuterType(body)));
            else if (called is MethodInfo { IsGenericMethod: true } generic && generic.Name is "Card" or "CreateCard" or "TransformTo"
                     && generic.GetGenericArguments()[0] is { } card && typeof(CardModel).IsAssignableFrom(card) && !card.IsAbstract && !card.IsGenericParameter)
                named.Cards.Add(card);
            else if (type == typeof(CardCreationOptions) && (called.IsConstructor || called is MethodInfo { IsStatic: true } factory && factory.ReturnType == type))
                pools.Clear();
            if (called is MethodInfo { ReturnType: var returned } && typeof(CharacterModel).IsAssignableFrom(returned)) character = called;
        }
        named.Pools.AddRange(pools);
        foreach (var ins in code)
            if (ins.operand is MethodBase { DeclaringType: { } declaring } inner && (ins.opcode == OpCodes.Call || ins.opcode == OpCodes.Callvirt) && IsWithin(declaring, owner))
                NamedIn(inner, owner, named, seen, depth + 1);
    }

    private static bool Compared(List<CodeInstruction> code, int index)
    {
        if (index + 1 >= code.Count) return false;
        var next = code[index + 1];
        return next.opcode == OpCodes.Ceq || next.opcode == OpCodes.Cgt_Un || next.opcode == OpCodes.Beq || next.opcode == OpCodes.Beq_S
               || next.opcode == OpCodes.Bne_Un || next.opcode == OpCodes.Bne_Un_S || next.operand is MethodInfo { Name: "op_Equality" or "op_Inequality" or "Equals" };
    }

    private static bool Returned(List<CodeInstruction> code, int index) => index + 1 < code.Count && code[index + 1].opcode == OpCodes.Ret;

    /// <summary>A pool the instructions name, as it is for <paramref name="me"/>: the game's, or a character's (yours, or the model's own on the objects its code runs on).</summary>
    private static CardPoolModel? PoolOf((MethodBase Pool, MethodBase? Character, Type? In) source, Player me, IReadOnlyList<object> holders)
    {
        try
        {
            if (source.Pool.Name != "get_CardPool") return ((MethodInfo)source.Pool).Invoke(null, null) as CardPoolModel;
            if (source.Character == null || typeof(Player).IsAssignableFrom(source.Character.DeclaringType)) return me.Character.CardPool;
            if (source.Character.IsStatic) return (source.Character.Invoke(null, null) as CharacterModel)?.CardPool;
            foreach (var on in holders)
                if (source.Character.DeclaringType!.IsInstanceOfType(on)) return (source.Character.Invoke(on, null) as CharacterModel)?.CardPool;
        }
        catch { /* not told */ }
        return null;
    }

    private static Player PlayerOf<T>() where T : CharacterModel
    {
        var me = OptionCardsSnapshotTests.Ironclad();
        typeof(Player).GetField("<Character>k__BackingField", Instance)!.SetValue(me, ModelDb.Character<T>());
        return me;
    }

    private static IEnumerable<(string Label, OptionReading Reading, object? Target, object? Relic)> Readings()
    {
        var canonical = ModelDb.AllEvents.Concat(ModelDb.AllAncients).GroupBy(model => model.GetType()).ToDictionary(group => group.Key, group => group.First());
        foreach (var eventType in typeof(EventModel).Assembly.GetTypes()
                     .Where(type => !type.IsAbstract && !type.IsNested && typeof(EventModel).IsAssignableFrom(type) && type.Namespace?.EndsWith(".Mocks", StringComparison.Ordinal) != true)
                     .OrderBy(type => type.Name, StringComparer.Ordinal))
            foreach (var (handler, relic) in OptionReader.Game.Options(eventType))
                yield return (eventType.Name + "." + handler.Name + (relic != null ? " [" + relic.Name + "]" : ""), OptionReader.Game.Read(handler, relic),
                    TargetOf(handler, canonical.GetValueOrDefault(eventType)), relic == null ? null : ModelDb.AllRelics.First(model => model.GetType() == relic));
        foreach (var relic in typeof(RelicModel).Assembly.GetTypes().Where(type => !type.IsAbstract && typeof(RelicModel).IsAssignableFrom(type) && type.Namespace == "MegaCrit.Sts2.Core.Models.Relics")
                     .OrderBy(type => type.Name, StringComparer.Ordinal))
            if (relic.GetMethod("AfterObtained", Instance | BindingFlags.DeclaredOnly) != null)
                yield return ("relic " + relic.Name, OptionReader.Game.ReadObtained(relic), null, ModelDb.AllRelics.FirstOrDefault(each => each.GetType() == relic));
    }

    private static object? TargetOf(MethodBase handler, EventModel? canonical)
    {
        if (handler.IsStatic || handler.DeclaringType is not { } declaring) return null;
        if (canonical != null && declaring.IsInstanceOfType(canonical)) return canonical;
        if (declaring.IsGenericTypeDefinition) return null;
        var closure = RuntimeHelpers.GetUninitializedObject(declaring);
        if (declaring.GetFields(Instance).FirstOrDefault(field => field.Name.EndsWith("__this", StringComparison.Ordinal)) is { } outer && canonical != null && outer.FieldType.IsInstanceOfType(canonical))
            outer.SetValue(closure, canonical);
        return closure;
    }

    /// <summary>
    /// Where the program reads a relic's code closer than the walk could (decision #775), and why: the cards the walk named that the program doesn't give,
    /// and whether the pools the walk named in the relic's own code are each the one card a First of it finds instead. Each must still differ: a reviewed
    /// difference the program no longer makes, or one that isn't the walk's, fails here.
    /// </summary>
    private static readonly Dictionary<Type, (Func<IReadOnlyCollection<Type>> Cards, bool PoolsAreFirstOf, string Why)> Deliberate = new()
    {
        [typeof(MegaCrit.Sts2.Core.Models.Relics.LargeCapsule)] = (() => new[] { typeof(MegaCrit.Sts2.Core.Models.Cards.StrikeIronclad), typeof(MegaCrit.Sts2.Core.Models.Cards.DefendIronclad) }, PoolsAreFirstOf: true,
            "its Strike and Defend for the test character (TestMode.IsOn && character is Deprived) are only test mode's; its Basic Strike and Defend are "
            + "the one card First(character.CardPool.AllCards, filter) finds in your character's pool, not the pool"),
        [typeof(MegaCrit.Sts2.Core.Models.Relics.ArchaicTooth)] = (TranscendenceKeys, PoolsAreFirstOf: false,
            "TranscendenceUpgrades' keys are the starter cards it's looked up by (ContainsKey, TryGetValue's test); only its values are made (TryGetValue's out value)"),
    };

    /// <summary>The cards Archaic Tooth's TranscendenceUpgrades is keyed by (by their ids), as the installed game has them.</summary>
    private static IReadOnlyCollection<Type> TranscendenceKeys()
    {
        var upgrades = (System.Collections.IDictionary)typeof(MegaCrit.Sts2.Core.Models.Relics.ArchaicTooth).GetProperty("TranscendenceUpgrades", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        return upgrades.Keys.Cast<ModelId>().Select(id => ModelDb.AllCards.First(card => card.Id == id).GetType()).ToList();
    }

    [Fact]
    public void TheProgramNamesTheCardsAndPoolsTheCodeNames()
    {
        GameModels.EnsureLoaded();
        var players = new[] { PlayerOf<Ironclad>(), PlayerOf<Silent>(), PlayerOf<Defect>(), PlayerOf<Necrobinder>(), PlayerOf<Regent>() };
        var differ = new List<string>();
        var named = 0;
        var reviewedSeen = new HashSet<Type>();
        foreach (var (label, reading, target, relic) in Readings())
        {
            var cards = RunReminders.CardsFrom(reading).For(target, relic, Array.Empty<object>());
            var code = NamedInCode(reading);
            // What the reading adds to the cards named either way: the cards its program makes by class, less those a helper names on a condition.
            var codeCards = code.Cards.Concat(reading.Made.Select(made => typeof(CardModel).Assembly.GetTypes().FirstOrDefault(type => type.Name == made && typeof(CardModel).IsAssignableFrom(type) && !type.IsAbstract))
                .OfType<Type>()).ToHashSet();
            codeCards.ExceptWith(cards.OnConditionRead);
            var programCards = cards.FixedRead.ToHashSet();
            var codePoolSources = code.Pools.ToList();
            if (relic?.GetType() is { } relicType && Deliberate.TryGetValue(relicType, out var deliberate))
            {
                reviewedSeen.Add(relicType);
                var reviewedCards = deliberate.Cards();
                if (!reviewedCards.All(codeCards.Contains) || reviewedCards.Any(programCards.Contains))
                    differ.Add($"{label}: reviewed as the walk naming {string.Join(",", reviewedCards.Select(card => card.Name).OrderBy(name => name))} and the program not, which no longer holds ({deliberate.Why})");
                codeCards.ExceptWith(reviewedCards);
                if (deliberate.PoolsAreFirstOf)
                {
                    var own = codePoolSources.Where(source => source.In == relicType).ToList();
                    if (own.Count == 0 || players.Any(me => cards.FirstOfRead(me).Count == 0))
                        differ.Add($"{label}: reviewed as the walk's pools being the one card a First finds, which no longer holds ({deliberate.Why})");
                    codePoolSources = codePoolSources.Except(own).ToList();
                }
            }
            if (!programCards.SetEquals(codeCards))
                differ.Add($"{label}: cards {string.Join(",", programCards.Select(card => card.Name).OrderBy(name => name))} where the code names {string.Join(",", codeCards.Select(card => card.Name).OrderBy(name => name))}");
            foreach (var me in players)
            {
                var programPools = cards.LoosePoolsFor(me).Select(pool => pool?.GetType().Name ?? "?").ToList();
                var codePools = codePoolSources.Select(source => PoolOf(source, me, cards.HoldersRead)?.GetType().Name ?? "?").ToList();
                if (!programPools.SequenceEqual(codePools))
                    differ.Add($"{label} ({me.Character.GetType().Name}): pools [{string.Join(",", programPools)}] where the code names [{string.Join(",", codePools)}]");
            }
            if (code.Cards.Count > 0 || code.Pools.Count > 0) named++;
        }
        Assert.True(named > 20, $"only {named} options name cards or pools: the walk reads nothing");
        Assert.True(Deliberate.Keys.All(reviewedSeen.Contains), "a reviewed difference names a relic no option reads: " + string.Join(", ", Deliberate.Keys.Except(reviewedSeen).Select(type => type.Name)));
        Assert.True(differ.Count == 0, "the program names other cards or pools than the code:\n" + string.Join("\n", differ.Take(60)));
    }
}
