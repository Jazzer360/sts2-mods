using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The simulator's start states a dev report carries (its extra's sim_state, sim_state_after and sim_play), read whatever version of the mod wrote it
/// (decision #864): each older shape is brought to today's (<see cref="Upgrade"/>), then read as the simulator reads a state (SimState.FromJson), so its
/// rules on what it reads stand (decision #844: an enum by a member's name only). A shape the simulator's JSON drops gets its upgrade here and a trimmed
/// fixture of it (ReportShapes/*.json, ReportStartsTests), so every report kept stays readable. For tools and tests: the mod never reads a report back.
/// </summary>
public static class ReportStarts
{
    /// <summary>One report's starts: its start state, the state after its play (null without one), and its play (a play check's: decision #853).</summary>
    public sealed record Starts(SimState State, SimState? After, SimPlay? Play);

    /// <summary>A report's starts; null for a report that carries no start state. Throws (a JsonException) for one whose shape isn't read.</summary>
    public static Starts? Read(string reportJson)
    {
        var report = JsonNode.Parse(reportJson);
        if (report?["extra"] is not JsonObject extra || Text(extra["sim_state"]) is not { } start) return null;
        var after = Text(extra["sim_state_after"]);
        var play = Text(extra["sim_play"]);
        return new Starts(State(start), after == null ? null : State(after), play == null ? null : Read<SimPlay>(play));
    }

    /// <summary>A start state as a report or a replay case wrote it, in any shape it was ever written in.</summary>
    public static SimState State(string json) => Read<SimState>(json);

    private static T Read<T>(string json)
    {
        var node = JsonNode.Parse(json) ?? throw new JsonException("an empty state");
        node = Upgrade(node, typeof(T));
        return JsonSerializer.Deserialize<T>(node.ToJsonString(), SimJson.Options) ?? throw new JsonException("an empty state");
    }

    /// <summary>A report's extra value: a JSON text kept as a string (how reports write it), or the object itself.</summary>
    private static string? Text(JsonNode? value) => value switch
    {
        null => null,
        JsonValue text when text.TryGetValue<string>(out var written) => written,
        _ => value.ToJsonString(),
    };

    /// <summary>
    /// <paramref name="node"/>, read as a <paramref name="type"/>, brought to today's shape: walked as the simulator's JSON reads it (each object's
    /// members, a list's items, a dictionary's keys and values, an action or a condition as its kind), each older shape met replaced. Returns the node to
    /// keep in its place.
    /// </summary>
    internal static JsonNode Upgrade(JsonNode node, Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum) return node is JsonValue value && value.GetValueKind() == JsonValueKind.Number ? NamedEnum(value, type) : node;
        JsonTypeInfo info;
        try { info = SimJson.Options.GetTypeInfo(type); }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or ArgumentException) { return node; }
        switch (node)
        {
            case JsonArray items when info.ElementType is { } element:
                for (var i = 0; i < items.Count; i++)
                    if (items[i] is { } item) Replace(items, i, Upgrade(item, element));
                break;
            case JsonObject members when info.Kind == JsonTypeInfoKind.Dictionary && info.ElementType is { } valueType:
                foreach (var (key, value) in members.ToList())
                {
                    var newKey = info.KeyType is { IsEnum: true } keyType && long.TryParse(key, out var number) ? NameOf(keyType, number) ?? key : key;
                    var newValue = value == null ? null : Upgrade(value, valueType);
                    if (newKey == key && ReferenceEquals(newValue, value)) continue;
                    members.Remove(key);
                    members[newKey] = newValue?.Parent == null ? newValue : newValue.DeepClone();
                }
                break;
            case JsonObject members when info.Kind == JsonTypeInfoKind.Object:
                var kind = KindOf(members, info) ?? info;
                foreach (var property in kind.Properties)
                    if (members[property.Name] is { } value && property.CustomConverter == null)
                    {
                        var upgraded = Upgrade(value, property.PropertyType);
                        if (!ReferenceEquals(upgraded, value)) members[property.Name] = upgraded;
                    }
                break;
        }
        return node;
    }

    /// <summary>The kind a polymorphic object is written as ("$action": its class's name), or null for one that isn't.</summary>
    private static JsonTypeInfo? KindOf(JsonObject members, JsonTypeInfo info)
    {
        if (info.PolymorphismOptions is not { } kinds || members[kinds.TypeDiscriminatorPropertyName] is not JsonValue written || !written.TryGetValue<string>(out var name)) return null;
        var derived = kinds.DerivedTypes.FirstOrDefault(kind => kind.TypeDiscriminator as string == name).DerivedType;
        return derived == null ? null : SimJson.Options.GetTypeInfo(derived);
    }

    private static void Replace(JsonArray items, int index, JsonNode upgraded)
    {
        if (ReferenceEquals(items[index], upgraded)) return;
        items[index] = upgraded;
    }

    /// <summary>An enum written as a number (before decision #213): by the name that number had then, or left as it is (so it isn't read) where none.</summary>
    private static JsonNode NamedEnum(JsonValue value, Type type) =>
        value.TryGetValue<long>(out var number) && NameOf(type, number) is { } name ? JsonValue.Create(name)! : value;

    /// <summary>
    /// The name <paramref name="number"/> stood for in <paramref name="type"/> when states were written with numbers; a flags enum's bits by their
    /// names, joined as the framework writes them. Null where no name had it.
    /// </summary>
    private static string? NameOf(Type type, long number)
    {
        if (!Numbered.TryGetValue(type.Name, out var names)) return null;
        if (names.TryGetValue(number, out var name)) return name;
        if (!type.IsDefined(typeof(FlagsAttribute), inherit: false) || number <= 0) return null;
        var parts = names.Where(pair => pair.Key > 0 && (number & pair.Key) == pair.Key).ToList();
        return parts.Sum(pair => pair.Key) == number ? string.Join(", ", parts.Select(pair => pair.Value)) : null;
    }

    /// <summary>
    /// Each of the simulator's enums by the numbers states were written with until decision #213 (reports from 1.27.2 and before, up to c80fcf8e): those
    /// numbers held from 1.21.0 on (members were added at the end or kept their numbers: CardEvent's, written out), so one table reads them all. MainRule
    /// isn't here: its own converter reads a number (decision #230).
    /// </summary>
    internal static readonly Dictionary<string, Dictionary<long, string>> Numbered = new(StringComparer.Ordinal)
    {
        ["ActedSeen"] = new() { [0] = "Flash", [1] = "StatusCleared", [2] = "NoEnergyLeft", [3] = "CounterPassedLimit" },
        ["CardEvent"] = new() { [0] = "Drawn", [1] = "Exhausted", [2] = "Discarded", [3] = "Generated", [6] = "StarsGained", [7] = "StarsSpent", [8] = "Shuffled", [9] = "EnergySpent", [10] = "EnergyGained", [11] = "ArrowDislodged" },
        ["CreatureKind"] = new() { [0] = "You", [1] = "Teammate", [2] = "YourOsty", [3] = "Enemy", [4] = "None" },
        ["ExhaustPick"] = new() { [0] = "Random", [1] = "All", [2] = "Chosen" },
        ["HandTakeWay"] = new() { [0] = "Each", [1] = "Pick", [2] = "Random" },
        ["HistoryDetail"] = new() { [0] = "None", [1] = "Unblocked", [2] = "ZeroEnergy", [4] = "FirstInSeries", [8] = "Ethereal", [16] = "NotAutoPlay", [32] = "NotHandDraw", [64] = "PoweredAttack" },
        ["HistoryKind"] = new() { [0] = "CardPlayStarted", [1] = "CardPlayFinished", [2] = "CardDrawn", [3] = "CardDiscarded", [4] = "CardExhausted", [5] = "CardGenerated", [6] = "CardAfflicted", [7] = "DamageReceived", [8] = "CreatureAttacked", [9] = "BlockGained", [10] = "PowerReceived", [11] = "EnergySpent", [12] = "OrbChanneled", [13] = "StarsModified", [14] = "Summoned", [15] = "ArrowShot", [16] = "MonsterPerformedMove", [17] = "PotionUsed" },
        ["HistoryScope"] = new() { [0] = "ThisTurn", [1] = "ThisFight" },
        ["HistoryWhose"] = new() { [0] = "Anyone", [1] = "Owner", [2] = "OwnersOsty" },
        ["HookFact"] = new() { [0] = "Amount", [1] = "PlayIsOwners", [2] = "CardType", [3] = "CardEthereal", [4] = "CardTag", [5] = "CardEnergy", [6] = "EventIsOwners", [7] = "CardIs", [8] = "OwnersTurn", [9] = "ApplierIsOwner", [10] = "PowerIs", [11] = "PowerIn", [12] = "PowerAmount", [13] = "PowerIsDebuff", [14] = "StarsSpent", [15] = "PowerOnEnemy", [16] = "DealerIsOwner", [17] = "DealerIsOwnersPet", [18] = "TargetIsOwner", [19] = "PoweredAttack", [20] = "PoweredBlock", [21] = "CardOrMonsterMove", [22] = "FromCard", [23] = "CardIsOwners", [24] = "TakesPart", [25] = "TakeBound", [26] = "BoundTaken", [27] = "PlayCountSoFar", [28] = "HitUnblocked", [29] = "OwnerBlock", [30] = "OwnerHandCount", [31] = "OwnerDead", [32] = "TurnNumber", [33] = "OwnerOrbCount", [34] = "DeadIsApplier", [35] = "DeadIsOwner", [36] = "HasApplier", [37] = "ApplierIsPlayer", [38] = "PlayIsAppliers", [39] = "CreatureThere", [40] = "CreatureIsPlayer", [41] = "CreatureIsMonster", [42] = "CreatureHasPower", [43] = "CreatureHasRelic", [44] = "CreaturePowerAmount", [45] = "SameCreature", [46] = "SameSide", [47] = "CreatureOnPlayersSide", [48] = "EnemiesTurn", [49] = "OpponentsPowerAmount", [50] = "SourceCardIs", [51] = "HitTotal", [52] = "CausedByEthereal", [53] = "HpLostSoFar" },
        ["HookName"] = new() { [0] = "BeforeCardPlayed", [1] = "AfterCardPlayed", [2] = "AfterCardDrawn", [3] = "AfterCardExhausted", [4] = "AfterCardDiscarded", [5] = "AfterCardGeneratedForCombat", [6] = "AfterShuffle", [7] = "AfterStarsSpent", [8] = "AfterStarsGained", [9] = "AfterEnergySpent", [10] = "AfterArrowDislodged", [11] = "AfterPowerAmountChanged", [12] = "BeforeSideTurnEndVeryEarly", [13] = "BeforeSideTurnEndEarly", [14] = "BeforeSideTurnEnd", [15] = "AfterSideTurnEnd", [16] = "AfterSideTurnEndLate", [17] = "ModifyCardPlayCount", [18] = "AfterModifyingCardPlayCount", [19] = "AfterDamageGiven", [20] = "AfterDamageReceived", [21] = "AfterDeath", [22] = "ModifyDamageAdditive", [23] = "ModifyDamageMultiplicative", [24] = "ModifyDamageMultiplicativeLate", [25] = "ModifyBlockAdditive", [26] = "ModifyBlockMultiplicative", [27] = "AfterApplied", [28] = "BeforeSideTurnStart", [29] = "AfterSideTurnStart", [30] = "AfterSideTurnStartLate", [31] = "AfterOrbChanneled", [32] = "OwnCommand", [33] = "ModifyHpLostBeforeOsty", [34] = "ModifyHpLostBeforeOstyLate", [35] = "ModifyHpLostAfterOsty", [36] = "ModifyHpLostAfterOstyLate", [37] = "AfterModifyingHpLostBeforeOsty", [38] = "AfterModifyingHpLostAfterOsty" },
        ["HookOperation"] = new() { [0] = "Add", [1] = "Subtract", [2] = "Multiply", [3] = "Divide", [4] = "Remainder", [5] = "Equal", [6] = "NotEqual", [7] = "Less", [8] = "LessOrEqual", [9] = "Greater", [10] = "GreaterOrEqual", [11] = "And", [12] = "Or", [13] = "Min", [14] = "Max" },
        ["HookOutcome"] = new() { [0] = "KillsIt", [1] = "KillsAnother", [2] = "KillsOne" },
        ["HookTarget"] = new() { [0] = "Owner", [1] = "AllEnemies", [2] = "RandomEnemy", [3] = "PowerOwner", [4] = "HitTarget" },
        ["HookWho"] = new() { [0] = "Owner", [1] = "Dealer", [2] = "Target", [3] = "Dead", [4] = "PowerOwner", [5] = "Applier", [6] = "NoOne" },
        ["InHand"] = new() { [0] = "Damage", [1] = "HpLoss", [2] = "HandSize" },
        ["Kind"] = new() { [0] = "EvokeFront", [1] = "EvokeAllTwice", [2] = "Channel", [3] = "Slots" },
        ["ListenerKind"] = new() { [0] = "Power", [1] = "Relic", [2] = "Potion", [3] = "Orb", [4] = "Card", [5] = "Monster" },
        ["ModelKind"] = new() { [0] = "Power", [1] = "Relic" },
        ["MoveRepeat"] = new() { [0] = "CanRepeatForever", [1] = "CanRepeatXTimes", [2] = "CannotRepeat", [3] = "UseOnlyOnce" },
        ["Op"] = new() { [0] = "Channel", [1] = "EvokeFront", [2] = "EvokeAllTwice", [3] = "Slots" },
        ["OrbKind"] = new() { [0] = "Lightning", [1] = "Frost", [2] = "Dark", [3] = "Glass", [4] = "Plasma", [5] = "Unknown", [6] = "Random" },
        ["PlayStage"] = new() { [0] = "Started", [1] = "Finished" },
        ["PowerCopies"] = new() { [0] = "One", [1] = "EachApplication", [2] = "PerApplier" },
        ["PowerUse"] = new() { [0] = "None", [1] = "UsedThisTurn" },
        ["ReaderCapability"] = new() { [0] = "HpLossPipeline", [1] = "AttackHooks", [2] = "ResultLocation", [3] = "DamageCap", [4] = "BeforeDamageReceived", [5] = "BlockHooks", [6] = "HpChanged", [7] = "CardEnteredCombat", [8] = "Arrows", [9] = "Orbs", [10] = "PowerAmountGiven", [11] = "CardCosts", [12] = "HandDraw", [13] = "TurnStart", [14] = "MultiplayerScaling", [15] = "DeathHeldBack", [16] = "OtherHooks", [17] = "EffectNotRun", [18] = "Stars", [19] = "CardChanged", [20] = "CardMade", [21] = "AutoPlayFromDrawPile", [22] = "Osty", [23] = "StunOrKill", [24] = "PowerAmountChanged", [25] = "CommandOnAnotherPower", [26] = "CommandOnAnotherCreature", [27] = "UseTarget", [28] = "CommandNotTranslated", [29] = "LoopOverItems", [30] = "Pick", [31] = "OwnData", [32] = "MonsterStateSet", [33] = "OtherModelValueSet", [34] = "OwnMethod", [35] = "ModelCall", [36] = "FightLog", [37] = "CardFacts", [38] = "DamageProps", [39] = "CreatureSide", [40] = "CreatureHp", [41] = "HitResult", [42] = "HookAmount", [43] = "HookPlayer", [44] = "Applier", [45] = "OwnerPowers", [46] = "OwnerEnergy", [47] = "TurnNumber", [48] = "Arithmetic", [49] = "ValueNotFollowed", [50] = "LocalKeptBeforeAStore", [51] = "NotRead" },
        ["Reads"] = new() { [0] = "Type", [1] = "Cost" },
        ["RelicUse"] = new() { [0] = "None", [1] = "Armed", [2] = "UsedThisTurn" },
        ["RestStep"] = new() { [0] = "Rest", [1] = "RegalPillow", [2] = "StoneHumidifier", [3] = "NightTerrors", [4] = "Pantograph", [5] = "BathRobes" },
        ["SimAffliction"] = new() { [0] = "None", [1] = "Bound", [2] = "Entangled", [3] = "Galvanized", [4] = "Hexed", [5] = "Ringing", [6] = "Smog", [7] = "Tainted", [8] = "Other" },
        ["SimBlockBase"] = new() { [0] = "Given", [1] = "AttackDealt", [2] = "OwnBlock", [3] = "TargetBlock" },
        ["SimCardTag"] = new() { [0] = "Strike", [1] = "Defend", [2] = "Minion", [3] = "OstyAttack", [4] = "Shiv", [5] = "Wah", [6] = "Cho", [7] = "Ki", [8] = "Shoot" },
        ["SimCardType"] = new() { [0] = "None", [1] = "Attack", [2] = "Skill", [3] = "Power", [4] = "Status", [5] = "Curse" },
        ["SimCompare"] = new() { [0] = "Equal", [1] = "NotEqual", [2] = "Less", [3] = "LessOrEqual", [4] = "Greater", [5] = "GreaterOrEqual" },
        ["SimCount"] = new() { [0] = "Given", [1] = "CardsTaken", [2] = "HandRoom" },
        ["SimCounted"] = new() { [0] = "HandCards", [1] = "HandMatching", [2] = "PlaysFinishedThisTurn", [3] = "CardPlaysFinished", [4] = "ArrowsAvailable", [5] = "History", [6] = "ExhaustPile", [7] = "TargetPower", [8] = "TargetHp", [9] = "OwnerPower", [10] = "MonsterHp", [11] = "MonsterPower", [12] = "MonsterSideAlive" },
        ["SimProps"] = new() { [0] = "None", [2] = "Unblockable", [4] = "Unpowered", [8] = "Move", [0x10] = "SkipHurtAnim", [0x20] = "FromArrow" },
        ["SimResultLocation"] = new() { [0] = "Default", [1] = "HandTop", [2] = "DrawTop", [3] = "Exhaust", [4] = "Nowhere" },
        ["SimTest"] = new() { [0] = "AttackKilled", [1] = "OstyMissing", [2] = "TargetImpaled", [3] = "Count", [4] = "Not", [5] = "All", [6] = "Any", [7] = "TargetIntendsToAttack", [8] = "ShotHadArrow", [9] = "Known" },
        ["TabKind"] = new() { [0] = "Trigger", [1] = "Block", [2] = "Damage", [3] = "Summon", [4] = "Draw", [5] = "Energy", [6] = "CardsMade" },
        ["Target"] = new() { [0] = "None", [1] = "Single", [2] = "All", [3] = "Random" },
        ["Where"] = new() { [0] = "Target", [1] = "AllEnemies", [2] = "You", [3] = "Creature", [4] = "RandomEnemy" },
    };

    /// <summary>Members of the numbered table the simulator has since taken out (Enum.Member): a 1.x report naming one isn't read.</summary>
    internal static readonly IReadOnlySet<string> NumberedGone = new HashSet<string>(StringComparer.Ordinal);
}
