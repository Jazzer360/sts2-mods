using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card made into a hand an end-of-turn pick takes from (Stampede, Simpleton: SimPlayer.AutoHand) joins it as the card its read profile is
/// (SimPlayer.MadeCards, decision #591): one a pick can take is among the picks' cards with its own play, one no pick takes changes nothing they choose
/// from, and one not followed (no profile, no play built, a card you may skip taking) leaves the picks unknown, as every made card did before.
/// </summary>
public class MadeCardAutoHandTests
{
    private const string Unknown = "an end-of-turn auto-play from a hand that changed in a way not simulated";

    private static SimPlay StrikePlay(int handCard) => new()
    {
        Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = 6 }, Hits = 1, HandCard = handCard, HandDelta = -1,
    };

    /// <summary>The made Attack as the adapter builds it: its play from your hand as itself (the canonical card's id, rewritten for each copy made).</summary>
    private static SimDrawCard MadeAttack(bool withPlay = true) => new("made attack")
    {
        Type = SimCardType.Attack, Pickable = true,
        Auto = withPlay ? new SimHandCard { Id = 77, Name = "Strike", IsAttack = true, Cost = 1, Plays = { StrikePlay(handCard: 77) } } : null,
    };

    private static SimDrawCard MadeSkill() => new("made skill") { Type = SimCardType.Skill };

    private static SimState StampedeBoard(int enemyHp, SimDrawCard made, params SimHandCard[] hand)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = enemyHp, Hits = new() { 5 } } } };
        state.You.Hp = 50;
        state.You.HandCount = hand.Length + 1;
        state.You.Stampede = 1;
        state.You.AutoHand = hand.ToList();
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = made };
        return state;
    }

    private static SimScript Making(int count = 1, bool youMaySkip = false) => Play(Card("Maker", SimCardType.Skill), target: Who.None, plays: 1,
        new CardEventAction(CardEvent.Generated, Count: count) { Indirect = true, JoinsHand = true, MadeCard = "Made", YouMaySkip = youMaySkip });

    [Fact]
    public void AnAttackMadeIntoYourHandIsTheOneStampedePlays()
    {
        // A Skill that makes an Attack (6 damage) into a hand with no other Attack, Stampede 1: it plays the made Attack as your turn ends, and the enemy of 6
        // dies in every outcome. Before: the hand had changed in a way not simulated, the pick unknown.
        var outcome = SimEngine.Run(StampedeBoard(enemyHp: 6, MadeAttack()), Making());
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.DeadInAll(enemyId: 1));
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void EachCardMadeIsACardOfItsOwn()
    {
        // Two made, Stampede 2: each pick takes one, each its own card (the second isn't the first played again), 12 damage to the enemy of 12.
        var state = StampedeBoard(enemyHp: 12, MadeAttack());
        state.You.Stampede = 2;
        var outcome = SimEngine.Run(state, Making(count: 2));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.DeadInAll(enemyId: 1));
        Assert.All(outcome.Branches, branch => Assert.Equal(2, branch.AutoPlayed));
    }

    [Fact]
    public void ACardMadeThatNoPickTakesChangesNothingItChoosesFrom()
    {
        // A Skill made, a Strike in hand: Stampede picks among Attacks only, so it's still the Strike, known.
        var strike = new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { StrikePlay(handCard: 11) } };
        var outcome = SimEngine.Run(StampedeBoard(enemyHp: 6, MadeSkill(), strike), Making());
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.DeadInAll(enemyId: 1));
    }

    [Fact]
    public void ACardMadeThatIsNotFollowedLeavesThePickUnknown()
    {
        // No play built for a card a pick could take, a card you may skip taking (whether it's there is your later decision), or no profile at all: unknown.
        Assert.Contains(Unknown, SimEngine.Run(StampedeBoard(enemyHp: 6, MadeAttack(withPlay: false)), Making()).UnmodelledReasons);
        Assert.Contains(Unknown, SimEngine.Run(StampedeBoard(enemyHp: 6, MadeAttack()), Making(youMaySkip: true)).UnmodelledReasons);
        var unread = StampedeBoard(enemyHp: 6, MadeAttack());
        unread.You.MadeCards = null;
        Assert.Contains(Unknown, SimEngine.Run(unread, Making()).UnmodelledReasons);
    }
}
