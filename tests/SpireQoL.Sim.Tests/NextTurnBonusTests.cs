using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A bonus the players' next turn's start pays, judged on the turn's outcome (decision #483): its condition as it stands as the players' turn is over in
/// each outcome of the play (SimEngine.NextTurnPayouts, ReadModel.PaidNextTurn), against ending the turn now (ReadModel.PaidWhere). A crossed tab where
/// the play loses it in some outcome (its chance where only some do), whether the play itself or what follows it through the turn's end does; nothing
/// where no next turn comes (the fight won, you dead). On two relics of the tests' own (ReadModelsFile.PaysForAHand, ExtraTurnUntilAPlay).
/// </summary>
public class NextTurnBonusTests
{
    private static readonly RelicId PaysForAHand = new(ReadModelsFile.PaysForAHand.Name);
    private static readonly RelicId ExtraTurnUntilAPlay = new(ReadModelsFile.ExtraTurnUntilAPlay.Name);

    private static SimState Board(RelicId relic, int hand, int enemyHp = 80)
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = enemyHp, Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 60;
        state.You.Energy = 3;
        state.You.HandCount = hand;
        state.You.Relics = state.You.Relics.With(relic, amount: 0, data: 0);
        return state;
    }

    private static SimPlay Strike(bool autoPlay = false, int damage = 6) => new()
    {
        Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0, HitDamage = { [0] = damage }, Hits = 1, HandCard = 1, HandDelta = autoPlay ? 0 : -1,
        AutoPlay = autoPlay,
    };

    /// <summary>The relic's tab on the play, as CardTabs shows it with its row showing a bonus given up only.</summary>
    private static SourceTab? TabOf(SimState state, SimPlay play, RelicId relic, TabShows shows = TabShows.GivesUp)
    {
        var tabs = new CardTabs { Chances = true };
        tabs.Add(new[] { new TabSource(relic.Name, relic.Name, Who.You, OutcomePass: 1, Shows: shows) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        return tabs.Tabs.GetValueOrDefault("proc:" + relic.Name);
    }

    [Fact]
    public void EndingTheTurnNowPaysItInEveryBranch()
    {
        Assert.True(SimEngine.Run(Board(PaysForAHand, hand: 2)).PaidInEvery(PaysForAHand.Name, owner: null));
        Assert.False(SimEngine.Run(Board(PaysForAHand, hand: 0)).PaidInSome(PaysForAHand.Name, owner: null));
    }

    [Fact]
    public void APlayThatLeavesItUnpaidAsTheTurnEndsIsCrossed()
    {
        // Your last card: your hand is empty as your turn ends, so no energy next turn.
        var last = TabOf(Board(PaysForAHand, hand: 1), Strike(), PaysForAHand);
        Assert.NotNull(last);
        Assert.True(last!.Crossed);
        Assert.Null(last.Chance);
        // Cards left: paid either way, no tab.
        Assert.Null(TabOf(Board(PaysForAHand, hand: 3), Strike(), PaysForAHand));
    }

    [Fact]
    public void NothingIsGivenUpWhereNoNextTurnComes()
    {
        // The last card kills the last enemy: no next turn, no warning, and no "sets it up" either where the row shows both.
        Assert.Null(TabOf(Board(PaysForAHand, hand: 1, enemyHp: 5), Strike(), PaysForAHand, TabShows.Default));
        Assert.Null(TabOf(Board(PaysForAHand, hand: 0, enemyHp: 5), Strike(autoPlay: true), PaysForAHand, TabShows.Default));
    }

    [Fact]
    public void AnExtraTurnItGivesIsTheBonus()
    {
        // Its ShouldTakeExtraTurnEarly while you've played nothing this turn: ending now takes the extra turn, a card you play gives it up.
        var board = Board(ExtraTurnUntilAPlay, hand: 3);
        Assert.Equal(ExtraTurnUntilAPlay.Name, SimEngine.Run(board).ExtraTurnFrom(Who.You));
        Assert.True(SimEngine.Run(board).PaidInEvery(ExtraTurnUntilAPlay.Name, owner: null));
        var tab = TabOf(board, Strike(), ExtraTurnUntilAPlay);
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
    }

    [Fact]
    public void ARowShowingNoBonusGivenUpShowsNothing()
    {
        Assert.Null(TabOf(Board(PaysForAHand, hand: 1), Strike(), PaysForAHand, TabShows.SetsUp));
    }
}
