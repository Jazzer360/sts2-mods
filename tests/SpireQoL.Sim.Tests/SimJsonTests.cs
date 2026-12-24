using System.Collections;
using System.Reflection;
using System.Text.Json;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What the state's JSON holds (SimJson): every action as what it is, with every member, so a report's start state replays as it
/// ran, and a hand card's key (SimHandCard.Key, decision #140) reads everything the simulator does with the card. Built by
/// reflection over every action kind and every field of a play, with a value that isn't the default, so a new action or field is
/// covered without listing it; a member of a type the sampler doesn't know fails here, to be taught.
/// </summary>
public class SimJsonTests
{
    [Fact]
    public void TheLoadWorksOutEveryTypeAStateIsWrittenWith()
    {
        // SimJson.Warm (decision #254) follows a state's members to every kind of action and condition (each written under its name), not
        // just the state: what the first board's key would otherwise work out on the game's thread.
        var types = SimJson.Warm();
        Assert.Contains(typeof(SimEnemy), types);
        Assert.Contains(typeof(SimPlayer), types);
        Assert.Contains(typeof(SimHandCard), types);
        Assert.All(SimJson.ActionKinds, kind => Assert.Contains(kind, types));
        Assert.All(SimJson.ConditionKinds, kind => Assert.Contains(kind, types));
    }

    [Fact]
    public void EveryActionRoundTripsWithEveryMember()
    {
        Assert.NotEmpty(SimJson.ActionKinds);
        Assert.Equal(SimJson.ActionKinds.Count, SimJson.ActionKinds.Select(kind => kind.Name).Distinct().Count()); // "$action" names are unique
        foreach (var kind in SimJson.ActionKinds)
        {
            var action = (SimAction)Sample(kind);
            var json = JsonSerializer.Serialize(action, SimJson.Options);
            var read = JsonSerializer.Deserialize<SimAction>(json, SimJson.Options)!;
            Assert.Equal(kind, read.GetType());
            Assert.Equal(json, JsonSerializer.Serialize(read, SimJson.Options)); // every value came back
            using var document = JsonDocument.Parse(json);
            foreach (var member in Members(kind))
                Assert.True(document.RootElement.TryGetProperty(member.Name, out _), $"{kind.Name}.{member.Name} isn't written");
        }
    }

    [Fact]
    public void EnumsAreWrittenAndReadByNameOnly()
    {
        // A script names what it means ("Exhausted", not 9), so a report stays readable when an enum's numbers move (decision #213); it's read by a name
        // its enum has, and only that (decision #844).
        var action = new CardEventAction(CardEvent.Exhausted, Count: 2) { Indirect = true };
        var json = JsonSerializer.Serialize<SimAction>(action, SimJson.Options);
        Assert.Contains("\"Event\":\"Exhausted\"", json, StringComparison.Ordinal);
        Assert.Equal(action, JsonSerializer.Deserialize<SimAction>(json, SimJson.Options));
        var number = json.Replace("\"Event\":\"Exhausted\"", $"\"Event\":{(int)CardEvent.Exhausted}", StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SimAction>(number, SimJson.Options));
        // Flags too (a damage's props): their names, joined; a number, or a name among them no member has, isn't read.
        var props = JsonSerializer.Serialize(SimProps.Move | SimProps.Unpowered, SimJson.Options);
        Assert.Equal(SimProps.Move | SimProps.Unpowered, JsonSerializer.Deserialize<SimProps>(props, SimJson.Options));
        Assert.Equal(SimProps.None, JsonSerializer.Deserialize<SimProps>(JsonSerializer.Serialize(SimProps.None, SimJson.Options), SimJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SimProps>("12", SimJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SimProps>("\"Move, Sideways\"", SimJson.Options));
    }

    [Theory]
    [InlineData("-1092492883")]
    [InlineData("\"-1092492883\"")]
    [InlineData("\"1\"")]
    [InlineData("\"Strike, Defend\"")]
    [InlineData("\"strike\"")]
    [InlineData("\"SparkTag\"")]
    public void AReplaysEnumWrittenAsANumberOrANameNoMemberHasIsNeverRead(string written)
    {
        // A replay hands the simulator its card's tags, which its per-tag tables index by (SimKeys.FirstThisTurn: decision #840's crash). A tag written as a
        // number (a modded tag printed by the game as its number), a list, a wrong case or a name SimCardTag doesn't have isn't read: the state isn't.
        var state = new SimState();
        state.You.AutoHand = new() { new SimHandCard { Id = 1, Name = "StrikeIronclad", Cost = 1, Card = new SimCard("StrikeIronclad", SimCardType.Attack) { Tags = { SimCardTag.Strike } } } };
        var json = state.ToJson();
        Assert.Contains("\"Tags\":[\"Strike\"]", json, StringComparison.Ordinal);
        Assert.Equal(new[] { SimCardTag.Strike }, SimState.FromJson(json).You.AutoHand![0].Card!.Tags);
        var changed = json.Replace("\"Tags\":[\"Strike\"]", $"\"Tags\":[{written}]", StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => SimState.FromJson(changed));
    }

    [Fact]
    public void EveryReplayCaseNamesItsEnums()
    {
        // The replay cases and the caps' cases were written before decision #213 in part (an orb's Kind 0, a card's Type 0): migrated to names (decision #844),
        // every one still reads.
        var cases = Path.Combine(AppContext.BaseDirectory, "Cases");
        foreach (var file in Directory.GetFiles(cases, "*.json", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            SimState.FromJson(document.RootElement.GetProperty("state").GetRawText());
            if (document.RootElement.TryGetProperty("play", out var play)) JsonSerializer.Deserialize<SimPlay>(play.GetRawText(), SimJson.Options);
        }
    }

    [Fact]
    public void EveryConditionRoundTripsWithEveryMember()
    {
        // A WhenAction's condition (decision #190) is written as what it is, like an action.
        Assert.NotEmpty(SimJson.ConditionKinds);
        foreach (var kind in SimJson.ConditionKinds)
        {
            var condition = (SimCondition)Sample(kind);
            var json = JsonSerializer.Serialize(condition, SimJson.Options);
            var read = JsonSerializer.Deserialize<SimCondition>(json, SimJson.Options)!;
            Assert.Equal(kind, read.GetType());
            Assert.Equal(json, JsonSerializer.Serialize(read, SimJson.Options));
            using var document = JsonDocument.Parse(json);
            foreach (var member in Members(kind).Where(member => member.Name != nameof(SimCondition.Test)))
                Assert.True(document.RootElement.TryGetProperty(member.Name, out _), $"{kind.Name}.{member.Name} isn't written");
        }
    }

    [Fact]
    public void AStateWithAnAutoHandReplaysItsActions()
    {
        var state = new SimState();
        state.You.AutoHand = new() { new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { (SimPlay)Sample(typeof(SimPlay)) } } };
        var json = state.ToJson();
        Assert.Equal(json, SimState.FromJson(json).ToJson());
        Assert.Contains("\"$action\"", json);
    }

    [Fact]
    public void NoOneIsWrittenAsNullAndOldStatesMinusOneReadsAsNoOne()
    {
        // Aimed at no one is Who.None, written as null; a state written before it said -1 (never you in a target: a card isn't
        // aimed at you), and reads as no one.
        var state = new SimState();
        state.You.AutoHand = new() { new SimHandCard { Name = "HowlFromBeyond", Plays = { new SimPlay { Name = "HowlFromBeyond" } } } };
        var json = state.ToJson();
        Assert.Contains("\"TargetId\":null", json);
        Assert.Equal(Who.None, SimState.FromJson(json).You.AutoHand![0].Plays[0].TargetId);
        var old = SimState.FromJson(json.Replace("\"TargetId\":null", "\"TargetId\":-1"));
        Assert.Equal(Who.None, old.You.AutoHand![0].Plays[0].TargetId);
        Assert.Equal(2, SimState.FromJson(json.Replace("\"TargetId\":null", "\"TargetId\":2")).You.AutoHand![0].Plays[0].TargetId);
    }

    [Fact]
    public void APlayBuiltFromAMemberTheGameCouldntGiveIsUnknown()
    {
        // The adapter couldn't read a member while building the play (Sts2State.ReadScope): the play is a guess, named by it.
        var play = new SimPlay { Name = "Strike", HandCard = 7, Before = { new UnreadAction("PenNib.AttackToDouble") } };
        var branch = Assert.Single(SimEngine.Run(new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } }, play).Branches);
        Assert.Equal(SimState.Unread("PenNib.AttackToDouble"), branch.Unmodelled);
    }

    [Fact]
    public void AHandCardsKeyReadsEveryFieldOfItsPlaysButNotWhichCardItIs()
    {
        SimHandCard Card(int id, Action<SimPlay>? change = null)
        {
            var play = new SimPlay { HandCard = id };
            change?.Invoke(play);
            return new SimHandCard { Id = id, Name = "Strike", IsAttack = true, Cost = 1, Plays = { play } };
        }
        var key = Card(id: 11).Key;
        Assert.Equal(key, Card(id: 12).Key); // another copy: its id and its plays' HandCard aren't what it is
        Assert.NotEqual(key, new SimHandCard { Id = 11, Name = "Bash", IsAttack = true, Cost = 1, Plays = { new SimPlay { HandCard = 11 } } }.Key);
        Assert.NotEqual(key, new SimHandCard { Id = 11, Name = "Strike", IsAttack = false, Cost = 1, Plays = { new SimPlay { HandCard = 11 } } }.Key);
        Assert.NotEqual(key, new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 0, Plays = { new SimPlay { HandCard = 11 } } }.Key);
        Assert.NotEqual(key, new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { new SimPlay { HandCard = 11 }, new SimPlay { HandCard = 11 } } }.Key);
        Assert.NotEqual(key, Card(id: 11, play => play.HandCard = 0).Key); // a play that isn't this card's own is something else
        foreach (var field in typeof(SimPlay).GetFields(BindingFlags.Instance | BindingFlags.Public).Where(field => field.Name != nameof(SimPlay.HandCard)))
            Assert.True(key != Card(id: 11, play => field.SetValue(play, Sample(field.FieldType))).Key, $"SimPlay.{field.Name} isn't in a hand card's key");
    }

    [Fact]
    public void ADrawnCopyHasTheKeyOfTheCardItCopiesAndItsPlays()
    {
        var card = new SimHandCard { Id = 31, Name = "Strike", IsAttack = true, Cost = 1, Plays = { new SimPlay { HandCard = 31, Hits = 1 }, new SimPlay { HandCard = 0, Hits = 2 } } };
        var drawn = card.CopyWithId(-1001);
        Assert.Equal(-1001, drawn.Id);
        Assert.Equal(new[] { -1001, 0 }, drawn.Plays.Select(play => play.HandCard)); // its own play is the copy's; one that isn't stays so
        Assert.Equal(new[] { 31, 0 }, card.Plays.Select(play => play.HandCard)); // the card it copies is untouched
        Assert.Equal(card.Key, drawn.Key);
        Assert.Equal(card.Key, new SimHandCard { Id = -1001, Name = "Strike", IsAttack = true, Cost = 1, Plays = drawn.Plays }.Key); // as if read from scratch
    }

    private static IEnumerable<MemberInfo> Members(Type type) =>
        type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.GetIndexParameters().Length == 0 && property.Name != "EqualityContract")
            .Cast<MemberInfo>().Concat(type.GetFields(BindingFlags.Instance | BindingFlags.Public));

    /// <summary>
    /// A value of a type that isn't its default: collections hold one sample, objects have every member set, except a member that holds (itself, or
    /// in a collection) a type already being sampled around it (<paramref name="within"/>): a hand card's play's pile profile's own plays (SimPlay.PileProfile,
    /// SimDrawCard.FromPile), an upgraded copy (SimHandCard.Upgraded, SimDrawCard.UpgradedTo), each sampled once, not forever.
    /// </summary>
    private static object Sample(Type type, int depth = 0, IReadOnlySet<Type>? within = null)
    {
        // An upgrade of a teammate's hand holds the cards it could be, each with its plays (UpgradeCardsAction.Unseen, decision #922): the deepest nesting today.
        if (depth > 16) throw new InvalidOperationException($"{type.Name} nests too deep to sample");
        within ??= new HashSet<Type>();
        if (Nullable.GetUnderlyingType(type) is { } inner) return Sample(inner, depth, within);
        if (type == typeof(int)) return 3;
        if (type == typeof(long)) return 4L;
        if (type == typeof(decimal)) return 2.5m;
        if (type == typeof(double)) return 1.5;
        if (type == typeof(bool)) return true;
        if (type == typeof(string)) return "Probe";
        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return values.GetValue(values.Length > 1 ? 1 : 0)!;
        }
        if (type.GetMethod("Of", BindingFlags.Static | BindingFlags.Public, [typeof(string)]) is { } named && named.ReturnType == type) return named.Invoke(null, ["Probe"])!;
        if (type == typeof(NamedCounts)) return NamedCounts.Empty.With("Probe", amount: 3);
        if (type == typeof(PowerSet)) return PowerSet.Empty.With(PowerId.Of("Probe"), amount: 3); // a spawn's powers (MoveSpawnAction)
        if (type == typeof(SimAction)) return new HitYouAction(Name: "Probe", Amount: 3);
        if (type == typeof(SimCondition)) return new CountCondition(SimCounted.HandMatching, SimCompare.Greater, Than: 3) { Filter = "Probe", At = "Probe", Matching = 3, Before = 3 };
        if (type.IsGenericType && type.Name.StartsWith("ValueTuple", StringComparison.Ordinal))
            return Activator.CreateInstance(type, type.GetGenericArguments().Select(element => Sample(element, depth + 1, within)).ToArray())!;
        if (type.IsGenericType && type.GetGenericArguments() is [var keyType, var valueType] && typeof(IEnumerable).IsAssignableFrom(type) && type.Name.Contains("Dictionary"))
        {
            var dictionary = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(keyType, valueType))!;
            dictionary.Add(Sample(keyType, depth + 1, within), Sample(valueType, depth + 1, within));
            return dictionary;
        }
        if (type.IsGenericType && type.GetGenericArguments() is [var elementType] && typeof(IEnumerable).IsAssignableFrom(type))
        {
            // The collection itself when it can be made (a HashSet), else a list (an IReadOnlyList).
            var collection = Activator.CreateInstance(type.IsInterface || type.IsAbstract ? typeof(List<>).MakeGenericType(elementType) : type)!;
            collection.GetType().GetMethod("Add", [elementType])!.Invoke(collection, [Sample(elementType, depth + 1, within)]);
            return collection;
        }
        if (type.IsAbstract || type.IsInterface || type.IsPrimitive) throw new InvalidOperationException($"teach Sample to make a {type.Name}");
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var sample = constructor.Invoke(constructor.GetParameters().Select(parameter => Sample(parameter.ParameterType, depth + 1, within)).ToArray());
        var inside = new HashSet<Type>(within) { type };
        // The type a member holds, itself or in a collection.
        static Type Held(Type member) =>
            Nullable.GetUnderlyingType(member) ?? (member.IsGenericType && typeof(IEnumerable).IsAssignableFrom(member) && member.GetGenericArguments() is [var element] ? element : member);
        bool Nested(Type member) => Held(member) is var held && (held == type ? depth > 0 : within.Contains(held));
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public).Where(field => !field.IsInitOnly && !Nested(field.FieldType))) field.SetValue(sample, Sample(field.FieldType, depth + 1, inside));
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.CanWrite && property.GetIndexParameters().Length == 0 && !Nested(property.PropertyType)))
            property.SetValue(sample, Sample(property.PropertyType, depth + 1, inside));
        return sample;
    }
}
