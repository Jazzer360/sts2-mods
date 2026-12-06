using System.Collections;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Going over a collection changes nothing (decision #632): the own-data scan (HookReader's OwnData) tells an enumerator's own members (MoveNext,
/// Current, Reset, Dispose) by what the type is (it is or implements IEnumerator or IEnumerator&lt;T&gt;: Enumerators.IsOwnMember), not by its name,
/// on both member readers (the loaded game's, RuntimeCode; a branch's assembly file's, BranchCode); and a dictionary's entry's parts are read, not
/// changed.
/// </summary>
public class EnumeratorTests
{
    /// <summary>A body that goes over a set, a dictionary and a LINQ sequence, changing none of them (read by the loaded code's member reader).</summary>
    private static int GoesOver(HashSet<Creature> casters, Dictionary<CardModel, int> levels)
    {
        var total = 0;
        foreach (var caster in casters)
            if (caster.IsAlive) total++;
        foreach (var (card, level) in levels)
            if (card.IsUpgraded) total += level;
        foreach (var upgraded in levels.Keys.Where(card => card.IsUpgraded))
            total += upgraded.CurrentUpgradeLevel;
        return total;
    }

    /// <summary>An enumerator named otherwise, of the test's own.</summary>
    private sealed class Walker : IEnumerator<int>
    {
        private int _at = -1;
        public int Current => _at;
        object IEnumerator.Current => _at;
        public bool MoveNext() => ++_at < 3;
        public void Reset() => _at = -1;
        public void Dispose() { }
        public void Skip() => _at++;
    }

    [Fact]
    public void AnEnumeratorsOwnMembersAreToldByItsType()
    {
        // Any collection's, whatever it's named; a LINQ iterator; the interfaces themselves; a custom one, explicit implementations included.
        Assert.True(Enumerators.IsOwnMember(typeof(HashSet<Creature>.Enumerator), "MoveNext", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(Dictionary<CardModel, int>.Enumerator), "get_Current", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(Dictionary<CardModel, int>.KeyCollection.Enumerator), "Dispose", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(Queue<int>.Enumerator), "MoveNext", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(new[] { 1, 2 }.Select(number => number + 1).GetEnumerator().GetType(), "MoveNext", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(IEnumerator<int>), "get_Current", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(IEnumerator), "MoveNext", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(Walker), "Reset", parameterCount: 0));
        Assert.True(Enumerators.IsOwnMember(typeof(Walker), "System.Collections.IEnumerator.get_Current", parameterCount: 0));
        // Not an enumerator's own: another method of one, a collection's change, a Dispose of something else.
        Assert.False(Enumerators.IsOwnMember(typeof(Walker), "Skip", parameterCount: 0));
        Assert.False(Enumerators.IsOwnMember(typeof(HashSet<Creature>), "Clear", parameterCount: 0));
        Assert.False(Enumerators.IsOwnMember(typeof(MemoryStream), "Dispose", parameterCount: 0));
        Assert.False(Enumerators.IsOwnMember(typeof(List<int>), "Remove", parameterCount: 1));
    }

    [Fact]
    public void BothMemberReadersTellAnEnumeratorsOwnMembers()
    {
        var body = typeof(EnumeratorTests).GetMethod(nameof(GoesOver), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var calls = RuntimeCode.Read(body).Where(instruction => instruction.IsCall && instruction.Member != null).Select(instruction => instruction.Member!).ToList();
        // The set's and the dictionary's (each named Enumerator), and the LINQ sequence's through its interfaces; its IDisposable.Dispose is no enumerator's.
        Assert.Equal(2, calls.Count(call => call is { DeclaringType: "Enumerator", Name: "MoveNext", OfEnumerator: true }));
        Assert.Equal(2, calls.Count(call => call is { DeclaringType: "Enumerator", Name: "get_Current", OfEnumerator: true }));
        Assert.Contains(calls, call => call is { DeclaringType: "IEnumerator", Name: "MoveNext", OfEnumerator: true });
        Assert.Contains(calls, call => call is { DeclaringType: "IEnumerator`1", Name: "get_Current", OfEnumerator: true });
        Assert.DoesNotContain(calls, call => call.OfEnumerator && call.Name is not ("MoveNext" or "get_Current" or "Dispose"));
        Assert.DoesNotContain(calls, call => call is { DeclaringType: "IDisposable", OfEnumerator: true });
        // Dampen's AfterRemoved goes over its Dictionary: read from the branch's assembly file as from the loaded game.
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var dampen = code.Assembly.GetTypes().Single(type => type.Name == "DampenPower");
        var removed = code.Read(ProgramReader.BodyOf(dampen.GetMethod(nameof(PowerModel.AfterRemoved))!)).Where(instruction => instruction.IsCall && instruction.Member != null).Select(instruction => instruction.Member!).ToList();
        Assert.Contains(removed, call => call is { DeclaringType: "Enumerator", Name: "MoveNext", OfEnumerator: true });
        Assert.Contains(removed, call => call is { DeclaringType: "Enumerator", Name: "get_Current", OfEnumerator: true });
        Assert.DoesNotContain(removed, call => call.Name is "Upgrade" or "Deconstruct" && call.OfEnumerator);
    }

    /// <summary>
    /// Dampen's AfterRemoved goes over its own Dictionary (its enumerator's MoveNext and Current, each entry's Deconstruct): the own-data scan passes it, and
    /// the reader stops where it can't follow it, at the loop of Upgrades (it stays unknown where it runs; Dampen stays hand-written).
    /// </summary>
    [Fact]
    public void GoingOverItsOwnDictionaryChangesNothing()
    {
        var reading = HookReader.Read(typeof(MegaCrit.Sts2.Core.Models.Powers.DampenPower), RuntimeCode.Read);
        var removed = reading.Hooks.Single(each => each.Hook == nameof(PowerModel.AfterRemoved));
        Assert.Equal("gap: a loop", removed.Unknown);
    }
}
