using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A monster's own hooks read from its code, run as a listener right after its creature's powers (decision #427: CombatState.IterateHookListeners lists a
/// creature's powers, then its monster). Queen.AfterDeath: when the creature dying is a Torch Head Amalgam and she lives, HasAmalgamDied = true (her
/// conditional branches ask it), and if her next move is the one her BurnBrightForMeState holds, SetMoveImmediate(EnragedState) unforced: only when that
/// move can transition away (MoveState.CanTransitionAway). The enemy turn then runs Enrage (2 Strength on herself) in place of Burn Bright for Me.
/// </summary>
public class MonsterListenerTests
{
    private const string HasAmalgamDied = "Monster.Queen.HasAmalgamDied";

    private static SimPlay Strike(int target, int damage)
    {
        var play = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[target] = damage;
        return play;
    }

    /// <summary>Queen (id 0) about to make <paramref name="next"/>, and her Amalgam (id 1) at <paramref name="amalgamHp"/>.</summary>
    private static SimState Fight(string next = "BURN_BRIGHT_FOR_ME_MOVE", bool? canTransitionAway = true, int amalgamHp = 3)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        var enrage = new SimMove(Array.Empty<int>(), new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 0 }, Debuff: false) }) { Id = "ENRAGE_MOVE", CanTransitionAway = true };
        var burnBright = new SimMove(Array.Empty<int>(), Actions: null) { Id = "BURN_BRIGHT_FOR_ME_MOVE", CanTransitionAway = true, IdOnly = true };
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "Queen", Monster = "Queen", Hp = 400, MaxHp = 400, NextMoveId = next, CanTransitionAway = canTransitionAway,
            Move = new SimAction[] { new MoveBlockAction(Amount: 20, To: new[] { 0 }) },
            Fields = NamedCounts.Empty.With(HasAmalgamDied, 0),
            SetMoves = new Dictionary<string, SimMove?> { ["EnragedState"] = enrage, ["BurnBrightForMeState"] = burnBright },
        });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "Torch Head Amalgam", Monster = "TorchHeadAmalgam", Hp = amalgamHp, MaxHp = 199 });
        return state;
    }

    [Fact]
    public void TheAmalgamsDeathBeforeBurnBrightForMeEnragesTheQueen()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(), Strike(target: 1, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        var queen = branch.Enemy(id: 0)!;
        Assert.Equal(1, queen.Fields[HasAmalgamDied]);
        Assert.Equal("ENRAGE_MOVE", queen.NextMoveId);
        // The enemy turn ran Enrage: 2 Strength on herself, no Burn Bright block.
        Assert.Equal(2, queen.Powers[PowerId.Strength]);
    }

    [Fact]
    public void WithTheAmalgamAliveSheMakesBurnBrightForMe()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(amalgamHp: 30), Strike(target: 1, damage: 6)).Branches);
        var queen = branch.Enemy(id: 0)!;
        Assert.Equal(0, queen.Fields[HasAmalgamDied]);
        Assert.Equal("BURN_BRIGHT_FOR_ME_MOVE", queen.NextMoveId);
        Assert.False(queen.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AnotherNextMoveIsKeptThoughSheNotesTheDeath()
    {
        // Her next move isn't Burn Bright for Me (Off With Your Head after Puppet Strings' branch): only HasAmalgamDied is set.
        var branch = Assert.Single(SimEngine.Run(Fight(next: "OFF_WITH_YOUR_HEAD_MOVE"), Strike(target: 1, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        var queen = branch.Enemy(id: 0)!;
        Assert.Equal(1, queen.Fields[HasAmalgamDied]);
        Assert.Equal("OFF_WITH_YOUR_HEAD_MOVE", queen.NextMoveId);
        Assert.False(queen.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AMoveThatCantTransitionAwayIsKept()
    {
        // SetMoveImmediate without forceTransition changes nothing while the next move must be made once first (MoveState.CanTransitionAway false).
        var kept = Assert.Single(SimEngine.Run(Fight(canTransitionAway: false), Strike(target: 1, damage: 6)).Branches);
        Assert.Null(kept.Unmodelled);
        Assert.Equal("BURN_BRIGHT_FOR_ME_MOVE", kept.Enemy(id: 0)!.NextMoveId);
        // Not known (a state written without it): the switch is unknown, never a guess.
        var unknown = Assert.Single(SimEngine.Run(Fight(canTransitionAway: null), Strike(target: 1, damage: 6)).Branches);
        Assert.NotNull(unknown.Unmodelled);
    }

    [Fact]
    public void ANextMoveNotKnownMakesTheSwitchUnknown()
    {
        // Her next move's id not read (a stun's, a hidden intent): whether it's Burn Bright for Me isn't known.
        var state = Fight();
        state.Enemies[0].NextMoveId = null;
        Assert.NotNull(Assert.Single(SimEngine.Run(state, Strike(target: 1, damage: 6)).Branches).Unmodelled);
    }

    [Fact]
    public void TheQueenListensRightAfterHerPowers()
    {
        var state = Fight();
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1);
        var order = SimEngine.ListenerOrder(state).Where(listener => listener.Owner == 0).ToList();
        Assert.Equal(new[] { (ListenerKind.Power, PowerId.Strength.Name), (ListenerKind.Monster, "Queen") }, order.Select(listener => (listener.Kind, listener.Name)));
        // A monster no read hook runs for listens to nothing: its fight's listeners are as before.
        Assert.DoesNotContain(SimEngine.ListenerOrder(state), listener => listener.Name == "TorchHeadAmalgam");
    }
}
