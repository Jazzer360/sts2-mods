using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An auto-play of several cards off the top of your draw pile (Cascade, The Devil, Distilled Chaos; decompile v0.115.0: CardPileCmd.AutoPlayFromDrawPile,
/// the same on main) takes every one of them into the play pile first, the discard pile shuffled in where the draw pile runs out on the way, and only then
/// plays them: a card it played isn't there to be shuffled back and played again, and what a played card draws comes from under the ones taken.
/// </summary>
public class AutoPlayTakesFirstTests
{
    private static SimDrawCard Pile(string name, params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = name, AutoPlay = true, HandDelta = 0, TargetId = Who.None,
            Card = new SimCardPlay(new SimCard(name, SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        };
        play.Body.AddRange(body);
        return new SimDrawCard(name) { FromPile = new SimHandCard { Name = name, Plays = { play } } };
    }

    private static readonly SimDrawCard Defend = Pile("defend", new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
    private static readonly SimDrawCard Shrug = Pile("shrug", new GainBlockAction(Times: 1, Base: 8, SimProps.Move), new CardEventAction(CardEvent.Drawn, Count: 1));
    private static readonly SimDrawCard Backflip = Pile("backflip", new CardEventAction(CardEvent.Drawn, Count: 2));
    private static readonly SimDrawCard Soot = Pile("soot");

    private static SimState You(List<SimDrawGroup> rest, List<SimDrawGroup>? discard = null, params SimDrawCard[] top)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 3;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Top = top.ToList(), Rest = rest, Discard = discard ?? new() };
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { [CardId.Soot.Name] = Soot };
        return state;
    }

    private static SimPlay Cascade(int count) => new()
    {
        Name = "Cascade", HandCard = 7, HandDelta = -1, PileProfile = new SimDrawCard("cascade"),
        Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AutoPlayFromDrawAction(count) },
    };

    [Fact]
    public void ACardItPlayedIsntShuffledBackAndPlayedAgain()
    {
        // One card in the draw pile, one in the discard pile, three to play: both are taken, then both piles are empty, so two are played.
        var branch = Assert.Single(ThePlay.Leaves(You(new() { new SimDrawGroup(Defend, 1) }, new() { new SimDrawGroup(Shrug, 1) }), Cascade(count: 3)));
        Assert.Equal(2, branch.AutoPlayed);
        // The Shrug It Off drew the Defend, played before it and in the discard pile by then, or nothing where it was played first... the Defend is always
        // first here: it was the draw pile's only card.
        Assert.Equal(5 + 8, branch.You.Block);
        Assert.Equal(2 + 1, branch.You.HandCount);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void WhatAPlayedCardDrawsIsUnderTheCardsTaken()
    {
        var branch = Assert.Single(ThePlay.Leaves(You(new(), top: new[] { Shrug, Defend, Soot }), Cascade(count: 2)));
        Assert.Equal(8 + 5, branch.You.Block); // the Defend was taken with it, and is played; the Soot is what it drew
        Assert.Equal(0, branch.You.Draw!.Count);
        Assert.Equal(new[] { "cascade", "defend", "shrug" }, branch.You.Draw.Discard.Select(group => group.Card.Key).OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public void ADrawPastTheCardsTakenShufflesTheDiscardPileIn()
    {
        // Both of the draw pile's cards are taken: the Shrug It Off draws from the discard pile, never the Defend taken with it unless that was played first.
        var state = You(new() { new SimDrawGroup(Shrug, 1), new SimDrawGroup(Defend, 1) }, new() { new SimDrawGroup(Soot, 1) });
        var branches = ThePlay.Leaves(state, Cascade(count: 2));
        Assert.All(branches, branch => Assert.Equal(8 + 5, branch.You.Block));
        Assert.All(branches, branch => Assert.Equal(2, branch.AutoPlayed));
        Assert.Equal(1, branches.Sum(branch => branch.Weight), precision: 9);
    }

    /// <summary>What a branch holds at the end, as a perfect memory would tell two of them apart: its piles by what's in them, not by what's known of their order.</summary>
    private static string Ends(SimState branch)
    {
        var pile = branch.You.Draw!;
        var draw = pile.Top.Concat(pile.Rest.SelectMany(group => Enumerable.Repeat(group.Card, group.Count))).Select(card => card.Key).OrderBy(key => key, StringComparer.Ordinal);
        var discard = pile.Discard.SelectMany(group => Enumerable.Repeat(group.Card.Key, group.Count)).OrderBy(key => key, StringComparer.Ordinal);
        return $"{branch.You.Block} block, {branch.You.HandCount} in hand, {branch.AutoPlayed} played, {branch.Enemies[0].Hp} HP, draw {string.Join(",", draw)}, discard {string.Join(",", discard)}, {branch.Unmodelled}";
    }

    private static Dictionary<string, double> Chances(IEnumerable<SimState> branches, double share = 1)
    {
        var chances = new Dictionary<string, double>();
        foreach (var branch in branches) chances[Ends(branch)] = chances.GetValueOrDefault(Ends(branch)) + branch.Weight * share;
        return chances;
    }

    private static IEnumerable<List<SimDrawCard>> Orders(List<SimDrawCard> cards)
    {
        if (cards.Count == 0) yield return new();
        for (var i = 0; i < cards.Count; i++)
        {
            var others = cards.ToList();
            others.RemoveAt(i);
            foreach (var order in Orders(others)) yield return order.Prepend(cards[i]).ToList();
        }
    }

    /// <summary>A Strike at an enemy with Personal Hive: a card made into your draw pile at a random spot as it's hit, so the pile isn't only drawn from.</summary>
    private static readonly SimDrawCard IntoHive = new("strike")
    {
        FromPile = new SimHandCard
        {
            Name = "strike", IsAttack = true,
            Plays =
            {
                new SimPlay
                {
                    Name = "strike", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = 1,
                    Card = new SimCardPlay(new SimCard("strike", SimCardType.Attack), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                    Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6m, SimProps.Move)) },
                },
            },
        },
    };

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(7, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void APileInAnUnknownOrderIsEveryOrderOfIt(int count, bool hive)
    {
        // The chances over a pile whose order isn't known are the average over each order it could be in, each known card by card.
        var cards = new List<SimDrawCard> { Shrug, Defend, Defend, Backflip, hive ? IntoHive : Soot };
        SimState Board(List<SimDrawGroup> rest, params SimDrawCard[] top)
        {
            var state = You(rest, new() { new SimDrawGroup(Soot, 1), new SimDrawGroup(Shrug, 1) }, top);
            if (!hive) return state;
            state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.PersonalHive, amount: 1);
            state.You.MadeCards = new Dictionary<string, SimDrawCard> { [CardId.Dazed.Name] = Soot };
            return state;
        }
        var groups = cards.GroupBy(card => card.Key).Select(same => new SimDrawGroup(same.First(), same.Count())).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
        var actual = Chances(ThePlay.Leaves(Board(groups), Cascade(count)));

        var expected = new Dictionary<string, double>();
        var orders = Orders(cards).ToList();
        foreach (var order in orders)
            foreach (var (end, chance) in Chances(ThePlay.Leaves(Board(new(), order.ToArray()), Cascade(count)), share: 1.0 / orders.Count))
                expected[end] = expected.GetValueOrDefault(end) + chance;

        Assert.Equal(expected.Keys.OrderBy(end => end, StringComparer.Ordinal), actual.Keys.OrderBy(end => end, StringComparer.Ordinal));
        foreach (var (end, chance) in expected) Assert.True(Math.Abs(chance - actual[end]) < 1e-9, $"{end}: {actual[end]} instead of {chance}");
    }
}
