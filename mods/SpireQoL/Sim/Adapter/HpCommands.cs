using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The game's commands that change a creature's HP (decision #845), read from their code rather than listed: each command of the creature command class
/// (CreatureCmd: a public static method that returns a Task) whose code, or the code of a method of that class or of the creature class it calls in turn,
/// stores one of the fields the creature's HP is kept in (the fields the setters of its current and max HP store). Damage and Kill (through the HP loss of
/// their damage results and of a kill), Heal, SetCurrentHp, the max HP commands: whatever a game update adds or renames is read the same way, on either
/// branch's code. A call is followed by its member's name (its class, name and number of parameters), so the running game's code and a branch's
/// assembly file in the tests are read alike (decision #182); an async method by its state machine's MoveNext (ProgramReader.BodyOf).
/// </summary>
internal static class HpCommands
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>
    /// The commands of <paramref name="commands"/> that change a creature's HP, each "Class.Method" (as a program's CommandStep names it). The HP fields are
    /// those the setters of <paramref name="creature"/>'s <paramref name="hpProperties"/> store; <paramref name="read"/> reads a method's instructions.
    /// </summary>
    public static IReadOnlySet<string> Of(Type commands, Type creature, IEnumerable<string> hpProperties, Func<MethodBase, List<CodeOp>> read)
    {
        var hpFields = new HashSet<(string Owner, string Name)>();
        foreach (var property in hpProperties)
            if (creature.GetProperty(property, Declared)?.SetMethod is { } setter)
                foreach (var instruction in read(setter))
                    if (instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } field) hpFields.Add((field.DeclaringType, field.Name));
        // Every method of the two classes and of the types nested in them (an async method's state machine, a lambda's closure): what it stores, what it calls.
        var methods = new Dictionary<(string Owner, string Name, int Parameters), (bool Stores, List<(string, string, int)> Calls)>();
        foreach (var method in new[] { commands, creature }.SelectMany(WithNested).SelectMany(type => type.GetMethods(Declared)))
        {
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(method)); }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException or BadImageFormatException) { continue; }
            var key = (method.DeclaringType!.Name, method.Name, method.GetParameters().Length);
            var stores = code.Any(instruction => instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } field && hpFields.Contains((field.DeclaringType, field.Name)));
            var calls = code.Where(instruction => instruction.IsCall && instruction.OpCode != OpCodes.Newobj && instruction.Member is { Kind: CodeMemberKind.Method })
                .Select(instruction => (instruction.Member!.DeclaringType, instruction.Member.Name, instruction.Member.ParameterCount)).ToList();
            methods[key] = methods.TryGetValue(key, out var other) ? (other.Stores || stores, other.Calls.Concat(calls).ToList()) : (stores, calls);
        }
        // Each method that stores an HP field, then each that calls one that does, until none is added.
        var changing = methods.Where(entry => entry.Value.Stores).Select(entry => entry.Key).ToHashSet();
        for (var added = true; added;)
        {
            added = false;
            foreach (var (key, (_, calls)) in methods)
                if (!changing.Contains(key) && calls.Any(changing.Contains)) added = changing.Add(key) || added;
        }
        return commands.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal) && changing.Contains((commands.Name, method.Name, method.GetParameters().Length)))
            .Select(method => commands.Name + "." + method.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A type and every type nested in it, however deep.</summary>
    private static IEnumerable<Type> WithNested(Type type) => new[] { type }.Concat(type.GetNestedTypes(Declared).SelectMany(WithNested));
}
