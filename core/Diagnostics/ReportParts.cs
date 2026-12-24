namespace Sts2Mods.Core.Diagnostics;

/// <summary>
/// Sentry keeps the first 16,384 bytes of each extra of an event and drops the rest (Relay's ExtraValue), 262,144 over all of them: a long simulator start
/// state arrived cut, so it couldn't be replayed, and the mod's log without its newest lines. A longer value is sent in parts, the first under its own name
/// and the next under the name with <see cref="Separator"/> and its number (<c>sim_state__2</c>); .github/scripts/issue-body.mjs puts them back together.
/// Pure: no Sentry types.
/// </summary>
public static class ReportParts
{
    /// <summary>What one part may take, below Sentry's 16,384 bytes (its size is counted as JSON text, estimated by <see cref="SizeOf"/>).</summary>
    public const int MaxBytes = 15000;

    /// <summary>Between an extra's name and its part's number.</summary>
    public const string Separator = "__";

    /// <summary>The value under its name, in as many parts as it needs: one, unchanged, where it fits.</summary>
    public static IEnumerable<(string Name, string Value)> Of(string name, string value)
    {
        var part = 1;
        var from = 0;
        var size = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var added = SizeOf(value[i]);
            // Never between the two halves of one character outside the basic plane.
            if (size + added > MaxBytes && !char.IsLowSurrogate(value[i]))
            {
                yield return (NameOf(name, part++), value[from..i]);
                from = i;
                size = 0;
            }
            size += added;
        }
        yield return (NameOf(name, part), value[from..]);
    }

    private static string NameOf(string name, int part) => part == 1 ? name : name + Separator + part;

    /// <summary>The bytes a character takes in JSON text, at most: a quote, a backslash and a line's end are escaped, a control character written out.</summary>
    private static int SizeOf(char character) => character switch
    {
        '"' or '\\' or '\n' or '\r' or '\t' => 2,
        < ' ' => 6,
        < (char)0x80 => 1,
        < (char)0x800 => 2,
        _ => 3,
    };
}
