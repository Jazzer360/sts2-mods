using System.Collections.Concurrent;
using System.Reflection;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// The game's types on an assembly (the loaded game's, or a branch's in the tests), listed once and looked up by class name (decision #898). Assembly.GetTypes
/// makes a new array of every type in the game each time it's asked: a scan for one name was 87 KB in the runtime's large-object heap and some 0.3 ms,
/// far longer while a background collection ran, on every board change with a potion whose power was looked up so.
/// </summary>
internal static class GameClasses
{
    private sealed record Listed(IReadOnlyList<Type> All, IReadOnlyDictionary<string, IReadOnlyList<Type>> ByName);

    private static readonly ConcurrentDictionary<Assembly, Lazy<Listed>> Assemblies = new();

    /// <summary>Every type of the assembly, in its order; the ones that load, where one doesn't.</summary>
    public static IReadOnlyList<Type> On(Assembly game) => ListOf(game).All;

    /// <summary>The assembly's types of that simple name, in its order (a nested one by its own name); empty where it has none.</summary>
    public static IReadOnlyList<Type> Named(Assembly game, string? name) => name != null && ListOf(game).ByName.TryGetValue(name, out var named) ? named : Array.Empty<Type>();

    private static Listed ListOf(Assembly game) => Assemblies.GetOrAdd(game, static assembly => new Lazy<Listed>(() =>
    {
        Type[] types;
        try { types = assembly.GetTypes(); }
        catch (ReflectionTypeLoadException exception) { types = exception.Types.OfType<Type>().ToArray(); }
        return new Listed(types, types.GroupBy(type => type.Name).ToDictionary(sameName => sameName.Key, sameName => (IReadOnlyList<Type>)sameName.ToArray(), StringComparer.Ordinal));
    })).Value;
}
