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

    [Fact]
    public void ABranchHoldsThePlaysAsManyAndTheSamePicksOrAsFarAsItFollowedThem()
    {
        // Two auto-plays happened: the plain Attack at the enemy, then the one that weakens it. A branch followed to the end holds them only with as
        // many plays and the same picks (FollowedEvery too); one whose picks went unknown part-way, only with no more plays and its picks a start of them.
        var plain = new SimPick(new HandCardKey("Attack11", Digest: 11), Target: 0);
        var weakens = new SimPick(new HandCardKey("Attack12", Digest: 12), Target: 0);
        var held = new AutoPlaysHeld(Played: 2, new[] { plain, weakens });
        SimState Branch(int played, bool unknown, params SimPick[] picks)
        {
            var branch = new SimState { AutoPlayed = played, AutoPlaysUnknown = unknown };
            branch.AutoPicks.AddRange(picks);
            return branch;
        }
        Assert.True(held.Holds(Branch(played: 2, unknown: false, plain, weakens)));
        Assert.True(held.FollowedEvery(Branch(played: 2, unknown: false, plain, weakens)));
        Assert.False(held.Holds(Branch(played: 2, unknown: false, weakens, plain)));
        Assert.False(held.FollowedEvery(Branch(played: 2, unknown: false, weakens, plain)));
        Assert.False(held.FollowedEvery(Branch(played: 1, unknown: false, plain, weakens)));
        // Unknown after the first pick: held where it played no more and picked as the game did so far.
        Assert.True(held.Holds(Branch(played: 1, unknown: true, plain)));
        Assert.False(held.Holds(Branch(played: 3, unknown: true, plain)));
        Assert.False(held.Holds(Branch(played: 1, unknown: true, weakens)));
        Assert.False(held.Holds(Branch(played: 2, unknown: true, plain, weakens, plain)));
    }

    [Fact]
    public void ABranchHoldsATeammatesPicksInTheirOrderOrAsFarAsItFollowedThem()
    {
        // A teammate's two auto-plays happened (decision #748): a branch followed to the end holds them only with the same picks in the same order; one
        // whose picks went unknown part-way, only with its picks of theirs a start of them (all of them included).
        var first = new SimTeammatePick(Player: 2, new SimPick(new HandCardKey("Attack21", Digest: 21), Target: 0));
        var second = new SimTeammatePick(Player: 2, new SimPick(new HandCardKey("Attack22", Digest: 22), Target: 0));
        var held = new AutoPlaysHeld(Played: 0, Array.Empty<SimPick>(), TeammatePicks: new[] { first, second });
        SimState Branch(bool unknown, params SimTeammatePick[] picks) => new() { AutoPlaysUnknown = unknown, TeammateAutoPicks = picks.ToList() };
        Assert.True(held.TeammatesHold(Branch(unknown: false, first, second)));
        Assert.False(held.TeammatesHold(Branch(unknown: false, first)));
        Assert.False(held.TeammatesHold(Branch(unknown: false, second, first)));
        Assert.True(held.TeammatesHold(Branch(unknown: true, first)));
        Assert.True(held.TeammatesHold(Branch(unknown: true, first, second)));
        Assert.False(held.TeammatesHold(Branch(unknown: true, second)));
        Assert.False(held.TeammatesHold(Branch(unknown: true, first, second, first)));
    }

    [Fact]
    public void AnAutoPlayAfterABranchLostTrackOfYourHandLeavesItUnknownWhereItMadeNoPickOfItsOwn()
    {
        // Stampede 1 picks the card that makes one, and the game logged a second auto-play (a source the branch didn't pick for): the branch made the
        // plays as far as it followed them, then lost track of your hand, so what came after is unknown, with why, though its own run went on known.
        var start = MakesACard(stampede: 1);
        var branch = PickedTheMakerFirst(start);
        Assert.Null(branch.Unmodelled);
        var held = new AutoPlaysHeld(Played: 2, [..branch.AutoPicks, new SimPick(start.You.AutoHand![1].Key, Target: 0)]);
        Assert.True(held.LostTrack(branch));
        var hits = SimEngine.Project(MakesACard(stampede: 1), Turns, held: held).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.Equal("an auto-play as your turn ended that changed your hand", hits.Unknown);
    }
}
