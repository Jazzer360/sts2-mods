using System.Text.Json;
using System.Text.Json.Nodes;
using SpireQoL.Sim;

namespace SpireQoL.Diagnostics;

/// <summary>
/// A play or potion of yours that waited for your choice while another action ran (decision #741): the game passes over an action paused for a
/// player's choice (ActionQueueSet.GetReadyAction), so a teammate's queued play runs meanwhile, and what it did is in the state yours left. The board
/// as the other action began (the pause) and as yours went on (the resume) say what it did; this takes it back out of the state your play left, so
/// the checks of that state hold your play alone. Pure, so its rule can be tested outside the game.
/// <para>Each value is taken back on its own: one the other action didn't change stays as your play left it; one it changed that the rest of your play
/// didn't is as it was at the pause; one both changed is your play's change on the pause's value, where it's a number (an HP, an amount). Anything
/// else both changed (a list both grew, a card both moved) can't be told apart: null, and the check is skipped as before. The caller holds the other
/// condition: the rest of your play after the choice touched nothing the other action changed (it would have acted on the board the other action
/// left: an enemy's block it broke, a power it applied), see <see cref="Changed"/>.</para>
/// </summary>
public static class OtherActionTakenBack
{
    /// <summary>
    /// <paramref name="after"/> (the state your play left) with what changed between <paramref name="pause"/> and <paramref name="resume"/> taken back,
    /// or null where a value both changed isn't a number. The three are read alike (SimAdapter.Build, the same creatures under the same ids: the
    /// caller checks it), and compared by their JSON (SimState.ToJson), which holds every value the checks read.
    /// </summary>
    public static SimState? State(SimState after, SimState pause, SimState resume)
    {
        var pauseJson = JsonNode.Parse(pause.ToJson());
        var resumeJson = JsonNode.Parse(resume.ToJson());
        if (JsonNode.DeepEquals(pauseJson, resumeJson)) return after;
        var ok = true;
        var taken = Node(JsonNode.Parse(after.ToJson()), pauseJson, resumeJson, ref ok);
        return ok && taken != null ? SimState.FromJson(taken.ToJsonString()) : null;
    }

    /// <summary>
    /// One value of the state your play left, taken back (see the class summary): the same rule all the way down, an object by its members, a list
    /// of the same length by its items.
    /// </summary>
    private static JsonNode? Node(JsonNode? after, JsonNode? pause, JsonNode? resume, ref bool ok)
    {
        if (JsonNode.DeepEquals(pause, resume)) return after?.DeepClone();
        if (JsonNode.DeepEquals(after, resume)) return pause?.DeepClone();
        switch (after, pause, resume)
        {
            case (JsonObject afterObject, JsonObject pauseObject, JsonObject resumeObject):
            {
                var taken = new JsonObject();
                var names = afterObject.Select(member => member.Key).Concat(pauseObject.Select(member => member.Key))
                    .Concat(resumeObject.Select(member => member.Key)).Distinct().ToList();
                foreach (var name in names)
                {
                    var value = Node(afterObject[name], pauseObject[name], resumeObject[name], ref ok);
                    if (!ok) return null;
                    if (value != null || afterObject.ContainsKey(name)) taken[name] = value;
                }
                return taken;
            }
            case (JsonArray afterArray, JsonArray pauseArray, JsonArray resumeArray) when afterArray.Count == pauseArray.Count && pauseArray.Count == resumeArray.Count:
            {
                var taken = new JsonArray();
                for (var i = 0; i < afterArray.Count; i++)
                {
                    var value = Node(afterArray[i], pauseArray[i], resumeArray[i], ref ok);
                    if (!ok) return null;
                    taken.Add(value);
                }
                return taken;
            }
            case (JsonValue afterValue, JsonValue pauseValue, JsonValue resumeValue)
                when Whole(afterValue, out var afterNumber) && Whole(pauseValue, out var pauseNumber) && Whole(resumeValue, out var resumeNumber):
                return JsonValue.Create(afterNumber + pauseNumber - resumeNumber);
            default:
                ok = false;
                return null;
        }
    }

    private static bool Whole(JsonValue value, out long number)
    {
        number = 0;
        return value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out number);
    }

    /// <summary>
    /// Amounts by key (every power on every creature: ProcAudit's power snapshot) with what changed between <paramref name="pause"/> and
    /// <paramref name="resume"/> taken back: a missing key is 0, each amount your play's change on the pause's. A key left at 0 that the state your
    /// play left didn't have is left out.
    /// </summary>
    public static Dictionary<TKey, int> Amounts<TKey>(IReadOnlyDictionary<TKey, int> after, IReadOnlyDictionary<TKey, int> pause,
        IReadOnlyDictionary<TKey, int> resume) where TKey : notnull
    {
        var taken = new Dictionary<TKey, int>(after.Count);
        foreach (var key in after.Keys.Concat(pause.Keys).Concat(resume.Keys).Distinct())
        {
            var amount = after.GetValueOrDefault(key) + pause.GetValueOrDefault(key) - resume.GetValueOrDefault(key);
            if (amount != 0 || after.ContainsKey(key)) taken[key] = amount;
        }
        return taken;
    }

    /// <summary>
    /// Values by key (each card of yours, each relic: PlaySnapshot) with what changed between <paramref name="pause"/> and <paramref name="resume"/>
    /// taken back, a missing key a value of its own (a card that left your piles): one changed by both is <paramref name="both"/>'s where it gives one,
    /// else the whole is null.
    /// </summary>
    public static Dictionary<TKey, TValue>? Values<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> after, IReadOnlyDictionary<TKey, TValue> pause,
        IReadOnlyDictionary<TKey, TValue> resume, IEqualityComparer<TKey> keys, Func<TValue, TValue, TValue, TValue?>? both = null)
        where TKey : notnull where TValue : struct
    {
        var taken = new Dictionary<TKey, TValue>(keys);
        foreach (var key in after.Keys.Concat(pause.Keys).Concat(resume.Keys).Distinct(keys))
        {
            TValue? afterValue = after.TryGetValue(key, out var afterFound) ? afterFound : null,
                pauseValue = pause.TryGetValue(key, out var pauseFound) ? pauseFound : null,
                resumeValue = resume.TryGetValue(key, out var resumeFound) ? resumeFound : null;
            TValue? value;
            if (Nullable.Equals(pauseValue, resumeValue)) value = afterValue;
            else if (Nullable.Equals(afterValue, resumeValue)) value = pauseValue;
            else if (both != null && afterValue is { } bothAfter && pauseValue is { } bothPause && resumeValue is { } bothResume
                     && both(bothAfter, bothPause, bothResume) is { } combined) value = combined;
            else return null;
            if (value is { } kept) taken[key] = kept;
        }
        return taken;
    }

    /// <summary>
    /// Who the other action changed between <paramref name="pause"/> and <paramref name="resume"/>: the enemies by id, you (your Osty with you),
    /// any teammate. An enemy in only one of them counts as changed.
    /// </summary>
    public static (IReadOnlySet<int> Enemies, bool You, bool Teammates) Changed(SimState pause, SimState resume)
    {
        static string Json<T>(T value) => JsonSerializer.Serialize(value, SimJson.Options);
        var enemies = new HashSet<int>();
        foreach (var enemy in pause.Enemies)
            if (resume.Enemy(enemy.Id) is not { } later || Json(enemy) != Json(later)) enemies.Add(enemy.Id);
        foreach (var enemy in resume.Enemies)
            if (pause.Enemy(enemy.Id) == null) enemies.Add(enemy.Id);
        return (enemies, Json(pause.You) != Json(resume.You), Json(pause.Teammates) != Json(resume.Teammates));
    }
}
