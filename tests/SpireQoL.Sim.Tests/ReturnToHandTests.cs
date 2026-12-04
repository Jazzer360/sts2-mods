using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards that bring themselves back to your hand by their own hooks, read from their code (decision #549): Make It So's AfterCardPlayedLate (each copy outside
/// your hand when your Skills finished this turn reach a multiple of 3), Right Hand Hand's (each copy in your discard pile on a play whose energy value is 2 or
/// more) and Whistling Arrows' AfterArrowShot (each copy in your discard pile when you shoot an arrow). Each copy is a card listener in its pile, followed
/// through your piles; CardPileCmd.Add(this, PileType.Hand) moves it to your hand, or to your discard pile when the hand is full.
/// </summary>
public class ReturnToHandTests
{
    private static SimDrawCard Copy(CardId card) => new(card.Name) { Listens = card.Name };

    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>Your board: one enemy, a hand of <paramref name="hand"/> (the card played among them), the Skills you finished this turn, your piles.</summary>
    private static SimState Board(int hand, int skills = 0, IEnumerable<SimDrawGroup>? draw = null, IEnumerable<SimDrawGroup>? discard = null,
        IEnumerable<SimFollowedCopy>? held = null, int arrows = 0, params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.AddRange(enemies.Length > 0 ? enemies : new[] { Enemy(id: 0, hp: 50) });
        state.You.HandCount = hand;
        state.You.Energy = 3;
        state.You.Arrows = arrows;
        state.You.Turn = state.You.Turn.With(SimKeys.Plays(PlayStage.Started), skills).With(SimKeys.Plays(PlayStage.Finished), skills)
            .With(SimKeys.Plays(PlayStage.Started, SimCardType.Skill), skills).With(SimKeys.Plays(PlayStage.Finished, SimCardType.Skill), skills);
        state.You.Draw = new SimDrawPile();
        state.You.Draw.Rest.AddRange(draw ?? Array.Empty<SimDrawGroup>());
        state.You.Draw.Discard.AddRange(discard ?? Array.Empty<SimDrawGroup>());
        state.You.Copies = held?.ToList() is { Count: > 0 } copies ? copies : null;
        state.You.ExhaustPile = state.You.Copies?.Count(copy => copy.Pile == SimCopyPile.Exhaust) ?? 0;
        foreach (var group in state.You.Draw.Rest.Concat(state.You.Draw.Discard))
            if (group.Card.Listens is { } listens) state.You.Cards = state.You.Cards.Add(new CardId(listens), delta: group.Count);
        foreach (var copy in state.You.Copies ?? Array.Empty<SimFollowedCopy>())
            state.You.Cards = state.You.Cards.Add(new CardId(copy.Card.Listens!), delta: 1);
        return state;
    }

    private static SimPlay Play(string name, SimCardType type, int energy, int draws = 0, int plays = 1, params SimCardTag[] tags)
    {
        var play = new SimPlay
        {
            Name = name, IsAttack = type == SimCardType.Attack, HandCard = 7, HandDelta = -1 + draws, Draws = draws, Plays = plays, PileProfile = Plain,
            TargetId = type == SimCardType.Attack ? 0 : Who.None,
            Card = new SimCardPlay(new SimCard(name, type) { Energy = energy, Tags = tags.ToHashSet(), Targets = type == SimCardType.Attack ? SimPlay.Target.Single : SimPlay.Target.None },
                Who.You, type == SimCardType.Attack ? 0 : Who.None, PlayIndex: 0, PlayCount: plays, AutoPlay: false),
        };
        if (draws > 0) play.Body.Add(new CardEventAction(CardEvent.Drawn, draws));
        return play;
    }

    private static SimPlay Skill(int energy = 1, int draws = 0, int plays = 1) => Play("Defend", SimCardType.Skill, energy, draws, plays);

    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state.Clone(), SimScript.Of(play), out var branches, out _);
        return branches;
    }

    private static bool Returned(SimState branch, CardId card) => branch.Fired.Has(SimKeys.Returned(card.Name));

    private static int Discarded(SimState branch, CardId card) => branch.You.Draw!.Discard.Where(group => group.Card.Listens == card.Name).Sum(group => group.Count);

    [Fact]
    public void MakeItSoComesBackFromYourDiscardPileOnYourThirdSkill()
    {
        var board = Board(hand: 5, skills: 2, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        var after = Assert.Single(Played(board, Skill()));
        Assert.True(Returned(after, CardId.MakeItSo));
        Assert.Equal(5, after.You.HandCount);
        Assert.Equal(0, Discarded(after, CardId.MakeItSo));
        Assert.Contains(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand);
        Assert.Null(after.Unmodelled);
        // On the second Skill, nothing.
        var early = Assert.Single(Played(Board(hand: 5, skills: 1, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) }), Skill()));
        Assert.False(Returned(early, CardId.MakeItSo));
        Assert.Equal(4, early.You.HandCount);
    }

    [Fact]
    public void MakeItSoComesBackFromYourExhaustAndDrawPilesButNotFromYourHand()
    {
        var board = Board(hand: 5, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) },
            held: new[] { new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Hand), new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Exhaust) });
        var after = Assert.Single(Played(board, Skill()));
        // The one in your hand stays (its pile is your hand); the draw pile's and the exhaust pile's come back.
        Assert.Equal(4 + 2, after.You.HandCount);
        Assert.Equal(0, after.You.ExhaustPile);
        Assert.Equal(0, after.You.Draw!.Count);
        Assert.Equal(3, after.You.Copies!.Count(copy => copy.Pile == SimCopyPile.Hand));
    }

    [Fact]
    public void ACopyThePlayDrewIsInYourHandAndStays()
    {
        // The Skill draws the draw pile's only card, a Make It So: in your hand as the Late pass runs, it doesn't come back (it's there already).
        var board = Board(hand: 5, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        var after = Assert.Single(Played(board, Skill(draws: 1)));
        Assert.False(Returned(after, CardId.MakeItSo));
        Assert.Equal(5, after.You.HandCount);
        Assert.Single(after.You.Copies!, copy => copy.Pile == SimCopyPile.Hand);
    }

    [Fact]
    public void RightHandHandComesBackOnAPlayOfTwoEnergyOrMore()
    {
        var discard = new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 2) };
        var cheap = Assert.Single(Played(Board(hand: 5, discard: discard), Skill(energy: 1)));
        Assert.False(Returned(cheap, CardId.RightHandHand));
        Assert.Equal(2, Discarded(cheap, CardId.RightHandHand));
        var costly = Assert.Single(Played(Board(hand: 5, discard: discard), Skill(energy: 2)));
        Assert.True(Returned(costly, CardId.RightHandHand));
        Assert.Equal(4 + 2, costly.You.HandCount);
        Assert.Equal(0, Discarded(costly, CardId.RightHandHand));
    }

    [Fact]
    public void AFullHandSendsItToYourDiscardPile()
    {
        // 10 cards with the one played: room for one (the card played has left it), so one of the two Right Hand Hands comes back, the other stays.
        var discard = new[] { new SimDrawGroup(Copy(CardId.RightHandHand), Count: 2) };
        var after = Assert.Single(Played(Board(hand: 10, discard: discard), Skill(energy: 2)));
        Assert.True(Returned(after, CardId.RightHandHand));
        Assert.Equal(10, after.You.HandCount);
        Assert.Equal(1, Discarded(after, CardId.RightHandHand));
        Assert.Null(after.Unmodelled);
        // A Make It So from your draw pile into a hand the play filled (its draw of the known top card) goes to your discard pile (CardPileCmd.Add).
        var filled = Board(hand: 10, skills: 2, draw: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1) });
        filled.You.Draw!.Top.Add(Plain);
        var full = Assert.Single(Played(filled, Skill(draws: 1)));
        Assert.False(Returned(full, CardId.MakeItSo));
        Assert.Equal(0, full.You.Draw!.Count);
        Assert.Equal(1, Discarded(full, CardId.MakeItSo));
    }

    [Fact]
    public void WhichOfTwoCardsAFullHandLeftOutIsUnknown()
    {
        // Your third Skill of 2 energy: a Make It So and a Right Hand Hand both come back in one Late pass, with room for one. The simulation runs its
        // listeners by class, not in the game's order of its cards, so which one came first isn't followed.
        var board = Board(hand: 10, skills: 2, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1) });
        var after = Assert.Single(Played(board, Skill(energy: 2)));
        Assert.NotNull(after.Unmodelled);
        Assert.Equal(10, after.You.HandCount);
    }

    [Fact]
    public void WhistlingArrowsComesBackWhenYouShootAnArrow()
    {
        SimPlay Shot()
        {
            var play = Play("Shot", SimCardType.Attack, energy: 1, tags: SimCardTag.Shoot);
            play.Body.AddRange(new SimAction[] { new ShootAction(), Attack(baseDamage: 4, props: SimProps.Move | SimProps.FromArrow) with { TargetId = 0, NeedsArrow = true }, new ImpaleAction() });
            return play;
        }
        var discard = new[] { new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1) };
        var shot = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 1), Shot()));
        Assert.True(Returned(shot, CardId.WhistlingArrows));
        Assert.Equal(5, shot.You.HandCount);
        // With no arrow to shoot, the shot is empty: it stays.
        var empty = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 0), Shot()));
        Assert.False(Returned(empty, CardId.WhistlingArrows));
        Assert.Equal(4, empty.You.HandCount);
    }

    [Fact]
    public void AShotAtADeadEnemyTellsNoOne()
    {
        // ArrowCmd.ShootArrowAtTarget returns before TryShootArrow when its target is dead: no AfterArrowShot, so Whistling Arrows stays.
        var play = Play("Shot", SimCardType.Attack, energy: 1, tags: SimCardTag.Shoot);
        play.Body.AddRange(new SimAction[] { Attack(baseDamage: 10) with { TargetId = 0 }, new ShootAction() });
        var discard = new[] { new SimDrawGroup(Copy(CardId.WhistlingArrows), Count: 1) };
        var after = Assert.Single(Played(Board(hand: 5, discard: discard, arrows: 1, enemies: new[] { Enemy(id: 0, hp: 5), Enemy(id: 1, hp: 50) }), play));
        Assert.False(Returned(after, CardId.WhistlingArrows));
        Assert.Equal(1, after.You.Arrows);
    }

    [Fact]
    public void ATeammatesCopiesAreTheirsAndYourPlayDoesntAskThem()
    {
        // A teammate's piles aren't followed card by card (no draw pile read): their Make It So is in no pile followed, and your Skill isn't theirs, so
        // its hook stops at its owner's test: nothing unknown.
        var board = Board(hand: 5, skills: 2);
        board.Teammates.Add(new SimPlayer { Hp = 40, Cards = CardSet.Empty.With(CardId.MakeItSo, amount: 1) });
        var after = Assert.Single(Played(board, Skill()));
        Assert.Null(after.Unmodelled);
        Assert.DoesNotContain(after.Fired.Items, entry => entry.Name.StartsWith(SimKeys.ReturnedPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void AReplayedSkillRunsEachPlaysLatePassInTurn()
    {
        // A 2-energy Skill played twice as your second and third Skill: Right Hand Hand comes back on the first play, Make It So on the second.
        var board = Board(hand: 5, skills: 1, discard: new[] { new SimDrawGroup(Copy(CardId.MakeItSo), Count: 1), new SimDrawGroup(Copy(CardId.RightHandHand), Count: 1) });
        var after = Assert.Single(Played(board, Skill(energy: 2, plays: 2)));
        Assert.True(Returned(after, CardId.RightHandHand));
        Assert.True(Returned(after, CardId.MakeItSo));
        Assert.Equal(4 + 2, after.You.HandCount);
        Assert.Null(after.Unmodelled);
    }
}
