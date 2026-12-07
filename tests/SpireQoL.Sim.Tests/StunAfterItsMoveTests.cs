using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A stun an enemy gains in the enemy turn after its move started (decisions #647, #651), judged by the outcome stun tab (OutcomeRules.Stuns,
/// SimOutcome.StunnedInAll). ShriekPower.AfterDamageReceived stuns its owner on any damage through its block that leaves it at or below its amount
/// (CreatureCmd.Stun, then PowerCmd.Remove of itself), your Thorns' too: hit back during its Crash, the Terror Eel's move this turn isn't skipped, but
/// its STUNNED move can't transition away before it's made (MonsterMoveStateMachine.FindNextMoveState, MoveState.MustPerformOnceBeforeTransitioning),
/// so the stun takes its next turn. That's a turn it loses, as Imbalanced's is (Bowlbug Rock's Headbutt stuns itself after its attack: decision #271),
/// so the tab stays plain. What it must not claim is a stun that takes no turn: one gained after its move by an enemy that dies later in the same
/// enemy turn (decision #652).
/// </summary>
public class StunAfterItsMoveTests
{
    private const int Eel = 1;

    /// <summary>
    /// TerrorEel on the Tough Enemies ascension: Shriek 75 (its ShriekAmount), its Crash of 18 on screen, at <paramref name="hp"/> of 150; you with
    /// <paramref name="thorns"/> Thorns, 34 HP.
    /// </summary>
    private static SimState Board(int hp, int thorns, int shriek = 75, params int[] hits)
    {
        var eel = new SimEnemy { Id = Eel, Name = "TerrorEel", Hp = hp, MaxHp = 150, Hits = hits.Length > 0 ? hits.ToList() : new List<int> { 18 }, IntendsToAttack = true };
        eel.Powers = eel.Powers.With(PowerId.Shriek, amount: shriek);
        var state = new SimState { TurnNumber = 3, Enemies = { eel } };
        state.You.Hp = 34;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 3;
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: thorns);
        return state;
    }

    private static SimPlay Strike(int damage)
    {
        var play = new SimPlay { Name = "Strike", IsAttack = true, TargetId = Eel, Hits = 1, HitTarget = SimPlay.Target.Single,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Eel, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[Eel] = damage;
        return play;
    }

    private static CardTabs Tabs(SimState board, SimOutcome played)
    {
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        var sources = board.Enemy(Eel)!.Powers.Items.Select(power => new TabSource(power.Name.Name, power.Name.Name, Eel, OutcomePass: 0)).ToList();
        tabs.Add(sources, board, SimEngine.Run(board), new[] { played });
        return tabs;
    }

    [Fact]
    public void ThornsTakingItPastShriekAsItAttacksStunItForItsNextTurn()
    {
        // Ending the turn now: 80, then your 3 Thorns during its Crash, 77: above 75. Strike's 3 takes it to 77 (above 75 still, so the play stuns
        // nothing), and the Thorns to 74 during its Crash: stunned after its move, which lands (your 18 HP), its stun waiting for its next turn.
        var board = Board(hp: 80, thorns: 3);
        var played = SimEngine.Run(board, Strike(damage: 3));
        Assert.False(SimEngine.Run(board).StunnedInAll(Eel));
        Assert.True(played.StunnedInAll(Eel));
        Assert.All(played.Branches, branch =>
        {
            Assert.Equal(74, branch.Enemy(Eel)!.Hp);
            Assert.Equal(16, branch.You.Hp);
            Assert.True(branch.Enemy(Eel) is { Stunned: true, StunMade: false, Alive: true });
        });
        Assert.False(played.NextAttacksInSome(Eel)); // its next move is the stun's
        // The tab: plain, the turn the stun takes is its next; set off after the play, so the play check isn't held to its flash.
        var tabs = Tabs(board, played);
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
        Assert.Equal(new[] { false }, tabs.FiresBy[PowerId.Shriek.Name].Every);
        Assert.Equal(new[] { true }, tabs.AfterThePlay[PowerId.Shriek.Name]);
    }

    [Fact]
    public void AStunGainedAfterItsMoveByAnEnemyThatDiesInTheSameTurnTakesNoTurn()
    {
        // Not a board today's game makes (the eel's Shriek is 70 or 75 of 140 or 150 HP): Shriek 10, the eel at 23 with two hits of 4, your 6 Thorns.
        // Ending the turn now: 17, then 11: above 10. Strike's 11 takes it to 12; its first hit's Thorns to 6, stunned; its second's to 0, dead. The
        // stun takes no turn of its: no stun tab, where it showed one.
        var board = Board(hp: 23, thorns: 6, shriek: 10, hits: new[] { 4, 4 });
        var played = SimEngine.Run(board, Strike(damage: 11));
        Assert.All(played.Branches, branch => Assert.True(branch.Enemy(Eel) is { StunnedThisTurn: true, Alive: false, DiedBeforeActing: false }));
        Assert.False(played.StunnedInAll(Eel));
        Assert.False(Tabs(board, played).Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
        // With 3 Thorns it lives (12, 9, 6): stunned for its next turn, the tab plain.
        board.You.Powers = board.You.Powers.With(PowerId.Thorns, amount: 3);
        played = SimEngine.Run(board, Strike(damage: 11));
        Assert.True(played.StunnedInAll(Eel));
        Assert.True(Tabs(board, played).Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
    }

    [Fact]
    public void AStunThePlayGivesIsMadeInTheEnemyTurn()
    {
        // Strike's 6 from 80 to 74 stuns it in the play: its Crash is skipped (no HP of yours lost, no Thorns), the stun made in the enemy turn.
        var board = Board(hp: 80, thorns: 3);
        var played = SimEngine.Run(board, Strike(damage: 6));
        Assert.All(played.Branches, branch =>
        {
            Assert.Equal(34, branch.You.Hp);
            Assert.True(branch.Enemy(Eel) is { StunMade: true, DiedBeforeActing: false });
        });
        Assert.True(played.StunnedInAll(Eel));
    }
}
