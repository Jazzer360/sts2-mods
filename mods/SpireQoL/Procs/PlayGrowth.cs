using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Procs;

/// <summary>
/// What a card's own numbers gain with each play of it (decision #160), so a replay (Echo Form, Burst) has the numbers the game
/// gives it: read from the card's code and its enchantment's, not from a list. The card's play adding its Increase value to its own
/// damage after the attack (Rampage, The Ball; Claw and Maul through their helper, The Scythe through its own property's setter): that
/// much more damage each play; to its block after its block (Genetic Algorithm): that much more block. Claw and Maul add it to every card
/// of their class in the fight (AllCards.OfType of their own class: decision #609), the rest to themselves. Its
/// enchantment raising its own number when the card is played (Goopy's Amount: block; Momentum's extra damage by its Amount): that
/// much more each play. Its enchantment turning itself off when the card is played (Vigorous: Status = Disabled in
/// AfterCardPlayed, and its bonus is 0 when not Normal): only the first play has its bonus. A play that changes its own numbers some
/// other way (Thrash: the exhausted card's damage) can't be told, so a replay of it is not modelled (Unmodelled).
/// </summary>
internal static class PlayGrowth
{
    /// <summary>EnchantFirstPlayOnly: the enchantment's bonus (its captured terms) is on the first play only.</summary>
    public sealed record Growth(decimal Damage, decimal Block, string? Unmodelled, bool EnchantFirstPlayOnly = false)
    {
        public static readonly Growth None = new(0m, 0m, null);
    }

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>How the card's own play changes its numbers.</summary>
    private enum CardGrowth { None, DamageByIncrease, BlockByIncrease, Unreadable }

    /// <summary>A card class's own growth as its play reads (ReadCard): how, and whether every card of its class in the fight grows with it (decision #609).</summary>
    private sealed record CardRead(CardGrowth Growth, bool EveryCopy);

    /// <summary>
    /// What the card's own play adds to its damage and block for its later plays (its Increase; not its enchantment's), whether it adds it to every card of
    /// its class in the fight too (Claw's AllCards.OfType&lt;Claw&gt;()), and whether it changes them in a way that can't be read (Thrash): decision #609.
    /// </summary>
    public sealed record OwnGrowth(decimal Damage, decimal Block, bool EveryCopy, bool Unreadable)
    {
        public static readonly OwnGrowth None = new(0m, 0m, EveryCopy: false, Unreadable: false);
    }

    /// <summary>
    /// How an enchantment's play hooks change the number it adds: by a constant, by its Amount, turning itself off (its bonus on
    /// the first play only), or a way that can't be read.
    /// </summary>
    private sealed record EnchantGrowth(bool Damage, bool Block, int? ByConstant, bool ByAmount, bool Unreadable, bool DisablesItself = false);

    private static readonly ConcurrentDictionary<Type, CardRead> CardCache = new();
    private static readonly ConcurrentDictionary<Type, EnchantGrowth?> EnchantCache = new();

    public static Growth Of(CardModel card)
    {
        decimal damage = 0m, block = 0m;
        string? unmodelled = null;
        var firstPlayOnly = false;
        var own = OwnOf(card);
        (damage, block) = (own.Damage, own.Block);
        if (own.Unreadable) unmodelled = "its damage or block changes with each play";
        if (card.Enchantment is { } enchantment && EnchantCache.GetOrAdd(enchantment.GetType(), ReadEnchantment) is { } grows)
        {
            if (grows.Unreadable) unmodelled ??= $"its enchantment ({enchantment.GetType().Name}) changes its numbers with each play";
            else if (grows.DisablesItself) firstPlayOnly = true;
            else
            {
                var each = grows.ByConstant ?? (grows.ByAmount ? enchantment.Amount : 0);
                if (grows.Damage) damage += each;
                if (grows.Block) block += each;
            }
        }
        return damage == 0m && block == 0m && unmodelled == null && !firstPlayOnly ? Growth.None : new Growth(damage, block, unmodelled, firstPlayOnly);
    }

    /// <summary>The card's own play's growth (OwnGrowth), its amount its Increase as the card holds it now.</summary>
    public static OwnGrowth OwnOf(CardModel card)
    {
        var read = CardCache.GetOrAdd(card.GetType(), ReadCard);
        var increase = card.DynamicVars.TryGetValue(ValueKeys.Increase, out var value) ? value.BaseValue : 0m;
        return read.Growth switch
        {
            CardGrowth.DamageByIncrease => new OwnGrowth(increase, 0m, read.EveryCopy, Unreadable: false),
            CardGrowth.BlockByIncrease => new OwnGrowth(0m, increase, read.EveryCopy, Unreadable: false),
            CardGrowth.Unreadable => new OwnGrowth(0m, 0m, read.EveryCopy, Unreadable: true),
            _ => OwnGrowth.None,
        };
    }

    /// <summary>
    /// The card's play, and the card's own methods and property setters it calls, at any depth (Claw's BuffFromClawPlay; The Scythe's BuffFromPlay,
    /// UpdateDamage and CurrentDamage's setter; decision #613: three deep before, which The Scythe's chain just reached): a DynamicVar's value changed (its
    /// BaseValue set, UpgradeValueBy, ResetToBase) with its Damage read and the "Increase" value loaded, after its attack, is damage growth by Increase; with
    /// its Block read and not its Damage, after its block, block growth by Increase; any other change on its damage or block can't be read. A call of
    /// Enumerable.OfType of its own class in the play (AllCards.OfType&lt;Claw&gt;()) makes it every copy's (decision #609). Read with
    /// <paramref name="read"/>: the loaded game's code, or a branch's assembly file in the tests.
    /// </summary>
    internal static string ReadOf(Type cardType, Func<MethodBase, List<CodeOp>> read) => Describe(ReadCard(cardType, read));

    private static CardRead ReadCard(Type cardType) => ReadCard(cardType, RuntimeCode.Read);

    private static CardRead ReadCard(Type cardType, Func<MethodBase, List<CodeOp>> read)
    {
        try
        {
            bool setsBase = false, damage = false, blockVar = false, increase = false, afterNumbers = true, everyCopy = false;
            var visited = new Dictionary<MethodBase, bool>();
            foreach (var method in CardCode.OnPlayMethods(cardType))
            {
                var instructions = read(method);
                var lastNumbers = instructions.FindLastIndex(instruction => instruction.Member is { Kind: CodeMemberKind.Method } called
                    && (called.Name == "Execute" && called.DeclaringType.StartsWith("AttackCommand", StringComparison.Ordinal) || called.Name == "GainBlock" && called.DeclaringType == "CreatureCmd"));
                for (var i = 0; i < instructions.Count; i++)
                {
                    var instruction = instructions[i];
                    if (instruction.OpCode == OpCodes.Ldstr && instruction.Text == "Increase") increase = true;
                    if (instruction.Member is not { Kind: CodeMemberKind.Method } called) continue;
                    if (called.Name == "get_Damage") damage = true;
                    if (called.Name == "get_Block") blockVar = true;
                    if (called is { Name: "OfType", GenericArguments: [var typeArgument] } && typeArgument == cardType.Name) everyCopy = true;
                    var writes = ChangesAVar(called) || OwnMethods(cardType, called).Any(own => ChangesAVar(own, cardType, read, visited));
                    if (!writes) continue;
                    setsBase = true;
                    if (i < lastNumbers) afterNumbers = false;
                }
            }
            if (!setsBase || !(damage || blockVar)) return new CardRead(CardGrowth.None, EveryCopy: false);
            var growth = !increase || !afterNumbers ? CardGrowth.Unreadable
                : damage && !blockVar ? CardGrowth.DamageByIncrease
                : blockVar && !damage ? CardGrowth.BlockByIncrease
                : CardGrowth.Unreadable;
            return new CardRead(growth, everyCopy);
        }
        catch
        {
            return new CardRead(CardGrowth.None, EveryCopy: false); // unreadable code: nothing found
        }
    }

    /// <summary>
    /// Every change the card's play makes to a DynamicVar's value (decision #613: the scan the reader is held to), followed wider than the reader goes:
    /// through every method of the card's own class, the types nested in it and the classes it's built on (CardModel), at any depth. Each as
    /// "Var at depth N (Class.Method)": the var named just before it (DynamicVars.Damage, ["Increase"]; "?" where none is), how many calls below the play.
    /// </summary>
    internal static IReadOnlyList<string> PlayChanges(Type cardType, Func<MethodBase, List<CodeOp>> read)
    {
        var owners = new HashSet<string>(StringComparer.Ordinal) { cardType.Name };
        foreach (var nested in CardCode.NestedTypes(cardType)) owners.Add(nested.Name);
        var bases = new List<Type>();
        for (var current = cardType.BaseType; current != null && current.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true; current = current.BaseType)
        {
            owners.Add(current.Name);
            bases.Add(current);
        }
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<MethodBase>();
        var queue = new Queue<(MethodBase Method, int Depth)>(CardCode.OnPlayMethods(cardType).Select(method => (method, 0)));
        while (queue.Count > 0)
        {
            var (method, depth) = queue.Dequeue();
            if (!seen.Add(method)) continue;
            List<CodeOp> instructions;
            try { instructions = read(method); }
            catch { continue; }
            for (var i = 0; i < instructions.Count; i++)
            {
                if (instructions[i].Member is not { Kind: CodeMemberKind.Method } called) continue;
                if (ChangesAVar(called)) found.Add($"{VarBefore(instructions, i)} at depth {depth} ({method.DeclaringType?.Name}.{method.Name})");
                if (!owners.Contains(called.DeclaringType)) continue;
                foreach (var type in bases.Prepend(cardType).Concat(CardCode.NestedTypes(cardType)).Where(type => type.Name == called.DeclaringType))
                foreach (var callee in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All))
                             .Where(candidate => candidate.Name == called.Name && candidate.GetParameters().Length == called.ParameterCount && candidate.GetMethodBody() != null))
                    queue.Enqueue((callee, depth + 1));
            }
        }
        return found.ToList();
    }

    /// <summary>
    /// The DynamicVar a change at <paramref name="at"/> is made on, as "Var of Model": in its statement (from the last store, pop, branch or call that leaves
    /// nothing before it), the first model's DynamicVars read (CardModel's: the card's own; PowerModel's: Monologue's power) and the var read from it (its
    /// getter's name, or an indexer's text). "?" where none is.
    /// </summary>
    private static string VarBefore(IReadOnlyList<CodeOp> instructions, int at)
    {
        var start = at - 1;
        while (start >= 0 && !EndsAStatement(instructions[start])) start--;
        string? model = null;
        for (var i = start + 1; i < at; i++)
        {
            if (instructions[i].Member is not { Kind: CodeMemberKind.Method } getter) continue;
            if (model == null)
            {
                if (getter.Name == "get_DynamicVars") model = getter.DeclaringType;
                continue;
            }
            if (getter.DeclaringType != "DynamicVarSet" || !getter.Name.StartsWith("get_", StringComparison.Ordinal)) continue;
            if (getter.Name != "get_Item") return $"{getter.Name["get_".Length..]} of {model}";
            for (var j = i - 1; j > start; j--)
                if (instructions[j].OpCode == OpCodes.Ldstr) return $"{instructions[j].Text} of {model}";
            return $"? of {model}";
        }
        return "?";
    }

    /// <summary>An instruction after which the stack is empty in compiled C# (a store, a pop, a branch, a call that leaves nothing).</summary>
    private static bool EndsAStatement(CodeOp instruction) =>
        instruction.OpCode.Name is { } name && (name.StartsWith("stloc", StringComparison.Ordinal) || name.StartsWith("stfld", StringComparison.Ordinal) || name.StartsWith("starg", StringComparison.Ordinal)
            || name == "pop" || name == "ret")
        || instruction.IsBranch
        || instruction.Member is { Kind: CodeMemberKind.Method, ReturnsValue: false, Name: not ".ctor" } && instruction.IsCall;

    /// <summary>A call that changes a DynamicVar's value (its BaseValue's setter, UpgradeValueBy, ResetToBase).</summary>
    internal static bool ChangesAVar(CodeMember called) => called.Kind == CodeMemberKind.Method && called.Name is "set_BaseValue" or "UpgradeValueBy" or "ResetToBase"
        && called.DeclaringType.EndsWith("Var", StringComparison.Ordinal);

    /// <summary>The card class's own methods a call names (its property setters included), by name and parameter count.</summary>
    internal static IEnumerable<MethodBase> OwnMethods(Type cardType, CodeMember called) =>
        called.Kind == CodeMemberKind.Method && called.DeclaringType == cardType.Name
            ? cardType.GetMethods(All).Where(method => method.Name == called.Name && method.GetParameters().Length == called.ParameterCount)
            : Enumerable.Empty<MethodBase>();

    /// <summary>The card's own method changes a DynamicVar's value, itself or through the card's own methods and setters it calls, at any depth.</summary>
    private static bool ChangesAVar(MethodBase method, Type cardType, Func<MethodBase, List<CodeOp>> read, Dictionary<MethodBase, bool> visited)
    {
        // Each method once: a call it makes back into itself (or into one still being read) adds nothing.
        if (visited.TryGetValue(method, out var known)) return known;
        visited[method] = false;
        bool changes;
        try
        {
            changes = read(method).Any(instruction => instruction.Member is { } called
                && (ChangesAVar(called) || OwnMethods(cardType, called).Any(own => ChangesAVar(own, cardType, read, visited))));
        }
        catch
        {
            changes = false;
        }
        return visited[method] = changes;
    }

    /// <summary>
    /// The enchantment's OnPlay and AfterCardPlayed (with their state machines) setting one of its own properties to itself plus
    /// a constant or its Amount (Goopy's Amount++, Momentum's ExtraDamage += Amount), when it adds to the card's damage or block
    /// (EnchantDamageAdditive, EnchantBlockAdditive); one that also multiplies, or sets them another way, can't be read. Setting its
    /// Status (Vigorous: Disabled) when every one of its damage and block hooks reads its Status: its bonus is on the first play only.
    /// </summary>
    private static EnchantGrowth? ReadEnchantment(Type enchantmentType)
    {
        try
        {
            var damage = Overrides(enchantmentType, nameof(EnchantmentModel.EnchantDamageAdditive));
            var block = Overrides(enchantmentType, nameof(EnchantmentModel.EnchantBlockAdditive));
            var multiplies = Overrides(enchantmentType, nameof(EnchantmentModel.EnchantDamageMultiplicative)) || Overrides(enchantmentType, nameof(EnchantmentModel.EnchantBlockMultiplicative));
            if (!damage && !block) return null;
            var increments = new List<(int? Constant, bool Amount)>();
            var disables = false;
            foreach (var method in PlayHooks(enchantmentType))
            {
                var instructions = SpireQoL.Diagnostics.GameCode.Instructions(method);
                for (var i = 0; i < instructions.Count; i++)
                {
                    if (instructions[i].operand is not MethodInfo { Name: var setter } called || !setter.StartsWith("set_", StringComparison.Ordinal)
                        || called.DeclaringType == null || !called.DeclaringType.IsAssignableFrom(enchantmentType)) continue;
                    if (setter == "set_Status")
                    {
                        disables = true;
                        continue;
                    }
                    var addend = i >= 2 && instructions[i - 1].opcode == OpCodes.Add ? instructions[i - 2] : null;
                    if (addend != null && ConstantOf(addend) is { } constant) increments.Add((constant, false));
                    else if (addend?.operand is MethodInfo { Name: "get_Amount" }) increments.Add((null, true));
                    else increments.Add((null, false));
                }
            }
            if (disables)
            {
                // Its bonus stops with its Status only if every damage and block hook it overrides reads it.
                var readsStatus = NumberHooks(enchantmentType).All(hook => SpireQoL.Diagnostics.GameCode.Instructions(hook)
                    .Any(instruction => instruction.operand is MethodInfo { Name: "get_Status" }));
                return new EnchantGrowth(damage, block, null, false, Unreadable: increments.Count > 0 || !readsStatus, DisablesItself: true);
            }
            if (increments.Count == 0) return null;
            var first = increments[0];
            var readable = !multiplies && (first.Constant != null || first.Amount) && increments.All(increment => increment == first);
            return new EnchantGrowth(damage, block, first.Constant, first.Amount, Unreadable: !readable);
        }
        catch
        {
            return null; // unreadable code: nothing found
        }
    }

    private static readonly string[] NumberHookNames =
    {
        nameof(EnchantmentModel.EnchantDamageAdditive), nameof(EnchantmentModel.EnchantDamageMultiplicative),
        nameof(EnchantmentModel.EnchantBlockAdditive), nameof(EnchantmentModel.EnchantBlockMultiplicative),
    };

    /// <summary>The damage and block hooks the enchantment overrides.</summary>
    private static IEnumerable<MethodInfo> NumberHooks(Type type) =>
        type.GetMethods(All).Where(method => NumberHookNames.Contains(method.Name) && method.GetBaseDefinition().DeclaringType != type);

    private static bool Overrides(Type type, string name) =>
        type.GetMethods(All).Any(method => method.Name == name && method.GetBaseDefinition().DeclaringType != type);

    private static IEnumerable<MethodBase> PlayHooks(Type type)
    {
        string[] names = { nameof(EnchantmentModel.OnPlay), nameof(EnchantmentModel.AfterCardPlayed) };
        return type.GetMethods(All).Where(method => names.Contains(method.Name)).Cast<MethodBase>()
            .Concat(CardCode.NestedTypes(type)
                .Where(nested => names.Any(name => nested.Name.Contains("<" + name + ">")) && typeof(IAsyncStateMachine).IsAssignableFrom(nested))
                .Select(nested => nested.GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), All))
                .Where(method => method != null)
                .Cast<MethodBase>());
    }

    /// <summary>What a card class's play reads as (the card scan's check): None, DamageByIncrease, BlockByIncrease or Unreadable, and ", every copy".</summary>
    internal static string ReadOf(Type cardType) => Describe(CardCache.GetOrAdd(cardType, ReadCard));

    private static string Describe(CardRead read) => read.Growth == CardGrowth.None ? "None" : read.Growth + (read.EveryCopy ? ", every copy" : "");

    /// <summary>What an enchantment class's play hooks read as (the scan's check): null when its numbers don't change with a play.</summary>
    internal static string? EnchantmentRead(Type enchantmentType) => EnchantCache.GetOrAdd(enchantmentType, ReadEnchantment) is { } grows
        ? (grows.Unreadable ? "unreadable" : (grows.Damage ? "damage" : "") + (grows.Block ? "block" : "")
            + (grows.DisablesItself ? " on the first play only" : " by " + (grows.ByAmount ? "Amount" : grows.ByConstant.ToString())))
        : null;

    private static int? ConstantOf(HarmonyLib.CodeInstruction instruction)
    {
        var opcode = instruction.opcode;
        if (opcode == OpCodes.Ldc_I4_1) return 1;
        if (opcode == OpCodes.Ldc_I4_2) return 2;
        if (opcode == OpCodes.Ldc_I4_3) return 3;
        if (opcode == OpCodes.Ldc_I4_4) return 4;
        if (opcode == OpCodes.Ldc_I4_5) return 5;
        if (opcode == OpCodes.Ldc_I4_S && instruction.operand is sbyte small) return small;
        if (opcode == OpCodes.Ldc_I4 && instruction.operand is int big) return big;
        return null;
    }
}
