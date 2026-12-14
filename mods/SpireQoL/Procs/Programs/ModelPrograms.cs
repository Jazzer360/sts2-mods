using System.Collections.Immutable;
using System.Reflection;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// The loaded game's programs of any model's methods (decision #195): a monster's moves and hooks, a power's or a relic's hooks. Each is
/// read once per class and method from the running game's code (ProgramReader over RuntimeCode), and cached: never read per call
/// (decision #31). Cards keep their own cache (CardPrograms), the same reader.
/// </summary>
public static class ModelPrograms
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Owner, string Method), ModelProgram> Cache = new();

    /// <summary>The program of <paramref name="method"/> of <paramref name="owner"/> (empty when its code can't be read or it has none).</summary>
    public static ModelProgram Of(Type owner, string method) => Cache.GetOrAdd((owner, method), key =>
    {
        try { return ProgramReader.Read(key.Owner, RuntimeCode.Read, key.Method); }
        catch { return new ModelProgram(key.Owner.Name, Array.Empty<ProgramStep>()); }
    });
}

/// <summary>
/// What a monster class's code runs (decision #195), found from its code by shape, so a new monster or a new move is found with no list:
/// its moves (the methods its MoveStates perform: a Task taking the move's targets) and its hooks (the game's virtual methods it overrides).
/// Works on any branch's types (the loaded game's, or an assembly file's in the tests).
/// </summary>
public static class MonsterCode
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>The virtual methods a monster overrides that aren't hooks: how it looks and its move rules' construction (read apart).</summary>
    private static readonly HashSet<string> NotHooks = new(StringComparer.Ordinal)
        { "GenerateAnimator", "GenerateMoveStateMachine", "GenerateBestiaryMoveList", "ShouldShowMoveInBestiary", "SetupSkins", "BeforeAnimPlayedInCompendium", "ToString", "Equals", "GetHashCode" };

    /// <summary>The game's monster classes among <paramref name="types"/> (concrete or not: a base class's moves are its subclasses').</summary>
    public static IEnumerable<Type> Monsters(IEnumerable<Type> types) =>
        types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Monsters" && !type.IsNested && GameTypes.Derives(type, "MonsterModel"));

    /// <summary>
    /// A move's perform method (MoveState's onPerform: <c>Task Move(IReadOnlyList&lt;Creature&gt; targets)</c>) declared on the class.
    /// </summary>
    public static IEnumerable<MethodInfo> Moves(Type monster) => monster.GetMethods(Declared).Where(IsMove);

    /// <summary>A method shaped as a move: it returns a Task and takes the move's targets.</summary>
    public static bool IsMove(MethodInfo method) =>
        method.ReturnType.Name == "Task" && method.GetParameters() is [{ ParameterType.Name: var list }] && list.StartsWith("IReadOnlyList", StringComparison.Ordinal);

    /// <summary>The game's virtual methods the class overrides (its hooks: AfterAddedToRoom, AfterDeath...), not its looks or its move rules.</summary>
    public static IEnumerable<MethodInfo> Hooks(Type monster) => monster.GetMethods(Declared).Where(IsHook);

    /// <summary>One of the game's virtual methods a class overrides that's a hook (not a monster's looks or its move rules' construction).</summary>
    public static bool IsHook(MethodInfo method) => method.IsVirtual && !method.Attributes.HasFlag(MethodAttributes.NewSlot) && !method.IsSpecialName && !NotHooks.Contains(method.Name);

    /// <summary>How many calls deep <see cref="OwnCalls"/> follows a monster's own methods (decisions #511, #837, #838).</summary>
    public const int OwnCallDepth = 3;

    /// <summary>
    /// A method reached in <see cref="OwnCalls"/>: the method, the code that runs for it (an async method's state machine: ProgramReader.BodyOf), and each
    /// call in that code the walk followed, by its instruction's index in the list the caller's reading gave, with what it reached.
    /// </summary>
    public sealed record OwnCall(MethodBase Method, MethodBase Body, IReadOnlyList<(int At, OwnCall Called)> Calls)
    {
        /// <summary>This method and every method the walk reached from it, each as often as it was reached, callers first.</summary>
        public IEnumerable<OwnCall> All()
        {
            yield return this;
            foreach (var (_, called) in Calls)
                foreach (var each in called.All()) yield return each;
        }
    }

    /// <summary>
    /// A monster's method (a move, a getter) and the monster's own methods its code calls (decision #838: Fabricator's moves give their bots Minion in
    /// SpawnBot, two calls down), <see cref="OwnCallDepth"/> calls deep. <paramref name="callsIn"/> lists the calls in a body, as the caller reads code
    /// (the running game's, or a branch's assembly file in the tests): each one's index and the method it names (null where it names none the caller can
    /// find). A call to an instance method of a monster class (not MonsterModel's own) that has a body is followed each time it's made, so what it does is
    /// counted once for each call, as the game runs it; a method already on the way to it isn't followed again. Shared by the reader of a move's powers
    /// and of the fields its code changes (MovePowers) and the catalog's scan of every power a move gives (MovePowerScalingTests).
    /// </summary>
    public static OwnCall OwnCalls(MethodBase method, Func<MethodBase, IEnumerable<(int At, MethodBase? Callee)>> callsIn)
    {
        OwnCall Reach(MethodBase each, int depth, ImmutableStack<MethodBase> way)
        {
            var body = ProgramReader.BodyOf(each);
            var calls = new List<(int, OwnCall)>();
            if (depth < OwnCallDepth)
                foreach (var (at, callee) in callsIn(body))
                    if (callee is MethodInfo { IsStatic: false, DeclaringType: { } declaring } own && GameTypes.Derives(declaring, "MonsterModel")
                        && own.GetMethodBody() != null && !way.Contains(own))
                        calls.Add((at, Reach(own, depth + 1, way.Push(own))));
            return new OwnCall(each, body, calls);
        }
        return Reach(method, depth: 0, ImmutableStack.Create(method));
    }
}

/// <summary>The game's class hierarchy read by name, so beta's loaded types and main's read from its assembly file answer alike (decision #182).</summary>
public static class GameTypes
{
    /// <summary>One of <paramref name="type"/>'s base classes, not the class itself, is named <paramref name="baseName"/>.</summary>
    public static bool Derives(Type type, string baseName)
    {
        for (var current = type.BaseType; current != null; current = current.BaseType)
            if (current.Name == baseName) return true;
        return false;
    }
}
