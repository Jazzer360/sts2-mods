using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your exhaust pile kept as one record (decision #746, TRACKER "Your exhaust pile's cards kept twice"): its list (SimPlayer.ExhaustCards, decision #745)
/// holds each card as what it is there (its exhausted profile, SimDrawCard.Exhausted: decision #735) and a followed copy's own profile too
/// (SimExhaustedCard.Pile). A copy that leaves the pile, or comes back to it, moves in it as the one card it is, in the pile's order.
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

    /// <summary>
    /// Your exhaust pile read whole (decision #746): a followed copy, its own profile <paramref name="copy"/>, first (what it is there
    /// <paramref name="cards"/>[0]), then the rest.
    /// </summary>
    private static void ExhaustPileListed(SimState state, SimDrawCard copy, params SimDrawCard[] cards)
    {
        state.You.PileAutoPlays = new SimPileAutoPlays(ListedBySource);
        var list = ExhaustList(cards);
        state.You.ExhaustCards = list.With(list.Cards.Select((card, at) => at == 0 ? card with { Pile = copy } : card).ToList());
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
        state.You.Cards = state.You.Cards.Add(CardId.MakeItSo, delta: 1);
        ExhaustPileListed(state, pileProfile, exhaustList);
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
    public void ACopyHavocExhaustedUnplayedBackInYourHandIsUnknown()
    {
        // Havoc's ExhaustOnNextPlay is still on it (decision #825): played from your hand it would exhaust, which your hand doesn't follow.
        var listed = PileProfile(MakeItSo, listed: true);
        var state = MakeItSoBoard(listed, InList(listed), ExhaustedShiv);
        var list = state.You.ExhaustCards!;
        state.You.ExhaustCards = list.With(list.Cards.Select((card, at) => at == 0 ? card with { ExhaustOnNextPlay = true } : card).ToList());
        var after = AfterThirdSkill(state);
        Assert.True(after.Fired.Has(SimKeys.Returned(CardId.MakeItSo.Name)));
        Assert.Equal(SimEngine.ExhaustFlagLeavesThePile, after.Unmodelled);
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
        var copy = player.ExhaustCards!.Cards[0].Pile!;
        if (exhaustsItself)
        {
            var play = copy.PlaysItself!.Plays[0];
            play.Card = play.Card! with { Card = play.Card.Card with { ExhaustsSelf = true } };
            play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1));
        }
        var pileProfile = PileProfile(copy, listed);
        ExhaustPileListed(state, pileProfile, InList(pileProfile), ExhaustedShiv);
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
    public void ACopyHavocExhaustedUnplayedPlaysItselfAndIsExhaustedAgain()
    {
        // Havoc's ExhaustOnNextPlay is still on it as your turn ends (decision #825: Howl from Beyond plays before the flush, which clears it): its play's
        // result location reads it, exhausting it again, and clears it. Without it, it goes to your discard pile (ACopyThatPlaysItselfFromYourExhaustPileLeavesItsList).
        var state = HowlBoard(listed: true);
        var list = state.You.ExhaustCards!;
        state.You.ExhaustCards = list.With(list.Cards.Select((card, at) => at == 0 ? card with { ExhaustOnNextPlay = true } : card).ToList());
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(40, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(2, branch.You.ExhaustPile);
        Assert.Equal(new[] { "shiv", InList(state.You.ExhaustCards.Cards[0].Pile!).Key }, ListKeys(branch));
        Assert.All(branch.You.ExhaustCards!.Cards, card => Assert.False(card.ExhaustOnNextPlay));
    }

    [Fact]
    public void ACopyThatPlaysItselfAndExhaustsGoesBackToTheListsEndAsItIsThere()
    {
        // Its play exhausts it: it's back in your exhaust pile at its end, after the Shiv, as what it is there (its exhausted profile), never its pile profile.
        var state = HowlBoard(listed: true, exhaustsItself: true);
        var pileProfile = state.You.ExhaustCards!.Cards[0].Pile!;
        var exhausted = InList(pileProfile);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(2, branch.You.ExhaustPile);
        Assert.Equal(new[] { "shiv", exhausted.Key }, ListKeys(branch));
        // Still a copy followed there, its own profile (decision #746).
        Assert.Equal(pileProfile, branch.You.ExhaustCards!.Cards[1].Pile);
        Assert.Null(branch.You.Copies);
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
        // It lands in your discard pile as its profile there (decision #746), not as what it was in your exhaust pile.
        Assert.Contains(branch.You.Draw!.Discard, group => group.Card.Key == listed.Key);
    }

    [Fact]
    public void AStartStateWrittenWithYourExhaustPilesCopiesApartReadsThemIntoItsList()
    {
        // Before decision #746 a start state held them in SimPlayer.Copies: a replay case written then loads them into the pile's list, and it round-trips.
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(Enemy(id: 0, hp: 50));
        GiveHowl(state, Who.You, damage: 10);
        var held = state.You.ExhaustCards!.Cards[0].Pile!;
        state.You.ExhaustCards = null;
        state.You.Copies = new List<SimFollowedCopy> { new(held, SimCopyPile.Exhaust) };
        var json = System.Text.Json.JsonSerializer.Serialize(state, SimJson.Options);
        var read = System.Text.Json.JsonSerializer.Deserialize<SimState>(json, SimJson.Options)!;
        Assert.Null(read.You.Copies);
        Assert.Equal(held.Key, Assert.Single(read.You.ExhaustCards!.Cards).Pile!.Key);
        Assert.False(read.You.ExhaustCards.Whole);
        var again = System.Text.Json.JsonSerializer.Deserialize<SimState>(System.Text.Json.JsonSerializer.Serialize(read, SimJson.Options), SimJson.Options)!;
        Assert.Equal(held.Key, Assert.Single(again.You.ExhaustCards!.Cards).Pile!.Key);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CardsThatWentIntoYourExhaustPileTogetherInAnOrderNotHeldAreListedOnlyWhereAlike(bool alike)
    {
        // A whole hand exhausted (a copy among them, decision #746): they joined the list's end in an order not held. An auto-play of the pile plays them in
        // the pile's order, so where the ones it lists differ, which plays first isn't known.
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(Enemy(id: 0, hp: 50));
        state.You.HandCount = 5;
        state.You.Draw = new SimDrawPile();
        state.You.PileAutoPlays = new SimPileAutoPlays(ListedBySource);
        var second = alike ? ExhaustedShiv : new SimDrawCard("strike") { AutoPlayedBy = ListedBySource };
        var list = ExhaustList(ExhaustedShiv, second);
        state.You.ExhaustCards = list.With(new[] { list.Cards[0], list.Cards[1] with { AfterUnordered = true } });
        state.You.ExhaustPile = 2;
        var eidolon = new SimPlay
        {
            Name = "Eidolon", HandCard = 4, HandDelta = -1, TargetId = Who.None,
            Card = new SimCardPlay(new SimCard("Eidolon", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AutoPlayCardsAction(Source, SimPile.Exhaust, AutoPlayWay.Each, Count: 0) },
        };
        var outcome = SimEngine.Run(state, eidolon);
        Assert.Equal(!alike, outcome.UnmodelledReasons.Any(reason => reason.Contains("in an order not held, differ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A card taken out of the list (SimExhaustList.Without: an auto-play of the pile's, a copy leaving it) from cards that went there together in an order not
    /// held: the card after it is first of what's left of that group only where the one taken was its first; taken from the group's middle, the cards around
    /// it are still in an order not held; a card that went there on its own after the group stays as it was.
    /// </summary>
    [Fact]
    public void ACardTakenFromCardsInAnOrderNotHeldLeavesTheRestUnorderedButAtTheGroupsFirst()
    {
        var shiv = new SimDrawCard("shiv");
        var strike = new SimDrawCard("strike");
        var defend = new SimDrawCard("defend");
        var list = new SimExhaustList(new[] { new SimExhaustedCard(shiv), new SimExhaustedCard(strike) { AfterUnordered = true }, new SimExhaustedCard(defend) { AfterUnordered = true } });
        bool[] Unordered(SimExhaustList left) => left.Cards.Select(card => card.AfterUnordered).ToArray();
        // The group's first taken: the Strike is first of the two left, the Defend still after it in an order not held.
        Assert.Equal(new[] { false, true }, Unordered(list.Without(at: 0)));
        // Its middle taken: the Defend is still in an order not held with the Shiv.
        Assert.Equal(new[] { false, true }, Unordered(list.Without(at: 1)));
        // A card that went there on its own after the group: taking the group's last card changes nothing about it.
        var alone = list.With(new[] { list.Cards[0], list.Cards[1], new SimExhaustedCard(defend) });
        Assert.Equal(new[] { false, false }, Unordered(alone.Without(at: 1)));
    }
}
