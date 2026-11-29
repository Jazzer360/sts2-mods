using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a listener sees of a card your pick took (decision #444): each way of picking to discard or exhaust (decision #441) tells its card events about its
/// own card (SimState.EventCard), as its profile has it: its type where a listener on the board reads it (Burning Sticks' AfterCardExhausted copies
/// your first Skill exhausted), its class never (a profile isn't a class: a test of it is unknown), and a type the profile doesn't carry unknown too.
/// </summary>
public class PickEventCardTests
{
    private static readonly SimDrawCard Attack = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard Skill = new("skill") { Type = SimCardType.Skill };

    /// <summary>Burning Sticks unused this fight, your hand <paramref name="handCount"/> cards beside the card played, three plain cards to draw.</summary>
    private static SimState Board(int handCount)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1 + handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        return state;
    }

    /// <summary>A card of <paramref name="type"/> that exhausts one card you pick from your hand (Burning Pact's, True Grit+'s body).</summary>
    private static SimPlay ExhaustsOne(SimCardType type, params SimDrawGroup[] hand) => new()
    {
        Name = "Picker", HandCard = 7, HandDelta = -1, IsAttack = type == SimCardType.Attack,
        Card = new SimCardPlay(new SimCard("Picker", type), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = hand } },
    };

    [Fact]
    public void BurningSticksCopiesTheSkillYouPickNotTheAttack()
    {
        // A Skill that exhausts an Attack or a Skill of your hand: Burning Sticks copies the Skill exhausted, so it fires in one way of picking, not every
        // (before: the exhausted card was taken as the card played, a Skill, and it fired whatever you picked).
        var outcome = SimEngine.Run(Board(handCount: 2), ExhaustsOne(SimCardType.Skill, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Skill, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
        Assert.False(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void AnAttackThatExhaustsYourOnlySkillSetsBurningSticksOff()
    {
        // An Attack that exhausts the one Skill of your hand: Burning Sticks fires (before: taken as the card played, an Attack, it never did).
        var outcome = SimEngine.Run(Board(handCount: 1), ExhaustsOne(SimCardType.Attack, new SimDrawGroup(Skill, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ATypeThePickedCardsProfileDoesntCarryIsUnknown()
    {
        // The hand's cards read without their type (a board where nothing was seen to read it): Burning Sticks' test of the type is unknown, never the
        // card played's.
        var state = Board(handCount: 1);
        state.You.Fading = 1;
        var outcome = SimEngine.Run(state, ExhaustsOne(SimCardType.Skill, new SimDrawGroup(new SimDrawCard("ethereal") { Fading = true }, Count: 1)));
        Assert.Contains(ReadModel.PickedTypeUnread, outcome.UnmodelledReasons);
    }
}
