using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// UnmovablePower.ModifyBlockMultiplicative (v0.114.0): its owner's block from cards doubles while their card plays this turn that gained block,
/// other than the play in progress, are fewer than its amount. The plays are counted once each (DistinctBy the BlockGainedEntry's CardPlay), so a
/// card gaining block twice is one play; main counts each gain. Read from its code (decision #457): the fight's log's question, which the board seeds
/// as the adapter does (the board's own read model's questions, none happened yet).
/// </summary>
public class UnmovableTests
{
    /// <summary>The questions Unmovable's code asks of the fight's log (none where it isn't read from its code).</summary>
    private static HistoryQuery[] Questions() => SimModels.Get(PowerId.Unmovable.Name) is ReadModel read
        ? read.Spec.Values().OfType<HookHistory>().Select(history => history.Query).Distinct().ToArray()
        : Array.Empty<HistoryQuery>();

    private static SimState Unmovable(int amount)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100) }, History = Questions() };
        state.You.Powers = state.You.Powers.With(PowerId.Unmovable, amount);
        return state;
    }

    [Fact]
    public void BothGainsOfTheFirstPlayDouble()
    {
        // The play in progress never counts itself: its second gain doubles too.
        var after = After(Unmovable(amount: 1), Play(Card("Twice", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 3), Block(baseBlock: 4))).Single();
        Assert.Equal(14, after.You.Block);
    }

    [Fact]
    public void APlayThatGainedBlockTwiceCountsOnce()
    {
        // Amount 2: the first play's two gains are one earlier play, so the second play still doubles.
        var state = Unmovable(amount: 2);
        var first = After(state, Play(Card("Twice", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 3), Block(baseBlock: 4))).Single();
        Assert.Equal(14, first.You.Block);
        var second = After(first, Play(Card("Defend", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 5))).Single();
        Assert.Equal(24, second.You.Block);
        // A third play: two earlier plays reach its amount, so no double.
        var third = After(second, Play(Card("Defend", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 5))).Single();
        Assert.Equal(29, third.You.Block);
        Assert.Null(third.Unmodelled);
    }

    [Fact]
    public void ATeammatesPlaysCountForTheirUnmovable()
    {
        // e.CardPlay.Player.Creature == base.Owner: a teammate's Unmovable counts their own plays that gained block. Amount 1: their first Defend
        // doubles, their second doesn't.
        var state = Unmovable(amount: 0);
        state.You.Powers = PowerSet.Empty;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3 });
        var teammate = Who.Teammate(teammateIndex: 0);
        state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Unmovable, amount: 1);
        SimScript Defend() => new()
        {
            Name = "Defend",
            Actions = { new CardPlayAction(new SimCardPlay(Card("Defend", SimCardType.Skill), teammate, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false), new SimAction[] { Block(baseBlock: 5) with { To = teammate } }) },
        };
        var first = After(state, Defend()).Single();
        Assert.Equal(10, first.Teammates[0].Block);
        var second = After(first, Defend()).Single();
        Assert.Equal(15, second.Teammates[0].Block);
    }

    [Fact]
    public void EachGainCountsWhereThePlaysArentCountedOnce()
    {
        // Main's question (no DistinctBy): each block gain of the owner's card plays counts, the play in progress's left out of its own question. Beta's
        // counts the play once.
        var eachGain = new HistoryQuery(HistoryKind.BlockGained, HistoryScope.ThisTurn, HistoryWhose.OwnersPlay) { Details = HistoryDetail.CardOrMove, ExceptThisPlay = true };
        var eachPlay = eachGain with { PerCardPlay = true };
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100) }, History = new[] { eachGain, eachPlay } };
        var after = After(state, Play(Card("Twice", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 3), Block(baseBlock: 4), Block(baseBlock: 2) with { Props = SimProps.Unpowered })).Single();
        Assert.Equal(2, SimEngine.HistoryCount(after, Who.You, eachGain));
        Assert.Equal(1, SimEngine.HistoryCount(after, Who.You, eachPlay));
    }
}
