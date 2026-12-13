using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The change Hook.AfterCurrentHpChanged's listeners are told of an HP set is the new HP less the old (CreatureCmd.SetCurrentHp: amount - num, decision
/// #424): negative where it goes down, positive where it goes up, on each path that sets an HP: a read model's step (SetHpStep: SetCurrentHp alone, and
/// SetMaxAndCurrentHp) and a monster's move (MoveSetHpAction). CreatureCmd.SetMaxAndCurrentHp sets the max first (SetMaxHp: Creature.SetMaxHpInternal
/// lowers the HP to it with nothing told), so a lower HP set that way is told nothing, a higher one its rise. The listener (ReadModelsFile.HearsHpChanges)
/// gives its owner 100 Strength plus the change.
/// </summary>
public class HpChangeSignTests
{
    private static readonly PowerId HearsHpChanges = new(ReadModelsFile.HearsHpChanges.Name);

    private static SimState Fight(SimEnemy enemy)
    {
        var state = new SimState { TurnNumber = 1, Enemies = { enemy } };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(HearsHpChanges, 1);
        return state;
    }

    private static SimCardPlay Played() => new(new SimCard("Played", SimCardType.Skill), Owner: Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    /// <summary>A power on the enemy (at <paramref name="from"/> of 70) whose AfterCardPlayed sets its HP to <paramref name="hp"/>: the state after.</summary>
    private static SimState AfterAStepSets(int from, int hp, bool currentOnly)
    {
        var model = new ReadModel(new ModelSpec("TestSetsHpPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new SetHpStep(new HookConstant(hp)) { CurrentOnly = currentOnly } }),
        }));
        var state = Fight(new SimEnemy { Id = 0, Name = "Set0", Hp = from, MaxHp = 70 });
        var after = Assert.Single(model.AfterCardPlayed(state, owner: 0, Played()));
        Assert.Null(after.Unmodelled);
        Assert.Equal(hp, after.Enemy(id: 0)!.Hp);
        return after;
    }

    [Theory]
    [InlineData(60, 25, 65)]
    [InlineData(20, 45, 125)]
    public void AStepsCurrentHpSetIsToldAsTheNewHpLessTheOld(int from, int hp, int strength) =>
        Assert.Equal(strength, AfterAStepSets(from, hp, currentOnly: true).You.Powers[PowerId.Strength]);

    [Fact]
    public void AStepsMaxAndCurrentHpSetIsToldOnlyItsRise()
    {
        // Lower, to 25 from 60: the max set first takes the HP down unheard, so nothing is told; its max is 25.
        var lower = AfterAStepSets(from: 60, hp: 25, currentOnly: false);
        Assert.False(lower.You.Powers.Has(PowerId.Strength));
        Assert.Equal(25, lower.Enemy(id: 0)!.MaxHp);
        // Higher, to 45 from 20: the max (45) leaves the HP at 20, then it rises by 25.
        var higher = AfterAStepSets(from: 20, hp: 45, currentOnly: false);
        Assert.Equal(125, higher.You.Powers[PowerId.Strength]);
        Assert.Equal(45, higher.Enemy(id: 0)!.MaxHp);
    }

    [Fact]
    public void AnExecuteIsToldAsTheWholeHpItTakes()
    {
        // Judgement's CreatureCmd.SetCurrentHp(target, 0): the change told is 0 less its HP, -20 here (100 - 20 Strength), before its death; above the
        // threshold nothing is set and nothing told. A bystander keeps the fight going: with the last enemy dead, the fight is ending and the listener's PowerCmd.Apply does nothing.
        static SimState Run(int hp) => Assert.Single(ScriptBuilder.After(ScriptBuilder.WithBystander(Fight(new SimEnemy { Id = 0, Name = "Executed0", Hp = hp, MaxHp = 70 })),
            ScriptBuilder.Play(ScriptBuilder.Card("Judgement", SimCardType.Skill), target: 0, plays: 1, new ExecuteAction(Threshold: 30))));
        var executed = Run(hp: 20);
        Assert.False(executed.Enemy(id: 0)!.Alive);
        Assert.Equal(80, executed.You.Powers[PowerId.Strength]);
        var spared = Run(hp: 40);
        Assert.True(spared.Enemy(id: 0)!.Alive);
        Assert.False(spared.You.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AMovesHpSetIsToldOnlyItsRise()
    {
        static SimState Run(int from, int hp) => Assert.Single(SimEngine.Run(Fight(new SimEnemy
        {
            Id = 0, Name = "Mover0", Hp = from, MaxHp = 70, Move = new SimAction[] { new MoveSetHpAction(Amount: hp, To: new[] { 0 }, Current: true) },
        })).Branches);
        var higher = Run(from: 20, hp: 45);
        Assert.Equal(45, higher.Enemy(id: 0)!.Hp);
        Assert.Equal(125, higher.You.Powers[PowerId.Strength]);
        var lower = Run(from: 60, hp: 25);
        Assert.Equal(25, lower.Enemy(id: 0)!.Hp);
        Assert.False(lower.You.Powers.Has(PowerId.Strength));
    }
}
