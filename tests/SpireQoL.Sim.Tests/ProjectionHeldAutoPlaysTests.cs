using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The forecast audit's projection held to the auto-plays that happened as your turn ended (decision #588). The projection's first part is this turn's
/// end with no more plays (SimEngine.AutoPostPlay: Stampede's random Attack from your hand, a branch per pick), as the forecast's. Held to the plays
/// that happened (AutoPlaysHeld, the forecast check's own test: decision #86), only the branches that made them go on, so a pick that changes what the
/// enemies' intents read (Weak on them) is followed as it happened instead of counting only what's certain. A branch that made every auto-play that
/// happened followed them, whatever it lost track of in your hand after (decision #589).
/// </summary>
public class ProjectionHeldAutoPlaysTests
{
    private static SimPlay Attack(int handCard, int target, int damage, params SimAction[] body) => new()
    {
        Name = "Attack" + handCard, IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1,
        HandCard = handCard, HandDelta = -1, Body = body.ToList(),
    };

    private static SimHandCard InHand(int id, SimPlay play) => new() { Id = id, Name = play.Name, IsAttack = true, Cost = 1, Plays = { play } };

    /// <summary>Stampede, and two Attacks in hand: a plain one, and one that leaves the enemy Weak 2 (still Weak as your next turn starts).</summary>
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
        state.You.Stampede = 1;
        var weakens = Attack(handCard: 12, target: 0, damage: 0, new ApplyPowerAction(PowerId.Weak, 2) { To = ApplyPowerAction.Where.Target, Debuff = true });
        state.You.AutoHand = new() { InHand(id: 11, Attack(handCard: 11, target: 0, damage: 6)), InHand(id: 12, weakens) };
        return state;
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    private static readonly IReadOnlyList<IReadOnlyList<ProjectedChoice>> Turns =
        new IReadOnlyList<ProjectedChoice>[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 10), 1.0) }) } };

    /// <summary>The picks the forecast's branch made that left the enemy Weak (<paramref name="weak"/>) or not, as the forecast check reads them.</summary>
    private static AutoPlaysHeld PickThatLeft(bool weak)
    {
        var branch = SimEngine.Run(Board()).Branches.Single(outcome => outcome.Enemies[0].Powers.Has(PowerId.Weak) == weak);
        return new AutoPlaysHeld(branch.AutoPlayed, branch.AutoPicks);
    }

    [Fact]
    public void UnheldTheRollCountsOnlyWhatsCertain()
    {
        // Half the picks leave it Weak: its intent as your next turn starts is 10 or 7, so only what's certain counts (the 10), named as a roll's.
        var hits = SimEngine.Project(Board(), Turns).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Equal(new[] { 10 }, hits.AtYourTurnStart);
        Assert.NotNull(hits.Uncertain);
    }

    [Fact]
    public void HeldToThePickThatHappenedItsFollowedAsItHappened()
    {
        var weakened = SimEngine.Project(Board(), Turns, held: PickThatLeft(weak: true)).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(weakened.Unknown);
        Assert.Null(weakened.Uncertain);
        Assert.Equal(new[] { 7 }, weakened.AtYourTurnStart);
        var plain = SimEngine.Project(Board(), Turns, held: PickThatLeft(weak: false)).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(plain.Uncertain);
        Assert.Equal(new[] { 10 }, plain.AtYourTurnStart);
    }

    [Fact]
    public void PlaysNoBranchMadeLeaveItUnknown()
    {
        // Two auto-plays where Stampede makes one: no branch made them (another source), so the projection can't say.
        var hits = SimEngine.Project(Board(), Turns, held: new AutoPlaysHeld(Played: 2, Picks: Array.Empty<SimPick>())).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Equal("an auto-play as your turn ended that no branch made", hits.Unknown);
    }

    [Fact]
    public void TheForecastChecksTestIsTheSame()
    {
        // AutoPlaysHeld.Holds is the forecast check's own (decision #86): as many plays, the same picks; a branch whose picks went unknown part-way
        // (a pick changed your hand) made them as far as it followed them.
        var held = PickThatLeft(weak: true);
        var outcome = SimEngine.Run(Board());
        Assert.Single(outcome.Branches, held.Holds);
        var unknownPartWay = outcome.Branches[0].Clone();
        unknownPartWay.AutoPlaysUnknown = true;
        unknownPartWay.AutoPicks = new List<SimPick>();
        unknownPartWay.AutoPlayed = 0;
        Assert.True(held.Holds(unknownPartWay));
    }

    /// <summary>
    /// Stampede <paramref name="stampede"/> and two Attacks in hand: one that makes a card the simulator can't name into your hand as it resolves (its
    /// hand delta 0: it left, one joined), and a plain one.
    /// </summary>
    private static SimState MakesACard(int stampede)
    {
        var state = Board();
        state.You.Stampede = stampede;
        var makes = Attack(handCard: 11, target: 0, damage: 6);
        makes.HandDelta = 0;
        state.You.AutoHand = new() { InHand(id: 11, makes), InHand(id: 12, Attack(handCard: 12, target: 0, damage: 6)) };
        return state;
    }

    /// <summary>The branch that picked the card that makes one first.</summary>
    private static SimState PickedTheMakerFirst(SimState start) =>
        SimEngine.Run(start).Branches.First(branch => branch.AutoPicks.Count > 0 && branch.AutoPicks[0].Card == start.You.AutoHand![0].Key);

    [Fact]
    public void ABranchThatMadeEveryAutoPlayIsCheckedWhateverItLostTrackOfAfter()
    {
        // Stampede 1 picks the card that makes one: the hand is unknown after it (AutoPlaysUnknown), but no auto-play of this turn came after it, so
        // the branch followed every one that happened (decision #589): the forecast check checks it, and a held projection goes on known.
        var branch = PickedTheMakerFirst(MakesACard(stampede: 1));
        Assert.True(branch.AutoPlaysUnknown);
        var held = new AutoPlaysHeld(Played: 1, branch.AutoPicks);
        Assert.True(held.Holds(branch));
        Assert.True(held.FollowedEvery(branch));
        Assert.False(held.LostTrack(branch));
        var hits = SimEngine.Project(MakesACard(stampede: 1), Turns, held: held).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Null(hits.Unknown);
        Assert.Equal(new[] { 10 }, hits.AtYourTurnStart);
    }

    [Fact]
    public void ABranchThatLostTrackBeforeTheLastAutoPlayIsNotFollowed()
    {
        // Stampede 2: the first pick makes a card, so the second pick is from a hand the simulator doesn't know; the game played the other Attack
        // second. The branch made the plays only as far as it followed them: the forecast check skips it, and a held projection says why.
        var start = MakesACard(stampede: 2);
        var branch = PickedTheMakerFirst(start);
        Assert.Equal(1, branch.AutoPlayed);
        var held = new AutoPlaysHeld(Played: 2, [..branch.AutoPicks, new SimPick(start.You.AutoHand![1].Key, Target: 0)]);
        Assert.True(held.Holds(branch));
        Assert.False(held.FollowedEvery(branch));
        Assert.True(held.LostTrack(branch));
        var hits = SimEngine.Project(MakesACard(stampede: 2), Turns, held: held).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.NotNull(hits.Unknown);
    }
}
