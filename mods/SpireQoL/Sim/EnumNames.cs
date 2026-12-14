namespace SpireQoL.Sim;

/// <summary>
/// An enum member by its name, and only by a name it has (decision #840). The framework's Enum.TryParse also takes a number ("42", "-1092492883") or a
/// list of names ("Strike, Defend") and gives a value no member has: a modded card's tag that the game's CardTag doesn't name prints as its number, and
/// parsed that way became a SimCardTag the simulator's tables have no slot for (the IndexOutOfRangeException in SimKeys.FirstThisTurn). Every name the mod
/// turns into an enum, from the game or from its own data, goes through here; EnumNamesTests holds the line.
/// </summary>
public static class EnumNames
{
    /// <summary>The member named <paramref name="name"/>; false for a name no member has, a number or a list of names.</summary>
    public static bool TryParse<TEnum>(string? name, out TEnum value, bool ignoreCase = false) where TEnum : struct, Enum
    {
        value = default;
        if (string.IsNullOrEmpty(name) || !(char.IsLetter(name[0]) || name[0] == '_') || name.Contains(',')) return false;
        return Enum.TryParse(name, ignoreCase, out value) && Enum.IsDefined(value);
    }

    /// <summary>The member named <paramref name="name"/>; throws for anything else (a name the mod made itself, so a miss is a bug).</summary>
    public static TEnum Parse<TEnum>(string? name) where TEnum : struct, Enum =>
        TryParse<TEnum>(name, out var value) ? value : throw new ArgumentException($"{typeof(TEnum).Name} has no member named '{name}'", nameof(name));
}
