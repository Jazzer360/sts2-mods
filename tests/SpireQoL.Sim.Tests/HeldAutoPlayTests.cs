using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The play audit's run of a play held to the cards the game auto-played inside it (decision #738: SimState.WithMadeAutoPlays): each auto-play follows only
/// the branches that play the card the game played next, at the enemy it aimed it at; a card that wouldn't play (unplayable, refused) is no logged play, so
/// it's passed over; a branch that played fewer than the game did is left out as the play ends; a play none of whose branches made them is unknown
/// (SimEngine.AutoPlayNotFollowed), never one the game didn't make. The end of the turn isn't held. A prediction shown holds nothing (null): its branches
/// and keys are as before.
/// </summary>
public class HeldAutoPlayTests
{
    private const string Key = "Card#0";
    private static readonly IReadOnlyList<string> Listed = new[] { Key };

    private static SimPlay Hits(int damage, int target = 1, int handCard = 0) => new()
    {
        Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandDelta = handCard == 0 ? 0 : -1, HandCard = handCard, TargetId = target,
        Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack) { HandId = handCard }, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [target] = damage }, Fixed = true }) },
    };

    private static SimPlay Blocks(int block, int handCard = 0) => new()
    {
        Name = "DefendIronclad", AutoPlay = true, HandDelta = handCard == 0 ? 0 : -1, HandCard = handCard, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill) { HandId = handCard }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new GainBlockAction(Times: 1, block, SimProps.Move) },
    };

    private static readonly SimDrawCard Strike = new("strike") { AutoPlayedBy = Listed, FromPile = new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 6, target: 1), Hits(damage: 6, target: 2) } } };
    private static readonly SimDrawCard Bash = new("bash") { AutoPlayedBy = Listed, FromPile = new SimHandCard { Name = "Bash", IsAttack = true, Plays = { Hits(damage: 10, target: 1), Hits(damage: 10, target: 2) } } };
    private static readonly SimDrawCard Defend = new("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } } };
    private static readonly SimDrawCard Unplayable = new("unplayable") { FromPile = new SimHandCard { Name = "Unplayable" } };

    private static SimState Board(List<SimDrawGroup>? rest = null, List<SimDrawGroup>? discard = null)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 }, new SimEnemy { Id = 2, Name = "E2", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.PileAutoPlays = new SimPileAutoPlays(Listed) { FromHand = true };
        state.You.Draw = new SimDrawPile { Rest = rest ?? new(), Discard = discard ?? new() };
        return state;
    }

    private static SimPlay Card(SimAction action) => new()
    {
        Name = "Card", HandCard = 7, HandDelta = -1, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("Card", SimCardType.Skill) { HandId = 7 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { action },
    };

    /// <summary>Havoc's top card (Cascade's: no exhaust), as many as <paramref name="count"/>.</summary>
    private static SimPlay FromTop(int count = 1) => Card(new AutoPlayFromDrawAction(count));

    private static SimMadeAutoPlay Pile(string profile, int target = Who.None) => new(HandId: 0, new[] { profile }, target);

    private static SimState Held(SimState state, params SimMadeAutoPlay[] made) => state.WithMadeAutoPlays(made);

    private static int TotalHp(SimState branch) => branch.Enemy(id: 1)!.Hp + branch.Enemy(id: 2)!.Hp;

    [Fact]
    public void TheTopCardIsTheOneTheGamePlayed()
    {
        // Havoc over a Strike and three Defends: shown, a Strike at either enemy 1/4 and a Defend 3/4; held to the Defend the game played, only its block.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Defend, 3) });
        Assert.Equal(3, SimEngine.Run(board, FromTop()).Branches.Count);
        var outcome = SimEngine.Run(Held(board, Pile("defend")), FromTop());
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(100, TotalHp(branch));
        Assert.Null(branch.MadeAutoPlays); // the end of the turn holds nothing
    }

    [Fact]
    public void ACardAimedAtRandomIsHeldToTheEnemyTheGameAimedItAt()
    {
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Defend, 3) });
        var branch = Assert.Single(ThePlay.Leaves(Held(board, Pile("strike", target: 2)), FromTop()));
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(44, branch.Enemy(id: 2)!.Hp);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ACardNoBranchPlaysIsUnknownNeverLeftOut()
    {
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Defend, 3) });
        var outcome = SimEngine.Run(Held(board, Pile("something else")), FromTop());
        Assert.NotEmpty(outcome.Branches);
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.AutoPlayNotFollowed, branch.Unmodelled));
    }

    [Fact]
    public void ACardThatDoesntPlayIsNoLoggedPlayAndIsPassedOver()
    {
        // Cascade at 2 over a Strike and an Unplayable card: the game logs the Strike alone (the other goes to the discard pile unplayed), in either order.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Unplayable, 1) });
        var played = ThePlay.Leaves(Held(board, Pile("strike", target: 1)), FromTop(count: 2));
        Assert.Equal(1, played.Sum(branch => branch.Weight), precision: 9); // both orders kept (merged: they end the same)
        Assert.All(played, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
            Assert.Equal(1, branch.MadeAutoPlayAt);
        });
    }

    [Fact]
    public void ABranchThatPlayedFewerThanTheGameIsLeftOut()
    {
        // The game played two cards where the play takes one: no branch made them both.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 2) });
        var outcome = SimEngine.Run(Held(board, Pile("strike"), Pile("strike")), FromTop());
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.AutoPlayNotFollowed, branch.Unmodelled));
    }

    [Fact]
    public void TheCardsOfAnUnorderedPileAreFollowedInTheOrderTheGamePlayedThem()
    {
        // The Devil's plays in any order (decision #679) are one branch per set of cards; held, each card in turn as the game played it.
        var plain = Strike with { Key = "plain", FromPile = new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 6, target: 1) } } };
        var defend = Defend with { Key = "plain defend" };
        var board = Board(rest: new() { new SimDrawGroup(plain, 2), new SimDrawGroup(defend, 2) });
        var played = ThePlay.Leaves(Held(board, Pile("plain defend"), Pile("plain", target: 1)), FromTop(count: 2));
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(5, branch.You.Block);
        Assert.Equal(1, branch.You.Draw!.Rest.Single(group => group.Card.Key == "plain").Count);
    }

    [Fact]
    public void ARandomPickOfYourDrawPileIsTheGamesCard()
    {
        // Uproar: one Attack of your draw pile; the game played the Bash at the second enemy.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 2), new SimDrawGroup(Bash, 1) });
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1));
        Assert.Equal(4, SimEngine.Run(board, play).Branches.Count);
        var branch = Assert.Single(ThePlay.Leaves(Held(board, Pile("bash", target: 2)), play));
        Assert.Equal(40, branch.Enemy(id: 2)!.Hp);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ARandomPickEachRoundIsTheGamesCardEachRound()
    {
        // Catastrophe at 2 over a Strike and a Bash: a random card of your draw pile each round; the game played the Strike at the first enemy, then the Bash
        // at the second.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Bash, 1) });
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 2));
        var branch = Assert.Single(ThePlay.Leaves(Held(board, Pile("strike", target: 1), Pile("bash", target: 2)), play));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(40, branch.Enemy(id: 2)!.Hp);
    }

    [Fact]
    public void AShuffledListOfYourDiscardPileIsTheGamesCardsInOrder()
    {
        // Beat Down at 2 over two Strikes and a Bash: the game played the Bash at the first enemy, then a Strike at the second.
        var board = Board(discard: new() { new SimDrawGroup(Strike, 2), new SimDrawGroup(Bash, 1) });
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 2));
        var branch = Assert.Single(ThePlay.Leaves(Held(board, Pile("bash", target: 1), Pile("strike", target: 2)), play));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(40, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(44, branch.Enemy(id: 2)!.Hp);
    }

    [Fact]
    public void ARandomCardOfYourHandIsTheGamesCard()
    {
        // The Fool: one of your Strike (5) and Defend (6); the game played the Defend.
        var board = Board();
        board.You.AutoHand = new()
        {
            new SimHandCard { Id = 5, Name = "StrikeIronclad", IsAttack = true, AutoPlayedBy = Listed, Plays = { Hits(damage: 6, handCard: 5) } },
            new SimHandCard { Id = 6, Name = "DefendIronclad", AutoPlayedBy = Listed, Plays = { Blocks(block: 5, handCard: 6) } },
        };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        var branch = Assert.Single(ThePlay.Leaves(Held(board, new SimMadeAutoPlay(HandId: 6, Array.Empty<string>(), Who.None)), play));
        Assert.Equal(5, branch.You.Block);
        Assert.Equal(100, TotalHp(branch));
    }

    [Fact]
    public void EachListedCardOfYourHandIsHeldInTurn()
    {
        // Cho Chorus: your Strike (5) and Defend (6) in turn, as the game logged them.
        var board = Board();
        board.You.AutoHand = new()
        {
            new SimHandCard { Id = 5, Name = "StrikeIronclad", IsAttack = true, AutoPlayedBy = Listed, Plays = { Hits(damage: 6, handCard: 5) } },
            new SimHandCard { Id = 6, Name = "DefendIronclad", AutoPlayedBy = Listed, Plays = { Blocks(block: 5, handCard: 6) } },
        };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Each, Count: 0));
        var branch = Assert.Single(ThePlay.Leaves(Held(board, new SimMadeAutoPlay(HandId: 5, Array.Empty<string>(), Target: 1), new SimMadeAutoPlay(HandId: 6, Array.Empty<string>(), Who.None)), play));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(44, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(5, branch.You.Block);
    }

    [Fact]
    public void AListedCardOfYourHandWithNoEnemyToHitIsNoLoggedPlayAndIsPassedOver()
    {
        // Cho Chorus over a Strike whose enemy can't be hit and a Defend: CardCmd.AutoPlay, given no target, finds none for the Strike and sends it to the
        // discard pile unplayed (no card play logged, both branches); the game logged the Defend alone.
        var board = Board();
        board.Enemies[0].Hittable = false;
        board.You.AutoHand = new()
        {
            new SimHandCard { Id = 5, Name = "StrikeIronclad", IsAttack = true, AutoPlayedBy = Listed, Plays = { Hits(damage: 6, handCard: 5) } },
            new SimHandCard { Id = 6, Name = "DefendIronclad", AutoPlayedBy = Listed, Plays = { Blocks(block: 5, handCard: 6) } },
        };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Each, Count: 0));
        var branch = Assert.Single(ThePlay.Leaves(Held(board, new SimMadeAutoPlay(HandId: 6, Array.Empty<string>(), Who.None)), play));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(5, branch.You.Block);
        Assert.Equal(100, TotalHp(branch));
        Assert.Equal(1, branch.AutoPlayed);
    }

    [Fact]
    public void ARandomCardOfYourHandWithNoEnemyToHitIsPassedOverInEitherOrder()
    {
        // Two random picks of your hand over the same Strike and Defend, the game's log the Defend alone: the Strike unplayed first or second, each kept.
        var board = Board();
        board.Enemies[0].Hittable = false;
        board.You.AutoHand = new()
        {
            new SimHandCard { Id = 5, Name = "StrikeIronclad", IsAttack = true, AutoPlayedBy = Listed, Plays = { Hits(damage: 6, handCard: 5) } },
            new SimHandCard { Id = 6, Name = "DefendIronclad", AutoPlayedBy = Listed, Plays = { Blocks(block: 5, handCard: 6) } },
        };
        var play = Card(new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 2));
        var played = ThePlay.Leaves(Held(board, new SimMadeAutoPlay(HandId: 6, Array.Empty<string>(), Who.None)), play);
        Assert.Equal(1, played.Sum(branch => branch.Weight), precision: 9);
        Assert.All(played, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(5, branch.You.Block);
        });
    }

    [Fact]
    public void APileCardWithNoEnemyToHitIsNoLoggedPlayAndIsPassedOver()
    {
        // Cascade at 2 over a Strike and a Defend, neither enemy hittable: the Strike goes to the discard pile unplayed; the game logged the Defend alone.
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Defend, 1) });
        board.Enemies[0].Hittable = false;
        board.Enemies[1].Hittable = false;
        var played = ThePlay.Leaves(Held(board, Pile("defend")), FromTop(count: 2));
        Assert.Equal(1, played.Sum(branch => branch.Weight), precision: 9);
        Assert.All(played, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(5, branch.You.Block);
            Assert.Equal(100, TotalHp(branch));
        });
    }

    [Fact]
    public void NothingHeldLeavesTheBranchKeysAsTheyWere()
    {
        var board = Board(rest: new() { new SimDrawGroup(Strike, 1), new SimDrawGroup(Defend, 3) });
        Assert.Same(board, board.WithMadeAutoPlays(Array.Empty<SimMadeAutoPlay>()));
        var held = board.WithMadeAutoPlays(new[] { Pile("defend") });
        Assert.NotEqual(board.Key(), held.Key());
        held.MadeAutoPlays = null;
        Assert.Equal(board.Key(), held.Key());
    }
}
