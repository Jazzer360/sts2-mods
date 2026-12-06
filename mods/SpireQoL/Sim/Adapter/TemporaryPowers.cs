using System.Collections.Concurrent;
using System.Reflection;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// A temporary stat power, read from its code (decision #620): a power whose BeforeApplied (its own, or the one of the abstract game class it's built
/// on) is one PowerCmd.Apply of another power, on the target it's given, by the applier it's given, of the amount it's given (by its class's sign:
/// TemporaryStrengthPower's, TemporaryDexterityPower's, TemporaryFocusPower's, beta's TemporaryThornsPower's (decision #560); 22 classes on beta, 21 on main, Flex
/// Potion's, Piercing Wail's, Hotfix's, Hyperbeam's Focus down...), and whose AfterPowerAmountChanged, if it has one, applies only that power. The
/// game's PowerCmd.Apply sets the power's Applier and runs its BeforeApplied before it lands, so the stat lands by the power's applier and passes
/// through the stat's own passes; the simulator lands it as that stat, the power itself kept beside it by the stat that landed (SimEngine.KeepTemporary,
/// decision #496), and its own turn's end (AfterSideTurnEnd), read from its code, gives the stat back. A new class written the same way is one too,
/// whatever it's built on; one whose landing does anything else isn't, and its hooks are read (or a gap) as any power's.
/// </summary>
internal static class TemporaryPowers
{
    private static readonly ConcurrentDictionary<Type, Type?> Stats = new();

    /// <summary>The stat power class <paramref name="power"/> lands as (StrengthPower for Flex Potion's), or null where it isn't a temporary stat power.</summary>
    internal static Type? StatOf(Type power, Func<MethodBase, List<CodeOp>> read)
    {
        if (Stats.TryGetValue(power, out var known)) return known;
        Type? stat;
        try { stat = ReadStat(power, read); }
        catch (Exception) { stat = null; }
        Stats.TryAdd(power, stat);
        return stat;
    }

    private static Type? ReadStat(Type power, Func<MethodBase, List<CodeOp>> read)
    {
        if (power.IsAbstract || power.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(method => method.Name == "BeforeApplied") is not { } landing
            || landing.DeclaringType?.Name == "PowerModel") return null;
        var commands = ProgramReader.ReadMethod(power, landing, read).Commands.ToList();
        if (commands is not [{ Command: { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [var statName] } } apply] || statName == power.Name) return null;
        // PowerCmd.Apply<T>(choiceContext, target, amount, applier, cardSource, silent): the parameters BeforeApplied was given (target, amount, applier).
        if (!IsParameter(StepValues.ValueAt(apply, 1), "target") || !IsParameter(StepValues.ValueAt(apply, 3), "applier")
            || StepValues.ValueAt(apply, 2) is not { } amount || !amount.Parts().Any(part => IsParameter(part, "amount"))) return null;
        // More of it later (PowerCmd.ModifyAmount's Hook.AfterPowerAmountChanged): the same stat, by the more; anything else there and it isn't one.
        if (power.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(method => method.Name == "AfterPowerAmountChanged") is { } more
            && more.DeclaringType?.Name != "AbstractModel" && more.DeclaringType?.Name != "PowerModel"
            && ProgramReader.ReadMethod(power, more, read).Commands.Any(command => command.Command is not { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [var moreName] } || moreName != statName))
            return null;
        return power.Assembly.GetType(power.Namespace + "." + statName);
    }

    /// <summary>The hook's parameter by this name (a field of its async state machine, or the parameter itself).</summary>
    private static bool IsParameter(ProgramValue? value, string name) => value is NamedValue named && named.Name == name || value is ParameterValue parameter && parameter.Name == name;
}
