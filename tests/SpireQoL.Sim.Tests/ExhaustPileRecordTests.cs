using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your exhaust pile's two records kept as one pile (round 196's findings, TRACKER "Your exhaust pile's cards kept twice"): the followed copies there
/// (SimPlayer.Copies, decision #549) hold each card's pile profile, and the list an auto-play of that pile reads (SimPileAutoPlays.ExhaustCards, decision
/// #360) holds what it is there (its exhausted profile, SimDrawCard.Exhausted: decision #735). A copy that leaves the pile, or comes back to it, moves in both
/// as the one card it is: found in the list by its exhausted profile, put back as that profile, in the pile's order.
/// </summary>
public class ExhaustPileRecordTests
{
    private const string Source = "Card#0";
    private static readonly IReadOnlyList<string> ListedBySource = new[] { Source };

    /// <summary>A Shiv as it is in your exhaust pile, listed by the pile's auto-play (Knife Trap's Shivs).</summary>
    private static readonly SimDrawCard ExhaustedShiv = new("shiv") { AutoPlayedBy = ListedBySource };

    /// <summary>
    /// A copy (<paramref name="copy"/>) as the adapter profiles it while a card of yours auto-plays your exhaust pile's cards: its pile profile, carrying
    /// what it is there; listed there (an Ethereal one Eidolon plays) or the one unlisted profile.
    /// </summary>
    private static SimDrawCard PileProfile(SimDrawCard copy, bool listed) => listed
        ? copy with { Key = copy.Key + "|exhausted " + copy.Key + "/exhausted", Exhausted = Exhausted(copy) }
        : copy with { Exhausted = SimDrawCard.UnlistedExhausted };

    /// <summary>What a listed copy is in your exhaust pile (Profile(card, exhausted: true)): its own key there, listed by the pile's auto-play.</summary>
    private static SimDrawCard Exhausted(SimDrawCard copy) => copy with { Key = copy.Key + "/exhausted", AutoPlayedBy = ListedBySource };

    /// <summary>What <paramref name="pileProfile"/> is in the exhaust pile's list.</summary>
    private static SimDrawCard InList(SimDrawCard pileProfile) => pileProfile.Exhausted!;

    private static void ExhaustPileListed(SimState state, params SimDrawCard[] cards)
    {
        state.You.PileAutoPlays = new SimPileAutoPlays(ListedBySource);
        state.You.ExhaustCards = ExhaustList(cards);
        state.You.ExhaustPile = cards.Length;
    }

    private static IEnumerable<string> ListKeys(SimState branch) => ListedCards(branch.You).Select(card => card.Key);

    // Make It So (decision #549): each copy outside your hand comes back to it when your Skills finished this turn reach a multiple of 3.

    private static SimState MakeItSoBoard(SimDrawCard pileProfile, params SimDrawCard[] exhaustList)
    {
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(Enemy(id: 0, hp: 50));
        state.You.HandCount = 5;
        state.You.Energy = 3;
        state.You.Turn = state.You.Turn.With(SimKeys.Plays(PlayStage.Started), 2).With(SimKeys.Plays(PlayStage.Finished), 2)
            .With(SimKeys.Plays(PlayStage.Started, SimCardType.Skill), 2).With(SimKeys.Plays(PlayStage.Finished, SimCardType.Skill), 2);
        state.You.Draw = new SimDrawPile();
        state.You.Copies = new List<SimFollowedCopy> { new(pileProfile, SimCopyPile.Exhaust) };
        state.You.Cards = state.You.Cards.Add(CardId.MakeItSo, delta: 1);
        ExhaustPileListed(state, exhaustList);
        return state;
    }

    private static SimPlay ThirdSkill() => new()
    {
        Name = "Defend", HandCard = 7, HandDelta = -1, TargetId = Who.None, PileProfile = new SimDrawCard("plain"),
        Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill) { Energy = 1 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    private static SimState AfterThirdSkill(SimState state)
    {
        SimEngine.RunScriptTo(state.Clone(), SimScript.Of(ThirdSkill()), out var branches, out _);
        return Assert.Single(branches);
    }

    private static SimDrawCard MakeItSo => new(CardId.MakeItSo.Name) { Listens = CardId.MakeItSo.Name };

    [Fact]
    public void ACopyBackInYourHandFromYourExhaustPileLeavesItsList()
    {
        // An Ethereal Make It So Eidolon would play, then a Shiv: Make It So comes back to your hand, and the list is the Shiv alone, as the pile is.
        // Before: the copy was looked for in the list by its pile profile and not found, so the list kept it, a card ahead of the pile's count.
        var listed = PileProfile(MakeItSo, listed: true);
        var after = AfterThirdSkill(MakeItSoBoard(listed, InList(listed), ExhaustedShiv));
        Assert.True(after.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(1, after.You.ExhaustPile);
        Assert.Equal(new[] { "shiv" }, ListKeys(after));
        Assert.Null(after.Unmodelled);
    }

    [Fact]
    public void ACopyNoAutoPlayOfTheExhaustPileListsLeavesItsListToo()
    {
        // Knife Trap's Shivs: Make It So isn't listed there, so it's the one unlisted profile in the list; it leaves it all the same.
        var unlisted = PileProfile(MakeItSo, listed: false);
        var after = AfterThirdSkill(MakeItSoBoard(unlisted, SimDrawCard.UnlistedExhausted, ExhaustedShiv));
        Assert.Equal(1, after.You.ExhaustPile);
        Assert.Equal(new[] { "shiv" }, ListKeys(after));
    }

    // Howl from Beyond (decision #553): each copy in your exhaust pile plays itself as your turn ends.

    private static SimState HowlBoard(bool listed, bool exhaustsItself = false)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new List<int> { 5 } } } };
        state.You.HandCount = 3;
        state.You.Draw = new SimDrawPile();
        GiveHowl(state, Who.You, damage: 10);
        var player = state.MutablePlayer(Who.You);
        var copy = player.Copies![0].Card;
        if (exhaustsItself)
        {
            var play = copy.PlaysItself!.Plays[0];
            play.Card = play.Card! with { Card = play.Card.Card with { ExhaustsSelf = true } };
            play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1));
        }
        var pileProfile = PileProfile(copy, listed);
        player.Copies = new List<SimFollowedCopy> { new(pileProfile, SimCopyPile.Exhaust) };
        ExhaustPileListed(state, InList(pileProfile), ExhaustedShiv);
        return state;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACopyThatPlaysItselfFromYourExhaustPileLeavesItsList(bool listed)
    {
        // It plays and goes to your discard pile: the list is the Shiv alone. Before: it stayed in the list, ahead of the pile's count, so a later play of
        // that pile's cards was unknown.
        var branch = Assert.Single(SimEngine.Run(HowlBoard(listed)).Branches);
        Assert.Equal(40, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(new[] { "shiv" }, ListKeys(branch));
    }

    [Fact]
    public void ACopyThatPlaysItselfAndExhaustsGoesBackToTheListsEndAsItIsThere()
    {
        // Its play exhausts it: it's back in your exhaust pile at its end, after the Shiv, as what it is there (its exhausted profile), never its pile profile.
        var state = HowlBoard(listed: true, exhaustsItself: true);
        var exhausted = InList(state.You.Copies![0].Card);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(2, branch.You.ExhaustPile);
        Assert.Equal(new[] { "shiv", exhausted.Key }, ListKeys(branch));
        Assert.Equal(SimCopyPile.Exhaust, Assert.Single(branch.You.Copies!).Pile);
    }

    [Fact]
    public void ACopyTheExhaustPilesAutoPlayPlaysLeavesThePileOnce()
    {
        // Eidolon plays an Ethereal copy of Make It So from your exhaust pile (its exhausted profile, from the list): the copy held there leaves it as it's
        // played, so it's in your discard pile after, not also still in your exhaust pile. Before: the copy wasn't found there by that profile and stayed.
        var listed = PileProfile(MakeItSo, listed: true);
        var exhausted = InList(listed) with
        {
            FromPile = new SimHandCard
            {
                Name = CardId.MakeItSo.Name,
                Plays =
                {
                    new SimPlay
                    {
                        Name = CardId.MakeItSo.Name, AutoPlay = true, HandDelta = 0, TargetId = Who.None,
                        Card = new SimCardPlay(new SimCard(CardId.MakeItSo.Name, SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                    },
                },
            },
        };
        var state = MakeItSoBoard(listed with { Exhausted = exhausted }, exhausted);
        state.You.Turn = NamedCounts.Empty;
        var eidolon = new SimPlay
        {
            Name = "Eidolon", HandCard = 7, HandDelta = -1, TargetId = Who.None,
            Card = new SimCardPlay(new SimCard("Eidolon", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AutoPlayCardsAction(Source, SimPile.Exhaust, AutoPlayWay.Each, Count: 0) },
        };
        var branch = Assert.Single(SimEngine.Run(state, eidolon).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.You.ExhaustPile);
        Assert.Empty(ListKeys(branch));
        Assert.DoesNotContain(branch.You.Copies ?? Array.Empty<SimFollowedCopy>(), copy => copy.Pile == SimCopyPile.Exhaust);
    }
}
