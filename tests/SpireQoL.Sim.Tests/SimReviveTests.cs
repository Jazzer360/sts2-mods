using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your HP and what prevents your death (CreatureCmd.Kill → Hook.ShouldDie, then ShouldDieLate): Fairy in a Bottle
/// (FairyInABottle.ShouldDie: heals 30% of max HP, used up) before Lizard Tail (LizardTail.ShouldDieLate: no for its owner while not WasUsed; its
/// AfterPreventingDeath flashes, sets WasUsed and heals Max(1, MaxHp × 50%): read from its code, decision #715). Each heals you from 0; the rest of the
/// hit that took you there is lost.
/// </summary>
public class SimReviveTests
{
    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hits.ToList() };

    /// <summary>Lizard Tail, unused, on <paramref name="player"/> with <paramref name="maxHp"/>: its heal is half of it.</summary>
    private static void WithLizardTail(SimPlayer player, int maxHp)
    {
        player.MaxHp = maxHp;
        player.Relics = player.Relics.With(RelicId.LizardTail, amount: 0);
    }

    [Fact]
    public void LosingAllYourHpWithNothingToSaveYouIsDeath()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 12) } };
        state.You.Hp = 10;
        var outcome = SimEngine.Run(state);
        Assert.True(outcome.Worst.Died);
        Assert.Equal(12, outcome.Worst.Taken); // all of it, overkill included (as the forecast check counts it)
    }

    [Fact]
    public void SurvivingWithOneHpIsntDeath()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 9) } };
        state.You.Hp = 10;
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.Worst.Died);
        Assert.Equal(1, outcome.Worst.You.Hp);
    }

    [Fact]
    public void LizardTailHealsYouFromZeroAndLaterHitsStillLand()
    {
        // 10 HP: the first hit (12) takes you to 0, Lizard Tail heals 40 (50% of 80); the second hit (6) leaves 34.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: [12, 6]) } };
        state.You.Hp = 10;
        WithLizardTail(state.You, maxHp: 80);
        var outcome = SimEngine.Run(state);
        var branch = outcome.Worst;
        Assert.False(branch.Died);
        Assert.Equal(RelicId.LizardTail.Name, branch.RevivedBy);
        Assert.Equal(34, branch.You.Hp);
        Assert.Equal(18, branch.Taken); // 12 (overkill included), then 6
    }

    [Fact]
    public void LizardTailKeepsYouInAMultiplayerFight()
    {
        // Lizard Tail holds the death back through ShouldDieLate before CreatureCmd.Kill puts anyone out, so you're never read dead (decision #565: read
        // on the board with your hooks on). With a teammate alive the same as alone: healed 40 from 0, the second hit lands on you, not dead.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = [12, 6], TeammateHits = new() { new List<int> { 12, 6 } } } } };
        state.You.Hp = 10;
        WithLizardTail(state.You, maxHp: 80);
        state.You.ReadOnTheBoard(activeForHooks: true, alive: true);
        state.Teammates.Add(new SimPlayer { Hp = 40, Block = 30 });
        var branch = SimEngine.Run(state).Worst;
        Assert.False(branch.Died);
        Assert.Equal(RelicId.LizardTail.Name, branch.RevivedBy);
        Assert.Equal(34, branch.You.Hp);
        Assert.Equal(18, branch.Taken);
    }

    [Fact]
    public void AUsedLizardTailSavesNoOne()
    {
        // Its ShouldDieLate says yes once WasUsed (its own field, as the board has it): the hit kills you.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 12) } };
        state.You.Hp = 10;
        WithLizardTail(state.You, maxHp: 80);
        state.You.Fields = state.You.Fields.With(RelicId.LizardTail.Name + ".WasUsed", 1);
        var branch = SimEngine.Run(state).Worst;
        Assert.True(branch.Died);
        Assert.Null(branch.RevivedBy);
    }

    [Fact]
    public void LizardTailIsUsedUpByTheDeathItHoldsBack()
    {
        // The second death of the turn finds it used (its AfterPreventingDeath set WasUsed): 10 HP, 12 → healed 40, 45 → dead.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: [12, 45]) } };
        state.You.Hp = 10;
        WithLizardTail(state.You, maxHp: 80);
        var branch = SimEngine.Run(state).Worst;
        Assert.True(branch.Died);
        Assert.Equal(1, branch.You.Fields[RelicId.LizardTail.Name + ".WasUsed"]);
    }

    [Fact]
    public void ATeammatesLizardTailSavesOnlyThem()
    {
        // Its ShouldDieLate says yes for any creature but its owner's: your death goes on, their tail unused.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = [12], TeammateHits = new() { new List<int>() } } } };
        state.You.Hp = 10;
        var mate = new SimPlayer { Hp = 40 };
        WithLizardTail(mate, maxHp: 80);
        state.Teammates.Add(mate);
        var branch = SimEngine.Run(state).Worst;
        Assert.True(branch.Died);
        Assert.Null(branch.RevivedBy);
        Assert.False(branch.Teammates[0].Fields.Has(RelicId.LizardTail.Name + ".WasUsed"));
    }

    [Fact]
    public void FairyInABottleGoesFirstAndLizardTailStaysForLater()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 12) } };
        state.You.Hp = 10;
        state.You.Fairies = 1;
        state.You.FairyHeal = 24;
        WithLizardTail(state.You, maxHp: 80);
        var branch = SimEngine.Run(state).Worst;
        Assert.Equal(1, branch.FairiesUsed);
        Assert.Null(branch.RevivedBy);
        Assert.Equal(24, branch.You.Hp);
    }

    [Fact]
    public void BothCanBeUsedUpInOneEnemyTurn()
    {
        // 5 HP: 10 → Fairy (heals 8), 10 → Lizard Tail (heals 20), 10 → 10 left.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: [10, 10, 10]) } };
        state.You.Hp = 5;
        state.You.Fairies = 1;
        state.You.FairyHeal = 8;
        WithLizardTail(state.You, maxHp: 40);
        var branch = SimEngine.Run(state).Worst;
        Assert.False(branch.Died);
        Assert.Equal(1, branch.FairiesUsed);
        Assert.Equal(RelicId.LizardTail.Name, branch.RevivedBy);
        Assert.Equal(10, branch.You.Hp);
    }

    [Fact]
    public void UnblockableEndOfTurnDamageCanKillToo()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50) } };
        state.You.Hp = 3;
        state.You.TurnEndCards.Add(new TurnEndCard("BadLuck", "Bad Luck", Amount: 2));
        state.You.TurnEndCards.Add(new TurnEndCard("Regret", "Regret", Amount: 0));
        state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1); // its BeforeSideTurnEnd counts the hand onto each copy (read from its code: decision #503)
        state.You.HandCount = 2;
        Assert.True(SimEngine.Run(state).Worst.Died);
    }

    [Fact]
    public void UntrackedHpNeverDies()
    {
        // The generated fights and older replay cases don't set your HP: nothing about them changes.
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 999) } };
        var branch = SimEngine.Run(state).Worst;
        Assert.False(branch.Died);
        Assert.Equal(999, branch.Taken);
    }
}
