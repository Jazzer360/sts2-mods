using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The game's commands that change a creature's HP (decision #845), read from their code rather than listed: each command of the creature command class
/// (CreatureCmd: a public static method that returns a Task) whose code, or the code of a method it calls in turn, stores one of the fields the creature's HP
/// is kept in (the fields the setters of its current and max HP store). Damage and Kill (through the HP loss of their damage results and of a kill), Heal,
/// SetCurrentHp, the max HP commands: whatever a game update adds or renames is read the same way, on either branch's code. Calls are followed through every
/// method of CreatureCmd and Creature the commands reach, and into any other class of the game's (decision #847: a helper that changes a creature's HP
/// through Creature's methods is caught wherever it's kept) up to <see cref="MostClassesAway"/> calls outside those two. A call is followed by its member's
/// name (its class, name and number of parameters), so the running game's code and a branch's assembly file in the tests are read alike (decision #182);
/// an async method by its state machine's MoveNext (ProgramReader.BodyOf), a lambda by the method its delegate is made of.
/// </summary>
internal static class HpCommands
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>
    /// How many calls in a row outside CreatureCmd and Creature are followed (decision #847): a helper of another class one of their methods calls, and one
    /// that helper calls. Past that the game's code reaches far (a kill's win check into the run's saves, an add into the creature's nodes and their health
    /// bar's poison preview) for nothing a command does to HP: on both branches, two reads about 490 methods where following every call reads about 2,270
    /// and counts CreatureCmd.Add as changing HP through that preview's dry run.
    /// </summary>
    internal const int MostClassesAway = 2;

    /// <summary>
    /// The commands of <paramref name="commands"/> that change a creature's HP, each "Class.Method" (as a program's CommandStep names it). The HP fields are
    /// those the setters of <paramref name="creature"/>'s <paramref name="hpProperties"/> store; <paramref name="read"/> reads a method's instructions.
    /// </summary>
    public static IReadOnlySet<string> Of(Type commands, Type creature, IEnumerable<string> hpProperties, Func<MethodBase, List<CodeOp>> read) =>
        Reach(commands, creature, hpProperties, read).Changing;

    /// <summary>
    /// What Of reads: the commands that change HP, and every method it read on the way ("Class.Method", a nested type's under its own name), for the tests
    /// of how far it follows calls; <paramref name="mostClassesAway"/> in place of MostClassesAway for the test of the bound.
    /// </summary>
    internal static (IReadOnlySet<string> Changing, IReadOnlySet<string> Read) Reach(Type commands, Type creature, IEnumerable<string> hpProperties,
        Func<MethodBase, List<CodeOp>> read, int mostClassesAway = MostClassesAway)
    {
        var hpFields = new HashSet<(string Owner, string Name)>();
        foreach (var property in hpProperties)
            if (creature.GetProperty(property, Declared)?.SetMethod is { } setter)
                foreach (var instruction in read(setter))
                    if (instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } field) hpFields.Add((field.DeclaringType, field.Name));
        var types = GameTypes(creature.Assembly);
        var starts = commands.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal)).ToList();
        bool Home(Type? type) => type != null && Outermost(type) is var outermost && (outermost == commands || outermost == creature);
        // Each method the commands reach through the calls they make in the game's code, read once: whether it stores an HP field, and what it calls. The
        // methods are taken by how many calls outside the two classes lead to them, fewest first, so each is read at its nearest. Only the game's own code
        // is followed (a call into the framework or the engine stores none of a creature's fields), and a constructor isn't (a creature made, Creature's,
        // sets its HP as it's made: nothing the fight had changes).
        var methods = new Dictionary<(Module, int), (MethodBase Method, bool Stores, List<(Module, int)> Calls)>();
        var queued = new List<Queue<MethodBase>> { new(starts) };
        for (var away = 0; away < queued.Count; away++)
        {
            while (queued[away].Count > 0)
            {
                var method = queued[away].Dequeue();
                var key = KeyOf(method);
                if (methods.ContainsKey(key)) continue;
                List<CodeOp> code;
                try { code = read(ProgramReader.BodyOf(method)); }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException or BadImageFormatException)
                {
                    methods[key] = (method, false, new List<(Module, int)>());
                    continue;
                }
                var stores = code.Any(instruction => instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } field
                    && hpFields.Contains((field.DeclaringType, field.Name)));
                var calls = new List<(Module, int)>();
                foreach (var instruction in code)
                {
                    if (!(instruction.IsCall && instruction.OpCode != OpCodes.Newobj || instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn)) continue;
                    if (instruction.Member is not { Kind: CodeMemberKind.Method } member || Callee(types, member, method.DeclaringType) is not { } callee) continue;
                    var calleeAway = Home(callee.DeclaringType) ? away : away + 1;
                    if (calleeAway > mostClassesAway) continue;
                    calls.Add(KeyOf(callee));
                    while (queued.Count <= calleeAway) queued.Add(new Queue<MethodBase>());
                    queued[calleeAway].Enqueue(callee);
                }
                methods[key] = (method, stores, calls);
            }
        }
        // Each method that stores an HP field, then each that calls one that does, until none is added.
        var changing = methods.Where(entry => entry.Value.Stores).Select(entry => entry.Key).ToHashSet();
        for (var added = true; added;)
        {
            added = false;
            foreach (var (key, (_, _, calls)) in methods)
                if (!changing.Contains(key) && calls.Any(changing.Contains)) added = changing.Add(key) || added;
        }
        var commandsChanging = starts.Where(method => changing.Contains(KeyOf(method))).Select(method => commands.Name + "." + method.Name).ToHashSet(StringComparer.Ordinal);
        var everyRead = methods.Values.Select(entry => entry.Method.DeclaringType?.Name + "." + entry.Method.Name).ToHashSet(StringComparer.Ordinal);
        return (commandsChanging, everyRead);
    }

    /// <summary>A method's own key: its module and token, the same for the running game's methods and an assembly file's.</summary>
    private static (Module, int) KeyOf(MethodBase method) => (method.Module, method.MetadataToken);

    /// <summary>
    /// The method of the game's a call names (ProgramReader.Called: its name, number of parameters and, among overloads, its parameters' types), or null: a
    /// method outside the game's code, or none found. A nested type's name several classes share (a lambda's closure, an async method's state machine) is
    /// the one in the caller's own class (<paramref name="caller"/>), where it has one.
    /// </summary>
    private static MethodInfo? Callee(Dictionary<(string Namespace, string Name), List<Type>> types, CodeMember member, Type? caller)
    {
        if (!types.TryGetValue((member.Namespace, member.DeclaringType), out var named)) return null;
        var owner = named[0];
        if (named.Count > 1 && caller != null)
        {
            var callerOutermost = Outermost(caller);
            owner = named.FirstOrDefault(type => Outermost(type) == callerOutermost) ?? named[0];
        }
        return ProgramReader.Called(owner.GetMethods(Declared), member);
    }

    /// <summary>The type a nested type is in, however deep; the type itself when it isn't nested.</summary>
    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer) type = outer;
        return type;
    }

    /// <summary>Every type of the game's assembly by namespace and name: its own name, in its outermost type's namespace (as a call's CodeMember names it).</summary>
    private static Dictionary<(string Namespace, string Name), List<Type>> GameTypes(Assembly game)
    {
        Type?[] all;
        try { all = game.GetTypes(); }
        catch (ReflectionTypeLoadException exception) { all = exception.Types; }
        var types = new Dictionary<(string Namespace, string Name), List<Type>>();
        foreach (var type in all)
        {
            if (type == null) continue;
            var key = (type.Namespace ?? "", type.Name);
            if (!types.TryGetValue(key, out var named)) types[key] = named = new List<Type>();
            named.Add(type);
        }
        return types;
    }
}
