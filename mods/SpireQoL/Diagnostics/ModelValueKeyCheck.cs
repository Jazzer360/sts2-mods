using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using SpireQoL.Sim.Models;

namespace SpireQoL.Diagnostics;

/// <summary>
/// Every value key the simulator names, against the DynamicVars keys of the game class it reads. A model's own keys come from its
/// code (Var, VarTotal and PropsOf's key; RelicBlock's "Block", RelicDamageAll's and RelicDamageRandom's "Damage"); a SimEngine.Var
/// anywhere in the simulator that names its model by a literal ("InfusedCore") names that model's. A key its game class (the class named like the model, its canonical model's
/// DynamicVars on the installed game) doesn't have reads nothing, so the model runs on its fallback whatever the game holds:
/// Kunai read "Dexterity" where the key is "DexterityPower". On main's code (decision #805) each class's keys are read from its CanonicalVars
/// (<see cref="KeysFromCode"/>, the same keys the installed game's models hold), and the keys the mod names itself (<see cref="ValueKeys"/>, decision
/// #806: the adapter's, the proc rules', the audits' and the out-of-fight features') are held against the classes that give each on both branches.
/// ModelValueKeyTests runs it.
/// </summary>
internal static class ModelValueKeyCheck
{
    /// <summary>A value key the simulator names: whose values (the game's class name), the key, and the code naming it.</summary>
    internal readonly record struct ValueKey(string Model, string Key, string Where)
    {
        public override string ToString() => $"{Model}:{Key} ({Where})";
    }

    /// <summary>
    /// What the check found: how many keys it compared, the keys their game class doesn't have, the calls whose key or model it
    /// couldn't read (not a literal), and reviewed entries nothing names any more.
    /// </summary>
    internal sealed record Report(int Compared, List<ValueKey> Wrong, List<string> Unread, List<string> StaleReviews);

    /// <summary>
    /// Reviewed: a key ("Model:Key") that isn't one of its game class's DynamicVars on purpose (a value the adapter makes), and why.
    /// An entry nothing names any more fails the check (stale).
    /// </summary>
    internal static readonly Dictionary<string, string> Reviewed = new();

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>
    /// The check on the loaded game: each class's keys as its canonical model holds them (ModelDb), or read from its code where its values can't be
    /// made outside a run (<see cref="GameKeys"/>); a class whose keys are read neither way is unread.
    /// </summary>
    public static Report Run()
    {
        var unread = new List<string>();
        var named = Named(unread, specs: null);
        var gameTypes = CoverageLedger.ModelTypes().GroupBy(type => type.Name).ToDictionary(group => group.Key, group => group.ToList());
        HashSet<string>? KeysOf(string model)
        {
            if (!gameTypes.TryGetValue(model, out var types)) return null;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in types)
                if (GameKeys(type) is { } held) keys.UnionWith(held);
                else unread.Add($"{type.Name}: its values can't be made outside a run, and its CanonicalVars aren't read from its code");
            return keys;
        }
        return Compare(named, unread, KeysOf, everyClassThere: true);
    }

    /// <summary>
    /// The check on a branch's code (main's, decision #805): the keys the hand-written models name, and those of the branch's own read models
    /// (<paramref name="specs"/>), against each class's keys read from its code (<see cref="KeysFromCode"/>). A model whose class the branch doesn't have
    /// doesn't run there, so it's passed by; a class whose keys aren't read from its code is unread.
    /// </summary>
    public static Report Run(IEnumerable<Type> modelTypes, IEnumerable<ModelSpec> specs, Func<MethodBase, List<CodeOp>> read)
    {
        var unread = new List<string>();
        var named = Named(unread, specs);
        var gameTypes = modelTypes.GroupBy(type => type.Name).ToDictionary(group => group.Key, group => group.ToList());
        HashSet<string>? KeysOf(string model)
        {
            if (!gameTypes.TryGetValue(model, out var types)) return null;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in types)
                if (KeysFromCode(type, read) is { } fromCode) keys.UnionWith(fromCode);
                else unread.Add($"{type.Name}: its CanonicalVars aren't read from its code");
            return keys;
        }
        return Compare(named, unread, KeysOf, everyClassThere: false);
    }

    /// <summary>
    /// Each key named against its class's keys (<paramref name="keysOf"/>: null for a class the game doesn't have, unread where
    /// <paramref name="everyClassThere"/>), less the reviewed ones.
    /// </summary>
    private static Report Compare(List<ValueKey> named, List<string> unread, Func<string, HashSet<string>?> keysOf, bool everyClassThere)
    {
        var wrong = new List<ValueKey>();
        var stale = Reviewed.Keys.ToHashSet();
        var compared = 0;
        foreach (var valueKey in named.Distinct().OrderBy(key => key.ToString(), StringComparer.Ordinal))
        {
            if (keysOf(valueKey.Model) is not { } keys)
            {
                if (everyClassThere) unread.Add($"{valueKey}: no game class {valueKey.Model}");
                continue;
            }
            compared++;
            if (keys.Contains(valueKey.Key)) continue;
            if (Reviewed.ContainsKey($"{valueKey.Model}:{valueKey.Key}"))
            {
                stale.Remove($"{valueKey.Model}:{valueKey.Key}");
                continue;
            }
            wrong.Add(valueKey);
        }
        return new Report(compared, wrong, unread, stale.OrderBy(key => key, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// A game class's DynamicVars keys on the loaded game (decision #807): its canonical model's (<see cref="HeldKeys"/>), or, where its values can't be
    /// made outside a run (a var holding a localized title: Pael's Claw's Goopy, Galvanic's Galvanized), the keys its CanonicalVars make read from its
    /// code (<see cref="KeysFromCode"/>, as main's check reads every class). Null where neither reads them.
    /// </summary>
    internal static IReadOnlyCollection<string>? GameKeys(Type gameType) => HeldKeys(gameType) ?? KeysFromCode(gameType, RuntimeCode.Read);

    /// <summary>
    /// The DynamicVars keys a game class's canonical model holds (ModelDb), none when it has no canonical model or no values; null where its values can't
    /// be made outside a run (its CanonicalVars getter throws: a StringVar given an enchantment's or an affliction's localized title).
    /// </summary>
    internal static IReadOnlyCollection<string>? HeldKeys(Type gameType)
    {
        AbstractModel? canonical;
        try { canonical = ModelDb.GetByIdOrNull<AbstractModel>(ModelDb.GetId(gameType)); }
        catch { canonical = null; }
        if (canonical?.GetType().GetProperty(nameof(MegaCrit.Sts2.Core.Models.CardModel.DynamicVars), BindingFlags.Public | BindingFlags.Instance) is not { } property) return Array.Empty<string>();
        try
        {
            return property.GetValue(canonical) is IEnumerable<KeyValuePair<string, MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVar>> vars ? vars.Select(pair => pair.Key).ToList() : Array.Empty<string>();
        }
        catch (Exception) { return null; } // its values made only in a run (a localized title the tests' game can't format)
    }

    /// <summary>
    /// Every key the mod names itself (<see cref="ValueKeys"/>, decisions #805, #806) with each game class that gives it: the table's, and each relic
    /// counter's threshold with its relic (RelicSpecs' ThresholdVar).
    /// </summary>
    internal static IEnumerable<(string Key, string GivenBy)> OwnKeys() =>
        ValueKeys.GivenBy.SelectMany(entry => entry.Value.Select(givenBy => (entry.Key, givenBy)))
            .Concat(Data.RelicSpecs.All.Where(spec => spec.ThresholdVar != null).Select(spec => (spec.ThresholdVar!, spec.TypeName)))
            .Distinct().OrderBy(pair => pair.Item1, StringComparer.Ordinal).ThenBy(pair => pair.Item2, StringComparer.Ordinal);

    /// <summary>
    /// Each key the mod names itself (<paramref name="keys"/>: <see cref="OwnKeys"/>) its game class doesn't give on the branch of <paramref name="game"/>:
    /// a DynamicVar class whose own key (<see cref="VarClassKey"/>) isn't it, or a model whose CanonicalVars (read from its code) don't make it. A model
    /// or a var class the branch doesn't have passes: nothing there holds its key, so the mod's fallback is the branch's rule (main has no Judgement,
    /// whose threshold the adapter reads, and no HitCountVar: its multi-hit cards' counts are constants in their code, read as their Repeat or 1). The
    /// table names each class by nameof, so each is the installed game's. Empty where every key reads what the mod means.
    /// </summary>
    internal static List<string> OwnKeyIssues(Assembly game, IEnumerable<Type> modelTypes, Func<MethodBase, List<CodeOp>> read, IEnumerable<(string Key, string GivenBy)> keys)
    {
        var issues = new List<string>();
        var models = modelTypes.GroupBy(type => type.Name).ToDictionary(group => group.Key, group => group.ToList());
        foreach (var (key, givenBy) in keys)
        {
            if (game.GetType("MegaCrit.Sts2.Core.Localization.DynamicVars." + givenBy) != null)
            {
                if (VarClassKey(game, givenBy, read) is var own && own != key) issues.Add($"{key}: {givenBy}'s own key is {own ?? "not read from its code"}");
                continue;
            }
            if (models.TryGetValue(givenBy, out var types) && !types.Any(type => KeysFromCode(type, read)?.Contains(key) == true))
                issues.Add($"{key}: {givenBy}'s CanonicalVars don't make it");
        }
        return issues;
    }

    /// <summary>
    /// A game class's DynamicVars keys read from its code (decision #805), for a branch whose models can't be made (main's, in the catalog tests): each
    /// var its CanonicalVars getter makes (the nearest class up that declares one), by its key: the name its constructor is given (new IntVar("Threshold",
    /// 30)), a PowerVar&lt;T&gt;'s power (T), else its var class's own (<see cref="VarClassKey"/>: CardsVar's "Cards"). Null where the getter's value isn't
    /// read as the vars it makes (a var made by a call, a list built another way): its keys aren't known from its code.
    /// </summary>
    internal static IReadOnlyCollection<string>? KeysFromCode(Type gameType, Func<MethodBase, List<CodeOp>> read)
    {
        MethodInfo? getter = null;
        for (var type = gameType; type != null && getter == null; type = type.BaseType)
            getter = type.GetProperty(Sts2Mods.Core.Game.ReflectedMembers.CanonicalVars.Name, All)?.GetMethod;
        if (getter == null) return Array.Empty<string>();
        ProgramValue? made;
        try { made = ProgramReader.ReadReturnedValue(getter.DeclaringType!, getter, read); }
        catch { return null; }
        IReadOnlyList<ProgramValue>? values = StepValues.Unstored(made ?? new UnknownValue("none")) switch
        {
            ArrayValue array => array.Items,
            QueryValue { Name: ".ctor", Arguments: [ArrayValue array] } => array.Items,
            QueryValue { Name: ".ctor", Arguments: [QueryValue single] } => new[] { (ProgramValue)single },
            QueryValue { Name: "Empty", Type: "Array" } => Array.Empty<ProgramValue>(),
            _ => null,
        };
        if (values == null) return null;
        var keys = new List<string>();
        foreach (var value in values)
        {
            // The var past the builder calls made on it (new CalculatedDamageVar(Move).WithMultiplier(...), .FromOsty(): each returns the var it's called on).
            var builtOn = StepValues.Unstored(value);
            while (builtOn is QueryValue { Name: not ".ctor", IsProperty: false, Of: QueryValue inner } builder && builder.ValueType.EndsWith("Var", StringComparison.Ordinal)) builtOn = inner;
            if (builtOn is not QueryValue { Name: ".ctor", Type: var varType, Arguments: var arguments } created) return null;
            if (arguments is [NamedValue { Name: var text }, ..] && text.StartsWith('"')) keys.Add(text.Trim('"'));
            else if (varType.StartsWith("PowerVar", StringComparison.Ordinal) && created.GenericArguments is [var power]) keys.Add(power);
            else if (VarClassKey(gameType.Assembly, varType, read) is { } key) keys.Add(key);
            else return null;
        }
        return keys;
    }

    /// <summary>
    /// The key a DynamicVar class gives its value when it isn't named (its defaultName: CardsVar's "Cards"; else the first text its constructors' code
    /// names), on the branch of <paramref name="game"/>; null for a class the branch doesn't have, or one that names none.
    /// </summary>
    internal static string? VarClassKey(Assembly game, string varType, Func<MethodBase, List<CodeOp>> read)
    {
        if (game.GetType("MegaCrit.Sts2.Core.Localization.DynamicVars." + varType) is not { } type) return null;
        try
        {
            if (type.GetField(nameof(MegaCrit.Sts2.Core.Localization.DynamicVars.BlockVar.defaultName), BindingFlags.Public | BindingFlags.Static) is { IsLiteral: true } named && named.GetRawConstantValue() is string defaultName) return defaultName;
        }
        catch { /* not a constant this context can read */ }
        foreach (var constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            try { if (read(constructor).FirstOrDefault(instruction => instruction.Text != null)?.Text is { } text) return text; }
            catch { /* no code */ }
        }
        return null;
    }

    /// <summary>
    /// Every value key the simulator names (models' own, literal model names anywhere in it). The read models' keys are those their code names (decision
    /// #195): the loaded game's (SimModels), or with <paramref name="specs"/> a branch's own read models, each but a hand-written model's class.
    /// </summary>
    internal static List<ValueKey> Named(List<string> unread, IEnumerable<ModelSpec>? specs)
    {
        var keys = new List<ValueKey>();
        static IEnumerable<ValueKey> ReadKeys(ModelSpec spec) =>
            spec.Values().OfType<HookVar>().Select(variable => new ValueKey(spec.Name, variable.Key.Replace(".Props", "", StringComparison.Ordinal), "read from its code"));
        var handWritten = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in SimModels.Names)
        {
            if (SimModels.Get(name) is not { } model) continue;
            if (model is ReadModel read)
            {
                if (specs == null) keys.AddRange(ReadKeys(read.Spec));
                continue;
            }
            handWritten.Add(model.Name);
            foreach (var method in ModelEffectCheck.OwnTypes(model.GetType()).SelectMany(type => type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All))))
                keys.AddRange(KeysIn(method, ownModel: model.Name, unread));
        }
        if (specs != null) keys.AddRange(specs.Where(spec => !handWritten.Contains(spec.Name)).SelectMany(ReadKeys));
        // A model named by a literal (SimEngine.Var(state, player, "InfusedCore", "ExtraDamage")): anywhere in the simulator.
        foreach (var type in typeof(SimEngine).Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("SpireQoL.Sim", StringComparison.Ordinal) == true && !ModelEffectCheck.OwnTypes(typeof(ReadModel)).Contains(type)))
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
                keys.AddRange(KeysIn(method, ownModel: null, unread));
        return keys;
    }

    /// <summary>
    /// The value keys one method names: with <paramref name="ownModel"/>, every key a model's helpers read for it (a model's own code);
    /// without, only SimEngine.Var calls naming their model by a literal.
    /// </summary>
    private static IEnumerable<ValueKey> KeysIn(MethodBase method, string? ownModel, List<string> unread)
    {
        if (method.GetMethodBody() == null) yield break;
        List<CodeOp> ops;
        try { ops = RuntimeCode.Read(method); } catch { yield break; }
        var landings = CodeDecoder.Landings(ops);
        var where = method.DeclaringType?.Name + "." + method.Name;
        for (var callAt = 0; callAt < ops.Count; callAt++)
        {
            if (!ops[callAt].IsCall || ops[callAt].Member is not { Kind: CodeMemberKind.Method } member) continue;
            if (member.DeclaringType is not (nameof(SimEngine) or nameof(ProcModel) or nameof(RelicProc))) continue;
            if (ownModel != null && member.DeclaringType == nameof(RelicProc))
            {
                if (member.Name == "RelicBlock") yield return new ValueKey(ownModel, "Block", where);
                if (member.Name is "RelicDamageAll" or "RelicDamageRandom") yield return new ValueKey(ownModel, "Damage", where);
                continue;
            }
            if (member.Name is not (nameof(SimEngine.Var) or nameof(SimEngine.VarTotal) or "PropsOf")) continue;
            var names = member.ParameterNames.ToList();
            string? Literal(string parameter) =>
                names.IndexOf(parameter) is var index and >= 0 && CodeDecoder.Producer(ops, callAt, CodeDecoder.ArgumentDepth(member, index), landings: landings) is { } producer
                    ? ops[producer].Text : null;
            string? modelName;
            if (member.DeclaringType == nameof(SimEngine))
            {
                var modelArgument = names.IndexOf("model") is var index and >= 0 ? CodeDecoder.Producer(ops, callAt, CodeDecoder.ArgumentDepth(member, index), landings: landings) : null;
                modelName = modelArgument is { } producer && ops[producer].Text is { } literal ? literal
                    : modelArgument is { } nameCall && ops[nameCall].Member is { Name: "get_Name" } ? ownModel : null;
                // The framework's own helpers pass their model through (ProcModel.Var's SimEngine.Var(..., Name, var, ...)).
                if (modelName == null) continue;
            }
            else if (ownModel == null) continue;
            else modelName = ownModel;
            if (Literal("var") is { } key) yield return new ValueKey(modelName, key, where);
            else unread.Add($"{where}: {member.Name}'s key isn't a literal");
        }
    }
}
