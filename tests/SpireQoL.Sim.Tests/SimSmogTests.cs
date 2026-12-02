using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Smoggy read from its code (decision #475, decompile v0.114.0 SmoggyPower): each Skill its owner plays afflicts their Skills with none with Smog (a
/// loop over PlayerCombatState.AllCards), and its ShouldPlay keeps a Smog card of theirs from auto-playing (CardCmd.AutoPlay: to its result pile
/// unplayed) until their turn ends (AfterSideTurnEnd takes Smog off). Their own plays are read live (the game greys a Smog card out).
/// </summary>
public class SimSmogTests
{
    private static SimPlay Blocks(int block, SimAffliction affliction = SimAffliction.None) => new()
    {
        Name = "DefendIronclad", AutoPlay = true, HandDelta = 0, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill) { Affliction = affliction }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new GainBlockAction(Times: 1, block, SimProps.Move) },
    };

    private static SimPlay Hits(int damage) => new()
    {
        Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = 1,
        Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack), Who.You, 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = damage }, Fixed = true }) },
    };

    /// <summary>Your draw pile with one card on it, Smoggy on you or not.</summary>
    private static SimState You(SimHandCard top, bool smoggy = true)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "Living Fog", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(new SimDrawCard("top") { FromPile = top }, 1) } };
        if (smoggy) state.You.Powers = state.You.Powers.With(PowerId.Smoggy, amount: 1);
        return state;
    }

    /// <summary>A Skill of yours from your hand that does nothing more.</summary>
    private static SimPlay Skill() => new()
    {
        Name = "Skill", HandCard = 6, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Skill", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    /// <summary>Cascade at 1: an Attack of yours from your hand that plays the top card of your draw pile.</summary>
    private static SimPlay Cascade() => new()
    {
        Name = "Cascade", HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Attack), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AutoPlayFromDrawAction(1) },
    };

    private static SimState After(SimState state, params SimPlay[] plays)
    {
        var script = new SimScript { Name = "plays" };
        foreach (var play in plays) script.Actions.AddRange(SimScript.Of(play).Actions);
        SimEngine.RunScriptTo(state, script, out var after, out _);
        return Assert.Single(after);
    }

    [Fact]
    public void ASkillAfterYourSkillDoesntPlayOffTheTopOfYourDrawPile()
    {
        // Your Skill afflicts your Skills with Smog; Cascade then plays the Defend on top of your draw pile, which Smog keeps from playing: it goes to your
        // discard pile, with no block.
        var after = After(You(new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } }), Skill(), Cascade());
        Assert.Equal(0, after.You.Block);
        Assert.Equal(0, after.AutoPlayed);
        Assert.Equal(0, after.You.Draw!.Count);
        Assert.Equal(3, after.You.Draw.DiscardCount); // the Defend, beside the Skill and Cascade once played
    }

    [Fact]
    public void WithoutSmoggyOrBeforeYourSkillTheSkillPlays()
    {
        Assert.Equal(5, After(You(new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } }, smoggy: false), Skill(), Cascade()).You.Block);
        Assert.Equal(5, After(You(new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } }), Cascade()).You.Block);
    }

    [Fact]
    public void AnAttackAfterYourSkillStillPlays()
    {
        // Smog is on your Skills only.
        Assert.Equal(44, After(You(new SimHandCard { Name = "StrikeIronclad", IsAttack = true, Plays = { Hits(damage: 6) } }), Skill(), Cascade()).Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ACardWithSmogAsReadDoesntPlayWhileSmoggyIsOnYou()
    {
        // A Skill of yours Smog afflicted before the board was read: no Skill this turn needed.
        Assert.Equal(0, After(You(new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5, SimAffliction.Smog) } }), Cascade()).You.Block);
    }

    [Fact]
    public void YourTurnsEndTakesSmogOffYourCards()
    {
        // AfterSideTurnEnd: CardCmd.ClearAffliction of every card of yours with Smog, the ones afflicted as read and the ones a Skill afflicted.
        var state = You(new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } });
        var skill = new SimCard("Skill", SimCardType.Skill);
        var readWithSmog = skill with { Affliction = SimAffliction.Smog };
        SimEngine.AfflictCards(state, Who.You, SimAffliction.Smog, SimCardType.Skill);
        Assert.Equal(SimAffliction.Smog, SimEngine.AfflictionOf(state, Who.You, skill));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(state, Who.You, new SimCard("Strike", SimCardType.Attack)));
        var outcome = SimEngine.Run(state);
        var ended = Assert.Single(outcome.Branches);
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, skill));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, readWithSmog));
    }
}
