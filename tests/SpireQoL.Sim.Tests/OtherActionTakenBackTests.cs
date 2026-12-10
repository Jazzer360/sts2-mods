using SpireQoL.Diagnostics;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A play of yours that waited for your choice while a teammate's play ran (decision #741: the game passes over an action paused for a player's
/// choice, ActionQueueSet.GetReadyAction): what the teammate's play did, read from the board as it began and as yours went on, is taken back out of
/// the state your play left (OtherActionTakenBack), so the play check holds the play alone. Wah Ki attacks, then asks which card of your discard pile
/// to put on top of your draw pile; the teammate's Rain Shot+ runs while you choose.
/// </summary>
public class OtherActionTakenBackTests
{
    private static SimState Copy(SimState state) => SimState.FromJson(state.ToJson());

    /// <summary>You (3 energy, 5 cards in hand) and a teammate (3 energy) against an enemy of 100 HP, a bystander beside it.</summary>
    private static SimState Board()
    {
        var state = new SimState { TurnNumber = 1, Enemies = { Bystander(id: 0), Enemy(id: 1, hp: 100) } };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Energy = 3 });
        return state;
    }

    private static SimPlay WahKi() =>
        new() { Name = "WahKi", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = 9 }, Hits = 1 };

    /// <summary>The teammate's Rain Shot+ during your choice: 13 to the enemy, 2 of their energy, 7 block from what it sets off.</summary>
    private static SimState TeammatePlayed(SimState pause)
    {
        var resume = Copy(pause);
        resume.Enemy(id: 1)!.Hp -= 13;
        resume.Teammates[0].Energy -= 2;
        resume.Teammates[0].Block += 7;
        return resume;
    }

    [Fact]
    public void WhatTheTeammateDidIsTakenBack()
    {
        // The game left the enemy at 78 and the teammate at 1 energy with 7 block; the play alone left 91, 3 and 0, which is what was predicted.
        SimEngine.ApplyPlayTo(Board(), WahKi(), out var predicted, out _);
        var pause = Copy(Assert.Single(predicted));
        var after = TeammatePlayed(pause);
        Assert.Equal(78, after.Enemy(id: 1)!.Hp);
        var taken = OtherActionTakenBack.State(after, pause, resume: after);
        Assert.NotNull(taken);
        Assert.Equal(pause.ToJson(), taken.ToJson());
        Assert.Equal(91, taken.Enemy(id: 1)!.Hp);
        Assert.Equal(3, taken.Teammates[0].Energy);
        Assert.Equal(0, taken.Teammates[0].Block);
    }

    [Fact]
    public void WhatThePlayDidAfterTheChoiceStays()
    {
        // After your choice the play gave you 4 block and a card (the rest of its effects), which the teammate's play didn't touch: kept.
        var pause = Copy(Board());
        var resume = TeammatePlayed(pause);
        var after = Copy(resume);
        after.You.Block = 4;
        after.You.HandCount = 6;
        var taken = OtherActionTakenBack.State(after, pause, resume)!;
        Assert.Equal(4, taken.You.Block);
        Assert.Equal(6, taken.You.HandCount);
        Assert.Equal(100, taken.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ANumberBothChangedIsYourPlaysChange()
    {
        // The teammate's play gave you a card (5 to 6) and yours drew one after the choice (6 to 7): the play alone took you from 5 to 6.
        var pause = Copy(Board());
        var resume = Copy(pause);
        resume.You.HandCount = 6;
        var after = Copy(resume);
        after.You.HandCount = 7;
        Assert.Equal(6, OtherActionTakenBack.State(after, pause, resume)!.You.HandCount);
    }

    [Fact]
    public void AListBothChangedCantBeToldApart()
    {
        // The teammate's play channeled an orb for you and yours channeled another: which is whose isn't in the state, so nothing is taken back.
        var pause = Copy(Board());
        var resume = Copy(pause);
        resume.You.Orbs.Add(new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 });
        var after = Copy(resume);
        after.You.Orbs.Add(new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 });
        Assert.Null(OtherActionTakenBack.State(after, pause, resume));
    }

    [Fact]
    public void NothingChangedMeanwhileLeavesTheStateAsItWas()
    {
        var pause = Copy(Board());
        var after = Copy(pause);
        after.You.Block = 5;
        Assert.Same(after, OtherActionTakenBack.State(after, pause, resume: Copy(pause)));
    }

    [Fact]
    public void ChangedNamesWhoTheOtherActionChanged()
    {
        var pause = Copy(Board());
        var changed = OtherActionTakenBack.Changed(pause, TeammatePlayed(pause));
        Assert.Equal(new[] { 1 }, changed.Enemies);
        Assert.False(changed.You);
        Assert.True(changed.Teammates);
    }

    [Fact]
    public void PowerAmountsAreTakenBackByKey()
    {
        // Impaled on the enemy, 1 before the teammate's Strike spent it; your play gave the enemy 2 Vulnerable after the choice.
        var pause = new Dictionary<string, int> { ["Impaled"] = 1 };
        var resume = new Dictionary<string, int>();
        var after = new Dictionary<string, int> { ["Vulnerable"] = 2 };
        var taken = OtherActionTakenBack.Amounts(after, pause, resume);
        Assert.Equal(1, taken["Impaled"]);
        Assert.Equal(2, taken["Vulnerable"]);
        Assert.Equal(2, taken.Count);
    }

    [Fact]
    public void ValuesBothChangedNeedTheirOwnRule()
    {
        // A card's pile (1: hand, 2: discard, 3: exhaust): moved by the other action only, it's back where it was at the pause; moved by both, nothing
        // is taken back.
        var pause = new Dictionary<int, (int Pile, bool Upgraded)> { [7] = (1, false), [8] = (1, false) };
        var resume = new Dictionary<int, (int Pile, bool Upgraded)> { [7] = (2, false), [8] = (1, false) };
        var after = new Dictionary<int, (int Pile, bool Upgraded)> { [7] = (2, false), [8] = (3, false) };
        var taken = OtherActionTakenBack.Values(after, pause, resume, EqualityComparer<int>.Default)!;
        Assert.Equal((1, false), taken[7]);
        Assert.Equal((3, false), taken[8]);
        var bothMoved = new Dictionary<int, (int Pile, bool Upgraded)> { [7] = (3, false), [8] = (1, false) };
        Assert.Null(OtherActionTakenBack.Values(bothMoved, pause, resume, EqualityComparer<int>.Default));
    }
}
