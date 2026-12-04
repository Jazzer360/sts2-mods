using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A cost in your hand you couldn't see (decision #531, SimHandCard.CostUnknown): the game masks it as 0 (a free power, Brilliant Scarf's free card) and a roll
/// could have changed it unseen (Snecko Oil drunk under Free Attack). What's shown may not depend on it: where a read's passes still mask it (Free Attack
/// unspent), it's what they give; where the mask is lifted (Free Attack spent by the play), the read is unknown, never the cost the game hides.
/// </summary>
public class HiddenHandCostTests
{
    private const string Hidden = "a cost you couldn't see";

    private static SimPlay CardPlay(SimCard card, int handCard, int target, SimAction body) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, TargetId = target, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(card, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Body = { body },
    };

    private static SimHandCard Strike(int id, int cost, string? unknown) => new()
    {
        Id = id, Name = "Strike", IsAttack = true, Cost = 0, LocalCost = cost, CostUnknown = unknown, Card = new SimCard("Strike", SimCardType.Attack),
        Plays = { CardPlay(new SimCard("Strike", SimCardType.Attack), id, target: 1, Attack(baseDamage: 6) with { TargetId = 1 }) },
    };

    private static SimHandCard Defend(int id, int cost) => new()
    {
        Id = id, Name = "Defend", Cost = cost, LocalCost = cost, Card = new SimCard("Defend", SimCardType.Skill),
        Plays = { CardPlay(new SimCard("Defend", SimCardType.Skill), id, target: Who.None, Block(baseBlock: 5)) },
    };

    /// <summary>Free Attack on you, Simpleton to play your cheapest card as your turn ends: a Strike whose cost (3) the mask hides, a Defend of 1.</summary>
    private static SimState Board(string? unknown)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 3;
        state.You.Simpleton = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FreeAttack, 1);
        state.You.AutoHand = new() { Strike(id: 12, cost: 3, unknown), Defend(id: 13, cost: 1) };
        return state;
    }

    private static SimPlay Played(SimCardType type, SimAction? body = null)
    {
        var play = new SimPlay
        {
            Name = "Played", IsAttack = type == SimCardType.Attack, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Played", type), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        if (body != null) play.Body.Add(body);
        return play;
    }

    [Fact]
    public void WhereTheMaskStillHoldsTheHiddenCostIsWhatItGives()
    {
        // A Skill played leaves Free Attack on: the Strike costs 0 whatever it costs, Simpleton's cheapest, known.
        var outcome = SimEngine.Run(Board(Hidden), Played(SimCardType.Skill));
        Assert.False(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.Equal(44, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void WhereThePlayLiftsTheMaskTheReadIsUnknown()
    {
        // An Attack played spends Free Attack: Simpleton then reads the Strike's own cost, which you couldn't see. Unknown with its reason, never the
        // Defend the hidden 3 would make the game pick.
        var outcome = SimEngine.Run(Board(Hidden), Played(SimCardType.Attack));
        Assert.All(outcome.Branches, branch => Assert.Equal(Hidden, branch.Unmodelled));
        // A cost you saw is followed: 3 against 1, the Defend.
        var seen = SimEngine.Run(Board(unknown: null), Played(SimCardType.Attack));
        Assert.False(seen.AnyUnmodelled);
        Assert.All(seen.Branches, branch => Assert.Equal(50, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void ACostSetToANumberIsKnownAgainAndOneAddedToStaysHidden()
    {
        // A play setting every card in your hand to 1 (absolute): known again; one adding 1 to each: still hidden.
        var set = SimEngine.Run(Board(Hidden), Played(SimCardType.Attack, new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Set, Amount: 1)));
        Assert.False(set.AnyUnmodelled);
        var added = SimEngine.Run(Board(Hidden), Played(SimCardType.Attack, new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Add, Amount: 1)));
        Assert.All(added.Branches, branch => Assert.Equal(Hidden, branch.Unmodelled));
    }
}
