using System.Reflection;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// An orb's damage on an enemy (Lightning's passive, Dark's evoke...: CreatureCmd.Damage with ValueProp.Unpowered, its dealer the orb's player, no card)
/// isn't put through the game's additive and multiplicative damage terms in the simulator (SimEngine's orb damage), only the caps (decision #649). The
/// game's Hook.ModifyDamage asks every listener's ModifyDamageAdditive, ModifyDamageMultiplicative and ModifyDamageMultiplicativeLate with the damage's
/// props, and each one in the game today answers nothing for that damage. This reads every class overriding one, on both branches, from its code
/// (HookReader: the term it returns on each way through it) and fails one that could answer something for an unpowered hit of a player's on an enemy,
/// naming it, so a new modifier is modelled for orbs before it ships.
/// </summary>
public class OrbDamageModifierTests
{
    private static readonly (string Method, HookName Hook, decimal Nothing)[] Terms =
    {
        ("ModifyDamageAdditive", HookName.ModifyDamageAdditive, 0m),
        ("ModifyDamageMultiplicative", HookName.ModifyDamageMultiplicative, 1m),
        ("ModifyDamageMultiplicativeLate", HookName.ModifyDamageMultiplicativeLate, 1m),
    };

    /// <summary>
    /// Terms the hook reader can't read even in their first way, reviewed from the decompile: each answers nothing for an unpowered damage before what
    /// isn't read. Each must still be a gap with nothing read to it (a stale entry fails), so it's read from its code once the reader can. None today:
    /// Miniature Cannon's, One for All's and Undying Sigil's are read to their gaps (decision #650).
    /// </summary>
    private static readonly Dictionary<string, string> Reviewed = new();

    [Fact]
    public void NoDamageTermChangesAnOrbsHitOnAnEnemy()
    {
        var changes = new List<string>();
        var gapsSeen = new HashSet<string>();
        var read = 0;
        foreach (var (branch, path) in new[] { ("beta", BranchCode.BetaPath), ("main", BranchCode.MainPath) })
        {
            var code = BranchCode.Of(path);
            var board = code.Board();
            // The game's mock models (its own tests') never come into a run.
            var models = code.Assembly.GetTypes().Where(type => !type.IsAbstract && type.Namespace?.EndsWith(".Mocks", StringComparison.Ordinal) != true);
            foreach (var type in models.OrderBy(type => type.Name, StringComparer.Ordinal))
            foreach (var (method, hook, nothing) in Terms)
            {
                if (type.GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) == null) continue;
                read++;
                var name = type.Name + "." + method;
                ModelReading reading;
                try { reading = code.HookReading(type); }
                catch (Exception exception) { changes.Add($"{branch} {name}: not read ({exception.GetType().Name})"); continue; }
                // A term the reader stops in after its first way (decision #650: Miniature Cannon, One for All, Undying Sigil) is read to its gap, unknown past
                // it: a way that reaches the gap may answer anything, so it fails where the hit may take it.
                if ((reading.Spec.Hooks.FirstOrDefault(each => each.Hook == hook)?.Returns
                        ?? reading.Hooks.FirstOrDefault(each => each.Hook == method)?.ReadToTheGap) is not { } returns)
                {
                    if (Reviewed.ContainsKey(name)) gapsSeen.Add(name);
                    else changes.Add($"{branch} {name}: not read ({string.Join("; ", reading.Gaps)})");
                    continue;
                }
                // Where its owner can be: a power on the kinds of creature the code gives it (OwnerBoard), anything else (a relic, a card) a player.
                var kinds = board.Powers.TryGetValue(type.Name, out var onBoard) ? onBoard : IsPower(type) ? OwnerKinds.Any : OwnerKinds.Player;
                var hit = new OrbHit(OwnerOnAnEnemy: (kinds & OwnerKinds.Enemy) != 0, OwnerOnAPlayer: (kinds & OwnerKinds.Player) != 0);
                if (Answers(returns, nothing, hit) is { } why) changes.Add($"{branch} {name}: {why}");
            }
        }
        Assert.True(read > 60, $"only {read} damage terms read");
        Assert.True(changes.Count == 0, "damage terms that could change an orb's hit on an enemy (model them for orbs: SimEngine's orb damage): " + string.Join(", ", changes));
        Assert.True(gapsSeen.SetEquals(Reviewed.Keys), "reviewed terms read now, or gone (take them out): " + string.Join(", ", Reviewed.Keys.Except(gapsSeen)));
    }

    /// <summary>
    /// A term the reader stops in after its first way is read to its gap (decision #650): the ways before it as the code returns them (each of these
    /// three answers nothing there), then unknown. The hook stays a gap for its class, so the class isn't modelled from its code: its term is still the
    /// game's own, captured (no prediction changes).
    /// </summary>
    [Theory]
    [InlineData("beta", "MiniatureCannon", "ModifyDamageAdditive", 2, 0)]
    [InlineData("beta", "OneForAllPower", "ModifyDamageAdditive", 3, 0)]
    [InlineData("beta", "UndyingSigil", "ModifyDamageMultiplicative", 4, 1)]
    [InlineData("main", "MiniatureCannon", "ModifyDamageAdditive", 2, 0)]
    [InlineData("main", "OneForAllPower", "ModifyDamageAdditive", 3, 0)]
    [InlineData("main", "UndyingSigil", "ModifyDamageMultiplicative", 4, 1)]
    public void ATermTheReaderStopsInIsReadToItsGap(string branch, string model, string term, int waysBefore, int nothing)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var reading = code.HookReading(code.Assembly.GetTypes().Single(type => type.Name == model));
        var hook = reading.Hooks.Single(each => each.Hook == term);
        Assert.False(hook.Read);
        Assert.False(reading.Whole);
        var ways = Assert.IsType<HookWays>(hook.ReadToTheGap).Ways;
        Assert.Equal(waysBefore + 1, ways.Count);
        Assert.All(ways.Take(waysBefore), way => Assert.Equal(new HookConstant(nothing), way.Value));
        Assert.Equal(new HookConstant(1m), ways[^1].When);
        Assert.IsType<HookUnknown>(ways[^1].Value);
        Assert.DoesNotContain(code.Specs(), spec => spec.Name == model);
    }

    private static bool IsPower(Type type)
    {
        for (var at = type; at != null; at = at.BaseType) if (at.Name == "PowerModel") return true;
        return false;
    }

    /// <summary>What's known of the hit: an unpowered damage of a player's on an enemy, no card; where the model's owner can be.</summary>
    private sealed record OrbHit(bool OwnerOnAnEnemy, bool OwnerOnAPlayer);

    /// <summary>Why the term could answer something other than <paramref name="nothing"/> for the hit; null when it can't.</summary>
    private static string? Answers(HookValue returns, decimal nothing, OrbHit hit)
    {
        var ways = returns is HookWays { Ways: var each } ? each : new[] { new HookWay(new HookConstant(1), returns) };
        foreach (var way in ways)
        {
            var holds = Truth(way.When, hit);
            if (holds == false) continue;
            if (way.Value is not HookConstant { Value: var value } || value != nothing) return $"returns {way.Value} where {way.When} {(holds == true ? "holds" : "may hold")}";
            if (holds == true) return null;
        }
        return null;
    }

    /// <summary>Whether a test holds for the hit: true, false, or null where it can't be told.</summary>
    private static bool? Truth(HookValue test, OrbHit hit) => test switch
    {
        HookConstant { Value: var value } => value != 0,
        HookTest { Test: var inner } => Truth(inner, hit),
        HookNot { Inner: var inner } => !Truth(inner, hit),
        HookMath { Operation: HookOperation.And, Left: var left, Right: var right } => And(Truth(left, hit), Truth(right, hit)),
        HookMath { Operation: HookOperation.Or, Left: var left, Right: var right } => Or(Truth(left, hit), Truth(right, hit)),
        HookFactValue { Fact: var fact } => fact switch
        {
            // ValueProp.Unpowered, no Move flag, no card source: none of these.
            HookFact.PoweredAttack or HookFact.CardOrMonsterMove or HookFact.FromCard or HookFact.CardIsOwners => false,
            HookFact.SourceIsThisCard or HookFact.SourceCardIs or HookFact.SourceCardTag or HookFact.SourceInPlay or HookFact.FromPlay => false,
            // Its dealer is the orb's player, never a pet.
            HookFact.DealerIsOwnersPet => false,
            HookFact.DealerIsOwner => hit.OwnerOnAPlayer ? null : false,
            // Its target is an enemy.
            HookFact.TargetIsOwner => hit.OwnerOnAnEnemy ? null : false,
            _ => null,
        },
        _ => null,
    };

    private static bool? And(bool? left, bool? right) => left == false || right == false ? false : left == true && right == true ? true : null;

    private static bool? Or(bool? left, bool? right) => left == true || right == true ? true : left == false && right == false ? false : null;
}
