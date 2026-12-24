using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your next turn's start in a projection (decision #306: SimEngine.YourTurnStart): CombatManager.StartTurn for the players' side and each player's
/// SetupPlayerTurn, every listener's own code run there in the game's order (Hook.BeforeSideTurnStart, the block cleared, AfterEnergyReset,
/// BeforeHandDraw, AfterPlayerTurnStart, Hook.AfterSideTurnStart), its side the players' and its participants the players and their pets. A listener
/// the projection doesn't follow there leaves what comes after unknown, with why.
/// </summary>
public class YourTurnStartTests
{
    private static SimEnemy Attacker(int id, int hp, int hit) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    private static IReadOnlyList<ProjectedChoice> JabTurn(int damage) => new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage), 1.0) }) };

    [Fact]
    public void YourPowerActsOnTheEnemiesAsYourTurnStarts()
    {
        // NoxiousFumesPower.AfterSideTurnStart: participants.Contains(base.Owner), PowerCmd.Apply<PoisonPower> on every enemy. It doesn't act as the
        // enemies' turn starts (you aren't among them); as your next turn starts it gives the enemy 5 Poison, which ticks as their turn starts and
        // would kill it (4 HP) before it moves. A projection works out no one's death (decision #308): its jab still shows, followed.
        var state = Fight(Attacker(id: 0, hp: 4, hit: 5));
        state.You.Powers = PowerSet.Empty.With(PowerId.NoxiousFumes, amount: 5);
        var hits = SimEngine.Project(state, new[] { JabTurn(damage: 5) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 5 }, hits.Lands);
    }

    [Fact]
    public void BrimstonesStrengthOnTheEnemiesShowsInTheirLaterAttacks()
    {
        // Brimstone.AfterSideTurnStart (participants.Contains(base.Owner.Creature)): 2 Strength to you, then 1 to each of your living opponents
        // (Where(combatState.GetOpponentsOf(base.Owner.Creature), c => c.IsAlive), HookTarget.LivingOpponents) as each of your turns starts: the jab of 5
        // lands for 6 the next turn and 7 the one after.
        var state = Fight(Attacker(id: 0, hp: 40, hit: 5));
        state.You.Relics = state.You.Relics.With(RelicId.Brimstone, 0);
        var projection = SimEngine.Project(state, new[] { JabTurn(damage: 5), JabTurn(damage: 5) });
        var next = projection.Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(next.Unknown == null, next.Unknown);
        Assert.Equal(new[] { 6 }, next.Lands);
        Assert.Equal(new[] { 7 }, projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Lands);
    }

    [Fact]
    public void RunicCapacitorsSlotsComeOnTheFirstTurnAloneAndLeaveTheForecastKnown()
    {
        // Decision #938: RunicCapacitor.AfterSideTurnStart adds its orb slots where base.Owner.PlayerCombatState.TurnNumber <= 1, before any board you act on.
        var state = Fight(Attacker(id: 0, hp: 40, hit: 5));
        state.TurnNumber = 3;
        state.You.Relics = state.You.Relics.With(RelicId.RunicCapacitor, 0);
        var hits = SimEngine.Project(state, new[] { JabTurn(damage: 5) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 5 }, hits.Lands);
    }

    [Theory]
    [InlineData(1, 0)] // still on you as your turn starts, once: Vulnerable 1 from it then
    [InlineData(2, 1)] // the Vulnerable you hold already grows
    public void YouAreMinesVulnerableIsOnYouAsYourNextTurnStarts(int amount, int vulnerable)
    {
        // Decision #938: YouAreMinePower.AfterPlayerTurnStart (player == base.Owner.Player, player.PlayerCombatState != null and its TurnNumber >= 2) gives its
        // owner Weak, Vulnerable and Frail and removes itself: the jab of 10 reads 15 there.
        var state = Fight(Attacker(id: 0, hp: 40, hit: 4));
        state.TurnNumber = 3;
        state.You.Powers = state.You.Powers.With(PowerId.YouAreMine, amount);
        if (vulnerable > 0) state.You.Powers = state.You.Powers.With(PowerId.Vulnerable, vulnerable);
        var hits = SimEngine.Project(state, new[] { JabTurn(damage: 10) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 15 }, hits.AtYourTurnStart);
    }

    [Fact]
    public void BrimstonesStrengthLandsOnAnEnemyThatCantBeHitToo()
    {
        // Its targets are the living opponents, not the hittable enemies (CombatState.HittableEnemies): an enemy that can't be hit (a Reattach
        // segment, an Illusion) still gains the Strength, as PowerCmd.Apply only asks CanReceivePowers.
        var hidden = Attacker(id: 0, hp: 40, hit: 4);
        hidden.Hittable = false;
        var state = Fight(hidden);
        state.You.Relics = state.You.Relics.With(RelicId.Brimstone, 0);
        var hits = SimEngine.Project(state, new[] { JabTurn(damage: 4) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Equal(new[] { 5 }, hits.Lands);
    }

    [Fact]
    public void BrimstoneActsOnlyAsItsOwnersSideStarts()
    {
        // As the enemies' turn starts its owner doesn't take part: a card's simulation, which ends with the enemy turn, gives the enemy no Strength
        // (its attack this turn lands for its intent's 5).
        var state = Fight(Attacker(id: 0, hp: 40, hit: 5));
        state.You.Relics = state.You.Relics.With(RelicId.Brimstone, 0);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(5, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void AListenerThatTouchesOnlyWhatTheProjectionLeavesOutDoesntStopIt()
    {
        // Bread's AfterSideTurnStart (PlayerCmd.LoseEnergy on the fight's first turn) isn't simulated there, but all it calls changes your energy,
        // which a projection doesn't follow (TurnStartGap.ForecastIgnores, read from the commands it calls: decision #308): the turn is projected.
        var state = Fight(Attacker(id: 0, hp: 50, hit: 6));
        state.You.Relics = state.You.Relics.With(RelicId.Bread, 0);
        var hits = SimEngine.Project(state, new[] { JabTurn(damage: 6) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(hits.Unknown);
        Assert.Equal(new[] { 6 }, hits.Lands);
    }

    [Fact]
    public void AnEnemysPoisonTicksOnlyAsItsOwnSideStarts()
    {
        // PoisonPower.AfterSideTurnStart: participants.Contains(base.Owner). An enemy's poison ticks as the enemies' turn starts, never as yours:
        // 10 HP and 4 Poison go 10 → 6 → 3 → 1 over three of its turns' starts, so it lives to make both projected moves (ticking at your turn
        // starts too, it would die before the second).
        var state = Fight(Attacker(id: 0, hp: 10, hit: 5));
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Poison, amount: 4);
        var projection = SimEngine.Project(state, new[] { JabTurn(damage: 5), JabTurn(damage: 5) });
        Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Lands);
    }

    [Fact]
    public void YourPoisonTicksAsYourTurnStartsButYourHpIsntFollowed()
    {
        // PoisonPower on you: participants.Contains(base.Owner) as your side's turn starts, CreatureCmd.Damage of you (Unblockable). 5 Poison on 3 HP
        // would kill you as your next turn starts; a projection works out no one's HP or death (decision #308), so both turns are projected.
        var state = Fight(Attacker(id: 0, hp: 50, hit: 1));
        state.You.Hp = 3;
        state.You.Powers = PowerSet.Empty.With(PowerId.Poison, amount: 5);
        var projection = SimEngine.Project(state, new[] { JabTurn(damage: 1), JabTurn(damage: 1) });
        Assert.Equal(new[] { 1 }, projection.Of(turn: 1, enemyId: 0, move: "JAB")!.Lands);
    }

    [Fact]
    public void CountdownsRandomDoomAsYourTurnStartsIsFollowed()
    {
        // Countdown's AfterSideTurnStart (Doom on a random hittable enemy) was a turn-start gap that left the turn unknown (decision #306); read from its
        // code now (decision #646), a branch per target, so the turn after it is followed, with one enemy and with several.
        var state = Fight(Attacker(id: 0, hp: 50, hit: 6));
        state.You.Powers = state.You.Powers.With(PowerId.Countdown, amount: 3);
        Assert.Null(SimModels.YourTurnStartGap(PowerId.Countdown.Name, enemyOwner: false));
        Assert.Equal(new[] { 6 }, SimEngine.Project(state, new[] { JabTurn(damage: 6) }).Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        var several = Fight(Attacker(id: 0, hp: 50, hit: 6), Attacker(id: 1, hp: 50, hit: 4));
        several.You.Powers = several.You.Powers.With(PowerId.Countdown, amount: 3);
        var turn = new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 6), 1.0) }), new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 4), 1.0) }) };
        var projection = SimEngine.Project(several, new[] { turn });
        Assert.Equal(new[] { 6 }, projection.Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
        Assert.Equal(new[] { 4 }, projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Lands);
    }

    [Fact]
    public void MayhemsAutoPlayAfterTheHandDrawTheProjectionLeavesOutIsUnknown()
    {
        // MayhemPower.AfterAutoPrePlayPhaseEntered (read from its code, decision #466): its owner's auto-pre-play phase, after the hand's draw, plays the
        // top of their draw pile (CardPileCmd.AutoPlayFromDrawPile, CardPilePosition.Top). The projection leaves that draw out, so what's on top then
        // isn't known: the turn after it is unknown, with why, for your Mayhem and a teammate's alike.
        Assert.True(SimModels.Get(PowerId.Mayhem.Name)!.Overrides(nameof(SimModel.AfterAutoPrePlayPhaseEntered)));
        var yours = Fight(Attacker(id: 0, hp: 50, hit: 6));
        yours.You.Powers = yours.You.Powers.With(PowerId.Mayhem, amount: 1);
        yours.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 10) } };
        var hits = SimEngine.Project(yours, new[] { JabTurn(damage: 6) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(hits.Lands);
        Assert.Contains("auto-played from the top of a draw pile after a hand's draw the projection leaves out", hits.Unknown, StringComparison.Ordinal);

        var teammates = Fight(Attacker(id: 0, hp: 50, hit: 6));
        teammates.Teammates.Add(new SimPlayer { Hp = 40, Powers = PowerSet.Empty.With(PowerId.Mayhem, amount: 1) });
        var theirs = SimEngine.Project(teammates, new[] { JabTurn(damage: 6) }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Contains("auto-played from the top of a draw pile", theirs.Unknown, StringComparison.Ordinal);

        // Without it, the jab is followed.
        Assert.Equal(new[] { 6 }, SimEngine.Project(Fight(Attacker(id: 0, hp: 50, hit: 6)), new[] { JabTurn(damage: 6) }).Of(turn: 0, enemyId: 0, move: "JAB")!.Lands);
    }

    [Fact]
    public void AReadBodyThatWaitsOnItsOwnerTakingPartActsOnlyAsYourTurnStarts()
    {
        // Conductor's Baton's power (AfterSideTurnStart: participants.Contains(base.Owner), PowerCmd.Remove(this)) is read whole; as the enemies' turn
        // starts it can't act for you (SimModel.MayActOnTheEnemiesSide), so a card's simulation, which ends with the enemy turn, is as before.
        var model = SimModels.Get(PowerId.ConductorsBaton.Name)!;
        Assert.True(model.Overrides(nameof(SimModel.AfterSideTurnStart)));
        Assert.False(model.MayActOnTheEnemiesSide(Fight(), nameof(SimModel.AfterSideTurnStart), Who.You));
    }
}
