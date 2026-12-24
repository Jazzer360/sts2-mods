using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A state's fingerprint (SimState.FullKey, decision #894): everything its JSON holds, hashed as it's written into a buffer each thread keeps, no text made of
/// it. A big state's JSON is a few hundred thousand characters: made as a string on every change of the board (twice in multiplayer, with teammates'
/// hands and without), it was garbage big enough for the game's slowest kind of collection.
/// </summary>
internal static class SimFingerprint
{
    /// <summary>
    /// As a state is written (SimJson.Options), its enums as numbers, but the cards a teammate's hand could hold (SimUnseenCards) by their own fingerprint:
    /// one object is in both the state with their hand and the one without, and its cards' plays are most of either.
    /// </summary>
    internal static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        WriteIndented = false,
        TypeInfoResolver = SimJson.KeyOptions.TypeInfoResolver,
        Converters = { new UnseenByFingerprint() },
    };

    /// <summary>This thread's buffers not in use, each with its writer: two, as a value written inside another's (the unseen cards in a state) has its own.</summary>
    [ThreadStatic] private static Stack<(ArrayBufferWriter<byte> Buffer, Utf8JsonWriter Writer)>? _free;

    /// <summary>The fingerprint of <paramref name="value"/> as <paramref name="options"/> write it: the same for two that hold the same.</summary>
    internal static long Of<T>(T value, JsonSerializerOptions options)
    {
        _free ??= new();
        if (!_free.TryPop(out var kept))
        {
            var made = new ArrayBufferWriter<byte>(initialCapacity: 1 << 16);
            kept = (made, new Utf8JsonWriter(made, new JsonWriterOptions { SkipValidation = true }));
        }
        var (buffer, writer) = kept;
        buffer.ResetWrittenCount();
        writer.Reset(buffer);
        JsonSerializer.Serialize(writer, value, options);
        writer.Flush();
        var hash = Of(buffer.WrittenSpan);
        _free.Push(kept); // not one whose write threw
        return hash;
    }

    /// <summary>A hash of the bytes, eight at a time: each step can be undone, so two texts that differ anywhere end alike only by chance.</summary>
    private static long Of(ReadOnlySpan<byte> bytes)
    {
        var hash = 14695981039346656037UL ^ (ulong)bytes.Length;
        var words = MemoryMarshal.Cast<byte, ulong>(bytes);
        foreach (var word in words) hash = Mixed(hash, word);
        foreach (var last in bytes[(words.Length * sizeof(ulong))..]) hash = Mixed(hash, last);
        return unchecked((long)hash);
    }

    private static ulong Mixed(ulong hash, ulong next) => unchecked(BitOperations.RotateLeft((hash ^ next) * 0x9E3779B97F4A7C15UL, offset: 29) * 0xBF58476D1CE4E5B9UL);

    /// <summary>Each object's own, kept as long as the object is (it's never changed once made: SimUnseenCards).</summary>
    private static readonly ConditionalWeakTable<SimUnseenCards, object> Unseen = new();

    private sealed class UnseenByFingerprint : JsonConverter<SimUnseenCards>
    {
        public override SimUnseenCards Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("a fingerprint isn't read back");

        public override void Write(Utf8JsonWriter writer, SimUnseenCards value, JsonSerializerOptions options) =>
            writer.WriteNumberValue((long)Unseen.GetValue(value, static unseen => SimFingerprint.Of(unseen, SimJson.KeyOptions)));
    }
}
