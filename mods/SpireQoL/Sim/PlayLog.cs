using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A play log (SimState.Fired and FiredAny, Flashed and FlashedAny: docs/SIMULATOR.md): what fired, under the names <see cref="SimKeys"/> builds, each
/// name's times (Amount) and the damage or block it caused (Data), read as a <see cref="NamedCounts"/> (<see cref="Counts"/>): each name once, its
/// entries added up, in the order the names were first logged, as the set's With made them.
/// <para>
/// Logged by appending (decision #551): an entry is written after the log's last one in an array shared by every log that grew from it, so logging
/// copies nothing, where a set copied all its entries for each one. A log is never changed. Only one log ends at each place of an array (the one whose
/// entry was written there), so the place after it is that log's to give: its first entry is written there, and any later one from it (a branch
/// beside the first) copies the entries, added up by name, into an array of its own with room to append.
/// </para>
/// </summary>
public sealed class PlayLog
{
    public static readonly PlayLog Empty = new(Array.Empty<NamedCounts.Entry>());

    /// <summary>The array this log's entries are the first of, and that the logs growing from it append to.</summary>
    private readonly NamedCounts.Entry[] _entries;

    /// <summary>How many of the array's entries are this log's.</summary>
    private readonly int _count;

    /// <summary>How many names they log: <see cref="_count"/> where no name is logged twice, so the entries are the set.</summary>
    private readonly int _names;

    /// <summary>1 once a log appended in the place after this log's last entry (only one can: Interlocked).</summary>
    private int _followed;

    private PlayLog(NamedCounts.Entry[] entries, int count, int names)
    {
        _entries = entries;
        _count = count;
        _names = names;
    }

    /// <summary>A log of these entries, each name once (JSON).</summary>
    [JsonConstructor]
    public PlayLog(NamedCounts.Entry[] items) : this(items ?? Array.Empty<NamedCounts.Entry>(), items?.Length ?? 0, items?.Length ?? 0) { }

    /// <summary>The entries added up by name, in the order the names were first logged (JSON, the tabs).</summary>
    public NamedCounts.Entry[] Items => Counts.Items;

    /// <summary>How many names the log holds.</summary>
    [JsonIgnore]
    public int Count => _names;

    /// <summary>
    /// The log as a set: each name once, its entries added up. The log's own array where it fills it with each name once (no log writes below its
    /// last place); else made when asked (a run's results, JSON).
    /// </summary>
    [JsonIgnore]
    public NamedCounts Counts => new(_names == _count && _count == _entries.Length ? _entries : AddedUp(room: 0));

    /// <summary>The set's entries (each name once, added up) in an array of their own, with <paramref name="room"/> places after them.</summary>
    private NamedCounts.Entry[] AddedUp(int room)
    {
        var names = new NamedCounts.Entry[_names + room];
        if (_names == _count)
        {
            Array.Copy(_entries, names, _count);
            return names;
        }
        var distinct = 0;
        for (var i = 0; i < _count; i++)
        {
            var entry = _entries[i];
            var at = IndexIn(names.AsSpan(0, distinct), entry.Name);
            if (at < 0) names[distinct++] = entry;
            else names[at] = new NamedCounts.Entry(entry.Name, names[at].Amount + entry.Amount, names[at].Data + entry.Data);
        }
        return names;
    }

    private static int IndexIn(ReadOnlySpan<NamedCounts.Entry> entries, string name)
    {
        for (var i = 0; i < entries.Length; i++)
            if (entries[i].Name == name) return i;
        return -1;
    }

    private ReadOnlySpan<NamedCounts.Entry> Logged => _entries.AsSpan(0, _count);

    public bool Has(string name) => IndexIn(Logged, name) >= 0;

    /// <summary>The times <paramref name="name"/> fired (0 when it didn't).</summary>
    public int this[string name]
    {
        get
        {
            var amount = 0;
            foreach (var entry in Logged)
                if (entry.Name == name) amount += entry.Amount;
            return amount;
        }
    }

    /// <summary>The damage or block <paramref name="name"/> caused (0 when it didn't fire).</summary>
    public int DataOf(string name)
    {
        var data = 0;
        foreach (var entry in Logged)
            if (entry.Name == name) data += entry.Data;
        return data;
    }

    /// <summary>
    /// The log with <paramref name="times"/> more of <paramref name="name"/> and <paramref name="data"/> more of its data: logged even at 0 and 0 when
    /// it's new (it fired), this log itself when it isn't and nothing changes. Appended in place where the array has room and no log appended after
    /// this one yet; else the entries added up into an array of the new log's own, with room to append.
    /// </summary>
    internal PlayLog Plus(string name, int times, int data)
    {
        var known = Has(name);
        if (known && times == 0 && data == 0) return this;
        var entry = new NamedCounts.Entry(name, times, data);
        var names = known ? _names : _names + 1;
        if (_count < _entries.Length && Interlocked.Exchange(ref _followed, 1) == 0)
        {
            // The place after this log is its own to give, once: no other log reads past its own count, so writing it changes none of them.
            _entries[_count] = entry;
            return new PlayLog(_entries, _count + 1, names);
        }
        var entries = AddedUp(room: Room(names));
        var at = known ? IndexIn(entries.AsSpan(0, _names), name) : -1;
        if (at >= 0) entries[at] = new NamedCounts.Entry(name, entries[at].Amount + times, entries[at].Data + data);
        else entries[_names] = entry;
        return new PlayLog(entries, names, names);
    }

    /// <summary>The places past <paramref name="names"/> an array of a log's own leaves to append to.</summary>
    private static int Room(int names) => Math.Max(4, names / 2);

    /// <summary>The same entries in the same order (two branches that logged the same since they parted): the same log, added up or not.</summary>
    private bool SameEntries(PlayLog other) => _count == other._count && (ReferenceEquals(_entries, other._entries) || Logged.SequenceEqual(other.Logged));

    /// <summary>The set's entries: the log's own where each name is once in it, else added up.</summary>
    private ReadOnlySpan<NamedCounts.Entry> Set() => _names == _count ? Logged : AddedUp(room: 0);

    /// <summary>Whether the log has <paramref name="name"/>, and its entries added up.</summary>
    private (bool Found, int Amount, int Data) Total(string name)
    {
        var (found, amount, data) = (false, 0, 0);
        foreach (var entry in Logged)
            if (entry.Name == name) (found, amount, data) = (true, amount + entry.Amount, data + entry.Data);
        return (found, amount, data);
    }

    /// <summary>
    /// Every name <paramref name="other"/> logged, this log logged too, with at least its times and data: a merge keeping the smaller of each in
    /// <paramref name="other"/>, or the larger in this log, changes nothing. Read from the entries as they are, so a merge that changes nothing makes
    /// nothing, as the sets' merge didn't.
    /// </summary>
    private bool Covers(PlayLog other)
    {
        var logged = other.Logged;
        for (var i = 0; i < logged.Length; i++)
        {
            var name = logged[i].Name;
            if (other._names < other._count && IndexIn(logged[..i], name) >= 0) continue; // added up at its first entry
            var (found, amount, data) = Total(name);
            if (!found) return false;
            var (_, otherAmount, otherData) = other._names < other._count ? other.Total(name) : (true, logged[i].Amount, logged[i].Data);
            if (amount < otherAmount || data < otherData) return false;
        }
        return true;
    }

    /// <summary>
    /// Two logs as one (SimState.MergeLog, decision #548), added up and made in one array: <paramref name="every"/>, the names in both, in this log's
    /// order, each with the smaller times and data; else this log's names with the larger of each where the other has it too, then the other's own in
    /// its order. This log itself where that changes nothing, as where both logged the same entries.
    /// </summary>
    internal PlayLog Merged(PlayLog other, bool every)
    {
        if (ReferenceEquals(this, other) || SameEntries(other) || (every ? other.Covers(this) : Covers(other))) return this;
        var mine = Set();
        var others = other.Set();
        if (every)
        {
            var kept = 0;
            foreach (var entry in mine)
                if (IndexIn(others, entry.Name) >= 0) kept++;
            var smaller = new NamedCounts.Entry[kept + Room(kept)];
            var next = 0;
            foreach (var entry in mine)
            {
                var at = IndexIn(others, entry.Name);
                if (at < 0) continue;
                smaller[next++] = new NamedCounts.Entry(entry.Name, Math.Min(entry.Amount, others[at].Amount), Math.Min(entry.Data, others[at].Data));
            }
            return new PlayLog(smaller, kept, kept);
        }
        var added = 0;
        foreach (var entry in others)
            if (IndexIn(mine, entry.Name) < 0) added++;
        var count = mine.Length + added;
        var larger = new NamedCounts.Entry[count + Room(count)];
        mine.CopyTo(larger);
        var end = mine.Length;
        foreach (var entry in others)
        {
            var at = IndexIn(mine, entry.Name);
            if (at < 0) larger[end++] = new NamedCounts.Entry(entry.Name, Math.Max(entry.Amount, 0), Math.Max(entry.Data, 0)); // as against an absent one's 0
            else larger[at] = new NamedCounts.Entry(entry.Name, Math.Max(entry.Amount, larger[at].Amount), Math.Max(entry.Data, larger[at].Data));
        }
        return new PlayLog(larger, count, count);
    }

    public override string ToString() => Counts.ToString();
}
