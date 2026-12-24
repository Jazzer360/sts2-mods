using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SpireQoL.Sim;

/// <summary>
/// How the simulator's state is written as JSON (SimState.ToJson: reports' start states, replay cases) and what a hand card's
/// key is read from (SimHandCard.Key). Actions are written as what they are: each kind under its name in "$action", with every
/// member (an action written as its base type would be an empty object, and a replayed play would do nothing).
/// </summary>
public static class SimJson
{
    /// <summary>Every kind of action (each record deriving from SimAction), by name: found, never listed, so a new one is never left out.</summary>
    public static readonly IReadOnlyList<Type> ActionKinds = typeof(SimAction).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(SimAction).IsAssignableFrom(type))
        .OrderBy(type => type.Name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Reports' start states and replay cases: every enum by its name (a script says "Exhausted", not 9, so it stays readable when an enum's numbers
    /// move), read only by a name it has (EnumNameJson, decision #844): a number, or a name no member has, isn't read.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        WriteIndented = false,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ActionsByKind } },
        Converters = { new EnumNameJson() },
    };

    /// <summary>
    /// What a hand card's key hashes (SimHandCard.Key): its enums as numbers, as the key always hashed them. A key is an identity, never read back,
    /// so the names change nothing but the hash, which orders branches (a hand card's key is in the branch key).
    /// </summary>
    public static readonly JsonSerializerOptions KeyOptions = new()
    {
        IncludeFields = true,
        WriteIndented = false,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ActionsByKind } },
    };

    /// <summary>
    /// Works out how every type a state and a hand card's key are written with is written (each type the options meet: its members, its
    /// elements, its kinds), once a launch, on a worker as the mod loads: the first board a fight reads is keyed by its fingerprint (SimState.FullKey)
    /// and its hand cards by theirs (SimHandCard.Key), and working that out for the whole state on the game's thread took a tenth of a second.
    /// Then an empty state and hand card are written, so the writers' own code is ready too. Nothing is shared but the options' caches.
    /// </summary>
    /// <returns>Every type worked out.</returns>
    public static IReadOnlySet<Type> Warm()
    {
        var types = new HashSet<Type>();
        foreach (var (options, root) in new[] { (SimFingerprint.Options, typeof(SimState)), (Options, typeof(SimState)), (KeyOptions, typeof(SimHandCard)), (KeyOptions, typeof(SimUnseenCards)), (Options, typeof(SimHandCard)) })
        {
            var seen = new HashSet<Type>();
            var pending = new Stack<Type>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var type = pending.Pop();
                if (!seen.Add(type)) continue;
                JsonTypeInfo? info = null;
                try { info = options.GetTypeInfo(type); }
                catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException) { continue; } // a type it can't write: met only as null
                types.Add(type);
                foreach (var property in info.Properties) pending.Push(property.PropertyType);
                if (info.ElementType is { } element) pending.Push(element);
                if (info.KeyType is { } key) pending.Push(key);
                foreach (var kind in info.PolymorphismOptions?.DerivedTypes ?? (IList<JsonDerivedType>)Array.Empty<JsonDerivedType>()) pending.Push(kind.DerivedType);
            }
        }
        _ = new SimState().FullKey();
        _ = new SimState().ToJson();
        _ = new SimHandCard { Name = "", Plays = new List<SimPlay> { new() } }.Key;
        return types;
    }

    /// <summary>Every kind of condition (each record deriving from SimCondition), by name, found the same way.</summary>
    public static readonly IReadOnlyList<Type> ConditionKinds = typeof(SimCondition).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(SimCondition).IsAssignableFrom(type))
        .OrderBy(type => type.Name, StringComparer.Ordinal).ToList();

    private static void ActionsByKind(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(SimCondition))
        {
            typeInfo.PolymorphismOptions = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "$condition",
                UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
            };
            foreach (var kind in ConditionKinds) typeInfo.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(kind, kind.Name));
            return;
        }
        if (typeInfo.Type != typeof(SimAction)) return;
        typeInfo.PolymorphismOptions = new JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "$action",
            UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
        };
        foreach (var kind in ActionKinds) typeInfo.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(kind, kind.Name));
    }
}

/// <summary>
/// The main rules a state names (decision #169), by name: one a later build no longer has (its branches' code is read now: Buffer's Brightest Flame,
/// decision #230) is left out as it's read, so a report written before still reads. Written as the enum's names, as every enum is (decision #213).
/// </summary>
public sealed class MainRuleJson : JsonConverter<MainRule>
{
    private static readonly MainRule AllRules = Enum.GetValues<MainRule>().Aggregate(MainRule.None, (all, rule) => all | rule);

    public override MainRule Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return (MainRule)reader.GetInt32() & AllRules;
        var rules = MainRule.None;
        foreach (var name in (reader.GetString() ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (EnumNames.TryParse<MainRule>(name, out var rule)) rules |= rule;
        return rules;
    }

    public override void Write(Utf8JsonWriter writer, MainRule value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

/// <summary>
/// A creature id that may be no one (a play's target, who cast Hex): no one (Who.None) is written as null. Read, null is no one,
/// and so is -1, which meant no one in states written before Who.None (a target is never you, the other -1).
/// </summary>
public sealed class CreatureIdJson : JsonConverter<int>
{
    public override bool HandleNull => true;

    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? Who.None : reader.GetInt32() is var id && id == -1 ? Who.None : id;

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        if (value == Who.None) writer.WriteNullValue();
        else writer.WriteNumberValue(value);
    }
}

/// <summary>
/// Every enum of the simulator's JSON by a name its type has, and only that (decision #844, as EnumNames reads the game's names: decision #840). Written
/// as the framework's JsonStringEnumConverter writes it (a member's name; a flags enum's names joined by ", "). Read through EnumNames: a number ("Kind": 2,
/// as states written before decision #213 had them), a name no member has, or a list for an enum that isn't flags is no value, and the state isn't read
/// (a JsonException), so a replay can never hand the simulator a value no member has, which its per-tag tables would index by.
/// </summary>
public sealed class EnumNameJson : JsonConverterFactory
{
    private static readonly JsonStringEnumConverter Writer = new();

    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter?)Activator.CreateInstance(typeof(Named<>).MakeGenericType(typeToConvert), Writer.CreateConverter(typeToConvert, options));

    /// <summary>The value an enum's JSON text names: each of a flags enum's names, or one name; null where any isn't a member's.</summary>
    internal static TEnum? ValueOf<TEnum>(string? text) where TEnum : struct, Enum
    {
        if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false)) return EnumNames.TryParse<TEnum>(text, out var value) ? value : null;
        if (string.IsNullOrEmpty(text)) return null;
        ulong bits = 0;
        foreach (var name in text.Split(','))
        {
            if (!EnumNames.TryParse<TEnum>(name.Trim(), out var member)) return null;
            bits |= Convert.ToUInt64(member, System.Globalization.CultureInfo.InvariantCulture);
        }
        return (TEnum)Enum.ToObject(typeof(TEnum), bits);
    }

    private sealed class Named<TEnum>(JsonConverter written) : JsonConverter<TEnum> where TEnum : struct, Enum
    {
        private readonly JsonConverter<TEnum> _written = (JsonConverter<TEnum>)written;

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && ValueOf<TEnum>(reader.GetString()) is { } value ? value
                : throw new JsonException($"{typeof(TEnum).Name} is read by a member's name only, not {Shown(ref reader)}");

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => _written.Write(writer, value, options);

        public override TEnum ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ValueOf<TEnum>(reader.GetString()) is { } value ? value : throw new JsonException($"{typeof(TEnum).Name} is read by a member's name only, not {Shown(ref reader)}");

        public override void WriteAsPropertyName(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => _written.WriteAsPropertyName(writer, value, options);

        private static string Shown(ref Utf8JsonReader reader) => reader.TokenType switch
        {
            JsonTokenType.String or JsonTokenType.PropertyName => "\"" + reader.GetString() + "\"",
            JsonTokenType.Number => "the number " + System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            var token => token.ToString(),
        };
    }
}
