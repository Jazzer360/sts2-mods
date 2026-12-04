global using PowerSet = SpireQoL.Sim.NamedSet<SpireQoL.Sim.PowerId>;
global using RelicSet = SpireQoL.Sim.NamedSet<SpireQoL.Sim.RelicId>;
global using CardSet = SpireQoL.Sim.NamedSet<SpireQoL.Sim.CardId>;
global using NamedCounts = SpireQoL.Sim.NamedSet<string>;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// The simulator's named numbers: name → amount, plus one number of data a model may keep (a counter, a flag). Four kinds, each
/// its own type, so one can't stand in for another:
/// <list type="bullet">
/// <item><see cref="PowerSet"/>: the powers on a creature, by <see cref="PowerId"/>, in the order they were applied (the game's hook
/// listener order: CombatState.IterateHookListeners runs a creature's powers in that order).</item>
/// <item><see cref="RelicSet"/>: a player's relics, by <see cref="RelicId"/>, with each one's counter and flag.</item>
/// <item><see cref="CardSet"/>: the cards in a player's piles that listen for a hook the simulator models, by <see cref="CardId"/>,
/// with how many copies (SimPlayer.Cards).</item>
/// <item><see cref="NamedCounts"/>: counts under names <see cref="SimKeys"/> builds (the play log, what's bound to a play, a player's
/// turn counts).</item>
/// </list>
/// Immutable: a change makes a new set, so branches share a set until one of them changes it, and copying a state copies none.
/// </summary>
public sealed class NamedSet<TName> where TName : IEquatable<TName>
{
    public readonly record struct Entry(TName Name, int Amount, int Data);

    public static readonly NamedSet<TName> Empty = new(Array.Empty<Entry>());

    private readonly Entry[] _items;

    [JsonConstructor]
    public NamedSet(Entry[] items) => _items = items ?? Array.Empty<Entry>();

    /// <summary>The entries, in order (JSON, listeners).</summary>
    public Entry[] Items => _items;

    [JsonIgnore]
    public int Count => _items.Length;

    public bool Has(TName name) => IndexOf(name) >= 0;

    /// <summary>The amount (0 when absent).</summary>
    public int this[TName name] => IndexOf(name) is var index and >= 0 ? _items[index].Amount : 0;

    public int DataOf(TName name) => IndexOf(name) is var index and >= 0 ? _items[index].Data : 0;

    private int IndexOf(TName name)
    {
        for (var i = 0; i < _items.Length; i++)
            if (_items[i].Name.Equals(name)) return i;
        return -1;
    }

    /// <summary>The set with <paramref name="name"/> at this amount and data (added last if new); removed when <paramref name="remove"/>.</summary>
    public NamedSet<TName> With(TName name, int amount, int? data = null, bool remove = false)
    {
        var index = IndexOf(name);
        if (remove)
        {
            if (index < 0) return this;
            var less = new Entry[_items.Length - 1];
            Array.Copy(_items, 0, less, 0, index);
            Array.Copy(_items, index + 1, less, index, _items.Length - index - 1);
            return new NamedSet<TName>(less);
        }
        if (index >= 0)
        {
            var entry = _items[index];
            var newData = data ?? entry.Data;
            if (entry.Amount == amount && entry.Data == newData) return this;
            var copy = (Entry[])_items.Clone();
            copy[index] = new Entry(name, amount, newData);
            return new NamedSet<TName>(copy);
        }
        var more = new Entry[_items.Length + 1];
        Array.Copy(_items, more, _items.Length);
        more[^1] = new Entry(name, amount, data ?? 0);
        return new NamedSet<TName>(more);
    }

    /// <summary>The set with <paramref name="delta"/> added to the amount (added if new).</summary>
    public NamedSet<TName> Add(TName name, int delta) => delta == 0 && Has(name) ? this : With(name, this[name] + delta);

    /// <summary>
    /// The set with <paramref name="times"/> added to the amount and <paramref name="data"/> to the data, in one look (a play log's entry: decision #548);
    /// added if new, at 0 and 0 too, as With adds it; this set itself when nothing changes.
    /// </summary>
    internal NamedSet<TName> Plus(TName name, int times, int data)
    {
        var index = IndexOf(name);
        if (index < 0)
        {
            var more = new Entry[_items.Length + 1];
            Array.Copy(_items, more, _items.Length);
            more[^1] = new Entry(name, times, data);
            return new NamedSet<TName>(more);
        }
        if (times == 0 && data == 0) return this;
        var copy = (Entry[])_items.Clone();
        var entry = copy[index];
        copy[index] = new Entry(name, entry.Amount + times, entry.Data + data);
        return new NamedSet<TName>(copy);
    }

    /// <summary>
    /// Two play logs as one (SimState.MergeLog, decision #548), made in one array: <paramref name="every"/>, the entries in both, in this set's order, each
    /// with the smaller amount and data; else this set's entries with the larger of each where the other has it too, then the other's own in its order.
    /// This set itself where that changes nothing.
    /// </summary>
    internal NamedSet<TName> Merged(NamedSet<TName> other, bool every)
    {
        if (ReferenceEquals(this, other)) return this;
        var others = other._items;
        if (every)
        {
            var kept = 0;
            var changed = false;
            foreach (var entry in _items)
            {
                var at = other.IndexOf(entry.Name);
                if (at < 0) { changed = true; continue; }
                kept++;
                if (others[at].Amount < entry.Amount || others[at].Data < entry.Data) changed = true;
            }
            if (!changed) return this;
            var smaller = new Entry[kept];
            var next = 0;
            foreach (var entry in _items)
            {
                var at = other.IndexOf(entry.Name);
                if (at < 0) continue;
                smaller[next++] = new Entry(entry.Name, Math.Min(entry.Amount, others[at].Amount), Math.Min(entry.Data, others[at].Data));
            }
            return new NamedSet<TName>(smaller);
        }
        var added = 0;
        var raised = false;
        foreach (var entry in others)
        {
            var at = IndexOf(entry.Name);
            if (at < 0) added++;
            else if (entry.Amount > _items[at].Amount || entry.Data > _items[at].Data) raised = true;
        }
        if (added == 0 && !raised) return this;
        var larger = new Entry[_items.Length + added];
        Array.Copy(_items, larger, _items.Length);
        var end = _items.Length;
        foreach (var entry in others)
        {
            var at = IndexOf(entry.Name);
            if (at < 0) larger[end++] = new Entry(entry.Name, Math.Max(entry.Amount, 0), Math.Max(entry.Data, 0)); // as against an absent one's 0
            else larger[at] = new Entry(entry.Name, Math.Max(entry.Amount, larger[at].Amount), Math.Max(entry.Data, larger[at].Data));
        }
        return new NamedSet<TName>(larger);
    }

    public NamedSet<TName> Without(TName name) => With(name, amount: 0, remove: true);

    /// <summary>
    /// For branch keys: every entry's name and numbers, as one number, the set's own key (<see cref="Digest"/>). A set never changes and is shared
    /// between every copy of a state that has it, so its key is worked out once rather than in every copy's key (decision #518): a player's relics,
    /// powers and history counts were most of a real board's key, a name's hash going over the name's every character.
    /// </summary>
    public void Hash(ref BranchKey key) => key.Add(Digest);

    /// <summary>
    /// The set's own key: its count, then each entry's name and numbers (a BranchKey of them, never 0). Worked out the first time it's asked and
    /// kept; a set shared between searches on two threads may work it out twice, each time the same number, written whole (decision #518).
    /// </summary>
    internal long Digest
    {
        get
        {
            var digest = Volatile.Read(ref _digest);
            if (digest != 0) return digest;
            var key = new BranchKey();
            key.Add(_items.Length);
            foreach (var entry in _items)
            {
                key.Add(entry.Name.GetHashCode());
                key.Add(entry.Amount);
                key.Add(entry.Data);
            }
            digest = key.Value == 0 ? 1 : key.Value;
            Volatile.Write(ref _digest, digest);
            return digest;
        }
    }

    /// <summary>The set's key once worked out (<see cref="Digest"/>); 0 until then.</summary>
    private long _digest;

    public override string ToString() => string.Join(", ", _items.Select(entry => entry.Data != 0 ? $"{entry.Name} {entry.Amount} ({entry.Data})" : $"{entry.Name} {entry.Amount}"));
}

/// <summary>
/// A power, by the name of the game's class (ThornsPower): <c>PowerId.Thorns</c> for each one the game has (GameNames.g.cs), and
/// <c>new PowerId("X")</c> for one it adds after that list was made (the simulator keeps every power on a creature, modelled or not).
/// </summary>
[JsonConverter(typeof(SimNameJson<PowerId>))]
public readonly partial record struct PowerId(string Name) : ISimName<PowerId>
{
    public static PowerId Of(string name) => new(name);
    public override string ToString() => Name;
}

/// <summary>A relic, by the name of the game's class (PenNib): <c>RelicId.PenNib</c> for each one the game has (GameNames.g.cs).</summary>
[JsonConverter(typeof(SimNameJson<RelicId>))]
public readonly partial record struct RelicId(string Name) : ISimName<RelicId>
{
    public static RelicId Of(string name) => new(name);
    public override string ToString() => Name;
}

/// <summary>A typed name over the game's class name.</summary>
public interface ISimName<TSelf> : IEquatable<TSelf> where TSelf : ISimName<TSelf>
{
    string Name { get; }
    static abstract TSelf Of(string name);
}

/// <summary>A typed name in JSON is its plain name, as replay cases and reports have always held it.</summary>
public sealed class SimNameJson<T> : JsonConverter<T> where T : ISimName<T>
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => T.Of(reader.GetString() ?? "");
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.Name);
}

/// <summary>A card, by the name of the game's class (Duet): <c>CardId.Duet</c> for each one the game has (GameNames.g.cs).</summary>
[JsonConverter(typeof(SimNameJson<CardId>))]
public readonly partial record struct CardId(string Name) : ISimName<CardId>
{
    public static CardId Of(string name) => new(name);
    public override string ToString() => Name;
}
