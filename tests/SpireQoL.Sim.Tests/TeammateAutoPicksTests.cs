using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Decision #748: a teammate's end-of-turn picks from their hand (their Stampede's, Simpleton's) are recorded on each branch (SimState.TeammateAutoPicks),
/// as yours are (AutoPicks, decision #86), and kept apart in the branch key, so the forecast check and the Intent Forecast's projection hold the forecast
/// to the picks the game made (AutoPlaysHeld's TeammatePicks) where they skipped the turn ("a teammate auto-played a card at end of turn", "projection: a
/// teammate's card was played as the turn ended"). The checks read the teammate's hand (decision #25); what's shown leaves it out, so it records none.
/// </summary>
public class TeammateAutoPicksTests
{
    private static SimPlay TeammateAttack(int handCard, string name, int damage, params SimAction[] body) => new()
    {
        Name = name, IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0, HitDamage = { [0] = damage }, Hits = 1, HandCard = handCard, HandDelta = -1,
        Body = body.ToList(),
        Card = new SimCardPlay(new SimCard(name, SimCardType.Attack), Who.Teammate(teammateIndex: 0), Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
    };

    private static SimHandCard InHand(int id, SimPlay play) => new() { Id = id, Name = play.Name, IsAttack = true, Cost = 1, Plays = { play } };

    /// <summary>A teammate with Stampede, and two Attacks in their hand: a plain one for 6, and one that leaves the enemy Weak 2 (still Weak as your next turn starts).</summary>
    private static SimState Board()
    {
        var state = new SimState();
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        var enemy = new SimEnemy { Id = 0, Name = "E0", Hp = 60, MaxHp = 60 };
        enemy.Hits.Add(10);
        enemy.Intent = new List<IntentHit> { new(Base: 10) };
        enemy.IntendsToAttack = true;
        state.Enemies.Add(enemy);
        var weakens = TeammateAttack(handCard: 22, name: "Weakener", damage: 0, new ApplyPowerAction(PowerId.Weak, 2) { To = ApplyPowerAction.Where.Target, Debuff = true });
        state.Teammates.Add(new SimPlayer
        {
            Hp = 40, MaxHp = 40, HandCount = 2, Stampede = 1,
            AutoHand = new() { InHand(id: 21, TeammateAttack(handCard: 21, name: "Strike", damage: 6)), InHand(id: 22, weakens) },
        });
        return state;
    }

    /// <summary>The teammate's pick in the forecast's branch that left the enemy Weak (<paramref name="weak"/>) or not, as the forecast check reads it.</summary>
    private static List<SimTeammatePick> PickThatLeft(bool weak) =>
        SimEngine.Run(Board()).Branches.Single(branch => branch.Enemies[0].Powers.Has(PowerId.Weak) == weak).TeammateAutoPicks;

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    private static readonly IReadOnlyList<IReadOnlyList<ProjectedChoice>> Turns =
        new IReadOnlyList<ProjectedChoice>[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 10), 1.0) }) } };

    [Fact]
    public void EachBranchRecordsTheTeammatesPickAndTheCheckKeepsTheOneTheGameMade()
    {
        var outcome = SimEngine.Run(Board());
        Assert.Equal(2, outcome.Branches.Count);
        // Each branch: the teammate's one pick, theirs, at the enemy; none of yours.
        Assert.All(outcome.Branches, branch => Assert.Equal(Who.Teammate(teammateIndex: 0), Assert.Single(branch.TeammateAutoPicks).Player));
        Assert.All(outcome.Branches, branch => Assert.Empty(branch.AutoPicks));
        Assert.Equal(2, outcome.Branches.Select(branch => branch.TeammateAutoPicks[0].Pick.Card).Distinct().Count());
        // Held to the Strike the game played: only that branch, the enemy at 54 and not Weak.
        var held = new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>(), TeammatePicks: PickThatLeft(weak: false));
        var kept = Assert.Single(outcome.Branches, held.Holds);
        Assert.Equal(54, kept.Enemies[0].Hp);
        Assert.False(kept.Enemies[0].Powers.Has(PowerId.Weak));
        Assert.Same(kept, Assert.Single(outcome.Branches, held.TeammatesHold));
        Assert.True(held.FollowedEvery(kept));
    }

    [Fact]
    public void YoursAloneDontAskTheTeammatesPicks()
    {
        // Held to your auto-plays only (none here), every branch holds: the teammates' picks aren't held (TeammatePicks null), as before decision #748.
        var outcome = SimEngine.Run(Board());
        var yours = new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>());
        Assert.All(outcome.Branches, branch => Assert.True(yours.Holds(branch)));
    }

    [Fact]
    public void ATeammatesPickNoBranchMadeHoldsNone()
    {
        var outcome = SimEngine.Run(Board());
        var other = new SimTeammatePick(Who.Teammate(teammateIndex: 0), new SimPick(new HandCardKey("Bash", Digest: 7), Target: 0));
        var held = new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>(), TeammatePicks: new[] { other });
        Assert.DoesNotContain(outcome.Branches, held.Holds);
        Assert.DoesNotContain(outcome.Branches, held.TeammatesHold);
        // Played twice where Stampede plays once: no branch either.
        var twice = new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>(), TeammatePicks: PickThatLeft(weak: true).Concat(PickThatLeft(weak: true)).ToList());
        Assert.DoesNotContain(outcome.Branches, twice.Holds);
    }

    [Fact]
    public void WhatsShownRecordsNoTeammatesPick()
    {
        // Their hand left out (decision #25): their pick is unknown there (decision #729), never one recorded.
        var shown = SimEngine.Run(Board().WithoutTeammateHands());
        Assert.All(shown.Branches, branch => Assert.Empty(branch.TeammateAutoPicks));
    }

    [Fact]
    public void TheProjectionHeldToATeammatesPickFollowsItAsItHappened()
    {
        // Unheld: half the picks leave it Weak, so its intent as your next turn starts is 10 or 7, and only what's certain counts (the 10).
        var unheld = SimEngine.Project(Board(), Turns).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Equal(new[] { 10 }, unheld.AtYourTurnStart);
        Assert.NotNull(unheld.Uncertain);
        // Held to the teammate's pick that happened: followed as it happened.
        var weakened = SimEngine.Project(Board(), Turns, held: new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>(), TeammatePicks: PickThatLeft(weak: true)))
            .Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(weakened.Unknown);
        Assert.Null(weakened.Uncertain);
        Assert.Equal(new[] { 7 }, weakened.AtYourTurnStart);
        var plain = SimEngine.Project(Board(), Turns, held: new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>(), TeammatePicks: PickThatLeft(weak: false)))
            .Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(plain.Uncertain);
        Assert.Equal(new[] { 10 }, plain.AtYourTurnStart);
    }
}
