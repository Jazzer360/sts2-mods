using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An Ethereal copy a hook makes into your hand (MakeCopyStep: Music Box's, Juggling's, Burning Sticks') joins the hand's Ethereal cards as the card it
/// copies, its type kept where the hand's Ethereal types are (SimPlayer.FadingTypes, decision #445): what hears it exhausted as your turn ends knows
/// what it is (a clone is its card's type, CardModel.CreateClone on both branches).
/// </summary>
public class CopyTypeTests
{
    /// <summary>You at 50 with Music Box and Burning Sticks unused, the hand's Ethereal types kept (Burning Sticks tests the type of a card exhausted).</summary>
    private static SimState MusicBoxAndBurningSticks()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1;
        state.You.FadingTypes = Array.Empty<SimCardType>();
        state.You.Relics = state.You.Relics.With(RelicId.MusicBox, amount: 0, data: 0).With(RelicId.BurningSticks, amount: 0, data: 1);
        return state;
    }

    private static SimPlay AnAttack() => new()
    {
        Name = "Attack", HandCard = 1, HandDelta = -1, IsAttack = true, TargetId = 0,
        Card = new SimCardPlay(new SimCard("Attack", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6m, SimProps.Move)) },
    };

    [Fact]
    public void MusicBoxsEtherealCopyJoinsAsAnAttack()
    {
        var branch = Assert.Single(ThePlay.Leaves(MusicBoxAndBurningSticks(), AnAttack()));
        Assert.Equal(1, branch.You.Fading);
        Assert.Equal(new[] { SimCardType.Attack }, branch.You.FadingTypes);
    }

    [Fact]
    public void BurningSticksKnowsTheCopyExhaustedAsYourTurnEndsIsntASkill()
    {
        // The copy exhausts as your turn ends; Burning Sticks copies a Skill only, so nothing more, and the outcome is known (it was unknown: a card of
        // no known type exhausted).
        var branch = Assert.Single(SimEngine.Run(MusicBoxAndBurningSticks(), AnAttack()).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.You.Relics.DataOf(RelicId.BurningSticks));
    }
}
