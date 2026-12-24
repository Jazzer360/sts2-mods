using System.Collections;
using System.Reflection;
using System.Text.Json;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's targets are searched at once from one start state (CardPredictions, SimJob), so a run reads its start while others copy it. What a run
/// keeps on it, or on anything its copies share (a hand card's key, a pile's), is written in one go: a copy made in the middle of another run's writing
/// has all of it or none.
/// </summary>
public class SharedStartTests
{
    private const string SharingMark = "a copy-on-write mark: each copy sets it, to the same value, and nothing on a shared start clears it";
    private const string KeptWhole = "worked out when first asked and kept: one reference or number, the same whichever run works it out";

    /// <summary>What a run may write on its start and on what the start holds, and why another run reading it meanwhile is safe.</summary>
    private static readonly Dictionary<string, string> MayBeWritten = new()
    {
        ["SimState._teammatesShared"] = SharingMark, ["SimState._boardShared"] = SharingMark, ["SimState._playShared"] = SharingMark, ["SimPlayer._orbsShared"] = SharingMark,
        ["SimState.ListenerCache"] = KeptWhole,
        ["SimState.ListenersCheckedAt"] = "the writing thread's own last stamp, which no other thread's equals (ListenerStamps.Now): another compares the stamps",
        ["SimHandCard._key"] = KeptWhole, ["SimDrawPile._kept"] = KeptWhole, ["NamedSet`1._digest"] = KeptWhole,
    };

    /// <summary>A board of enemies with powers, so its listeners are kept (SimEngine.Listeners), each attacking (its intent is read off the start: IntentsAfterPlay).</summary>
    private static SimState Board()
    {
        var state = new SimState();
        for (var id = 0; id < 4; id++)
            state.Enemies.Add(new SimEnemy
            {
                Id = id, Name = $"E{id}", Hp = 30, Hits = new() { 8 }, Intent = new() { new IntentHit(Base: 8) },
                Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2),
            });
        return state;
    }

    [Fact]
    public void RunsAtOnceFromOneStartNeverReadAHalfWrittenOne()
    {
        // A dev review: a Strike's four targets searched at once from one start (3 players, 4 Wrigglers): one run was keeping the start's listeners as
        // another copied the start, and the copy had the listeners without what they were built from (NullReferenceException in SimEngine.SameStamps).
        // Many starts, each run from by every thread at the same moment; a start is only ever written the first time its listeners are asked.
        const int Threads = 4, Starts = 60_000;
        var starts = Enumerable.Range(0, Starts).Select(_ => Board()).ToArray();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        using var together = new Barrier(Threads);
        var threads = Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
        {
            foreach (var start in starts)
            {
                together.SignalAndWait();
                try
                {
                    if (thread == 0) SimEngine.Listeners(start);
                    else SimEngine.Listeners(start.Clone());
                }
                catch (Exception failure) { failures.Enqueue(failure); }
            }
        })).ToList();
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) thread.Join();
        Assert.True(failures.IsEmpty, $"{failures.Count} of {Starts} starts: {failures.FirstOrDefault()}");
    }

    [Fact]
    public void ARunWritesNothingElseOnItsStart()
    {
        // Every replay case's board (real fights), run whole: each object the start holds is compared field by field with what it was before the run.
        var written = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Cases"), "*.json").Order())
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var start = SimState.FromJson(document.RootElement.GetProperty("state").GetRawText());
            var play = document.RootElement.TryGetProperty("play", out var played) ? SimPlay.FromJson(played.GetRawText()) : null;
            var before = new Dictionary<object, List<(FieldInfo? Field, object? Value)>>(ReferenceEqualityComparer.Instance);
            Record(start, before);
            SimEngine.Run(start, play);
            foreach (var (holder, values) in before)
            {
                var now = Contents(holder);
                if (now.Count != values.Count) written.Add(holder.GetType().Name + " (its items)");
                foreach (var ((field, was), (_, value)) in values.Zip(now))
                    if (!Same(was, value)) written.Add(field == null ? holder.GetType().Name + " (its items)" : $"{field.DeclaringType!.Name}.{field.Name}");
            }
        }
        Assert.Contains("SimState.ListenerCache", written); // the comparison sees what a run does write
        Assert.True(written.IsSubsetOf(MayBeWritten.Keys), "a run writes these on a start other runs read at the same time: " + string.Join(", ", written.Except(MayBeWritten.Keys)));
    }

    [Fact]
    public void WhatIsKeptOnWhatTheRunsShareIsWrittenWhole()
    {
        // A nullable value or a struct of several parts is written part by part: a run reading between them takes a half (a bool? true that there is an
        // answer, false still for the answer). So what's kept there, and on the models every run shares, is a reference or one number.
        const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var kept = MayBeWritten.Keys.Select(name => (Type: name[..name.IndexOf('.')], Field: name[(name.IndexOf('.') + 1)..])).ToList();
        var types = typeof(SimState).Assembly.GetTypes();
        var fields = kept.Select(entry => types.Single(type => type.Namespace == typeof(SimState).Namespace && type.Name == entry.Type).GetField(entry.Field, Declared)
                ?? throw new InvalidOperationException($"{entry.Type} has no {entry.Field}"))
            .Concat(types.Where(typeof(SimModel).IsAssignableFrom).SelectMany(type => type.GetFields(Declared)).Where(field => !field.IsInitOnly)).ToList();
        Assert.Contains(fields, field => field.DeclaringType == typeof(ReadModel));
        var inParts = fields.Where(field => field.FieldType.IsValueType && !field.FieldType.IsPrimitive && !field.FieldType.IsEnum).Select(field => $"{field.DeclaringType!.Name}.{field.Name}").ToList();
        Assert.True(inParts.Count == 0, "written in parts where other runs read it (keep it in a Kept<T>): " + string.Join(", ", inParts));
    }

    private static bool Same(object? before, object? after) => before is ValueType ? before.Equals(after) : ReferenceEquals(before, after);

    /// <summary>Everything <paramref name="holder"/> reaches among the simulator's own objects and the collections they hold, each with its contents now.</summary>
    private static void Record(object? holder, Dictionary<object, List<(FieldInfo? Field, object? Value)>> into)
    {
        if (holder is null or string or Delegate or Type or SimModel || holder is not IEnumerable && !IsTheSimulators(holder.GetType())) return;
        if (holder is not ValueType && into.ContainsKey(holder)) return;
        var contents = Contents(holder);
        if (holder is not ValueType) into[holder] = contents;
        foreach (var (_, value) in contents) Record(value, into);
    }

    private static bool IsTheSimulators(Type type) => type.Assembly == typeof(SimState).Assembly || type.IsGenericType && type.Name.StartsWith("KeyValuePair", StringComparison.Ordinal);

    /// <summary>An object's fields, or a collection's items.</summary>
    private static List<(FieldInfo? Field, object? Value)> Contents(object holder)
    {
        if (holder is IEnumerable items && !IsTheSimulators(holder.GetType())) return items.Cast<object?>().Select(item => ((FieldInfo?)null, item)).ToList();
        var contents = new List<(FieldInfo? Field, object? Value)>();
        for (var type = holder.GetType(); type != null && type != typeof(object); type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                contents.Add((field, field.GetValue(holder)));
        return contents;
    }
}
