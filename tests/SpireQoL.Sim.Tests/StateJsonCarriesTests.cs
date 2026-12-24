using System.Reflection;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a state's JSON leaves out (SimState.ToJson, SimJson.Options) is reviewed, never lost silently: the play check's state with another action's
/// changes taken back is rebuilt from it (decision #741: OtherActionTakenBack.State, whose result the play's end-of-turn run starts from), and so is
/// every replay case and report. A field the JSON doesn't carry is listed here with why a state built by SimAdapter never needs it: the run's own
/// working state (set and read while SimEngine steps a run, its default in a state the adapter builds), or bookkeeping rebuilt on demand. A new one
/// fails until it's carried or listed with its reason.
/// </summary>
public class StateJsonCarriesTests
{
    /// <summary>Set and read only while SimEngine steps a run (every writer is the engine's or a model's it runs); a built state holds the default.</summary>
    private static readonly string[] RunWorkingState =
    [
        "SimState.TheirTurnEndKeptApart", "SimState.DrawRecord", "SimState.DeathsAwaitingTheirDamage", "SimState.DamagesRunning", "SimState.EnemyTurnNext",
        "SimState.MoveStoppedAt", "SimState.EnemiesActing", "SimState.PoisonedAtTheirTurnStart", "SimState.IndirectNow", "SimState.EtherealNow",
        "SimState.PowerCardSource", "SimState.AttackSerial", "SimState.CurrentAttack", "SimState.CurrentHit", "SimState.AttackResults", "SimState.EnemyTurnNow",
        "SimState.SideEnding", "SimState.SideStarting", "SimState.PowersAsTurnStarted", "SimState.EndOfTurnNow", "SimState.FirstHits", "SimState.Pending",
        "SimState.AttackDealt", "SimState.CardPlaysStarted",
        "SimState.ArrowAwayAt", "SimState.EventCard", "SimState.EventPool", "SimState.DrawnCard", "SimState.DrawnCardId", "SimState.DrawnCardLeftHand",
        "SimState.EnergyLossWatch", "SimState.OrbTargets", "SimState.PlayEvents", "SimState.Bound", "SimState.EnemyHpLessUnfollowed", "SimState.HpRangeAskedAround",
        "SimEnemy.KilledInDamage", "SimEnemy.DeathBeingTold", "SimEnemy.ClassCandidates", "SimEnemy.PresentChance", "SimEnemy.TurnEndBlock", "SimEnemy.TurnEndBlockBroken",
        "SimEnemy.ProjectedMove", "SimEnemy.MoveUnknown", "SimEnemy.MoveNotForecast", "SimEnemy.LandedOnYou", "SimEnemy.LandedUnknown", "SimEnemy.OffItsForecast",
        "SimEnemy.HpLossNotFollowed", "SimPlayer.TakenFromDraw", "SimPlayer.OrbsOrArrowsApart",
    ];

    /// <summary>How a run is asked for, set by SimEngine as it begins one (Run, the search, the projection), never by the adapter.</summary>
    private static readonly string[] SetAsARunBegins =
    [
        "SimState.HandLeftOut", "SimState.Forecasting", "SimState.FollowsEnemyHp", "SimState.DiesForCertain", "SimState.KeepsAutoPlaysApart", "SimState.ListenersOfSkipsUnknown", "SimState.EnemyIdsFrom",
    ];

    /// <summary>Copy-on-write sharing, caches and the work count: rebuilt on demand, nothing a rule reads.</summary>
    private static readonly string[] Bookkeeping =
    [
        "SimState._teammatesShared", "SimState._play", "SimState._playShared", "SimState._board", "SimState._boardShared", "SimState.ListenerCache",
        "SimState.ListenersCheckedAt", "SimState.Work", "SimState._spent", "SimState._spentInto",
        "SimPlayer.ListenerStamp", "SimPlayer._orbsShared", "SimPlayer._frozenKey",
        "SimEnemy._alsoHeldBy", "SimEnemy._retired", "SimEnemy.ListenerStamp", "SimEnemy._keptKey",
    ];

    [Fact]
    public void EveryFieldTheJsonLeavesOutIsReviewed()
    {
        var reviewed = RunWorkingState.Concat(SetAsARunBegins).Concat(Bookkeeping).ToHashSet();
        var leftOut = new[] { typeof(SimState), typeof(SimPlayer), typeof(SimEnemy) }.SelectMany(LeftOut).ToHashSet();
        var unreviewed = leftOut.Except(reviewed).Order().ToList();
        Assert.True(unreviewed.Count == 0, "SimState.ToJson leaves these out, so a state rebuilt from its JSON (decision #741, the replay cases) loses them: "
            + "carry them, or list them in StateJsonCarriesTests with why a built state never needs them: " + string.Join(", ", unreviewed));
        var stale = reviewed.Except(leftOut).Order().ToList();
        Assert.True(stale.Count == 0, "listed as left out but carried or gone: " + string.Join(", ", stale));
    }

    /// <summary>
    /// The instance fields of <paramref name="type"/> its JSON doesn't carry, each by its member's name (a property's backing field by the property's;
    /// a private field behind a property of the same name by the property's).
    /// </summary>
    private static IEnumerable<string> LeftOut(Type type)
    {
        var carried = SimJson.Options.GetTypeInfo(type).Properties.Select(property => (property.AttributeProvider as MemberInfo)?.Name).OfType<string>().ToHashSet();
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var field in type.GetFields(instance))
        {
            var name = field.Name;
            if (name.StartsWith('<') && name.Contains(">k__BackingField", StringComparison.Ordinal)) name = name[1..name.IndexOf('>')];
            else if (name.Length > 1 && name[0] == '_' && type.GetProperty(char.ToUpperInvariant(name[1]) + name[2..], instance) is { } property) name = property.Name;
            if (!carried.Contains(name)) yield return $"{type.Name}.{name}";
        }
    }
}
