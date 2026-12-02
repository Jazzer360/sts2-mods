using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Impaled read from its code (decision #477, decompile v0.114.0 ImpaledPower and ArrowCmd): one copy per applier (InstancedPerApplier), each with its
/// own arrows and hit counter. A player's shot impales with their own arrow into their own copy (ArrowCmd.ImpaleTarget: the shooter's Impaled, applied
/// where they have none), their powered hits from their cards count their copy down and pull their arrow out at 0, back to them (their Twine's block),
/// and nobody else's hits touch it. The hand-written models kept only your arrows by count: a teammate's shot spent your arrow and impaled as yours, and
/// a teammate's hits never counted their own arrows down.
/// </summary>
public class ImpaledCopiesTests
{
    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = new() { 5 } } } };
        state.You.Hp = 50;
        var teammate = new SimPlayer { Hp = 40, Arrows = 1 };
        teammate.Relics = teammate.Relics.With(RelicId.Twine, amount: 0, data: (int)RelicUse.Armed);
        state.Teammates.Add(teammate);
        state.Vars[$"{Who.Teammate(teammateIndex: 0)}:{RelicId.Twine.Name}:Block"] = 3;
        state.Vars[$"{Who.Teammate(teammateIndex: 0)}:{RelicId.Twine.Name}:Block.Props"] = (int)SimProps.Unpowered;
        return state;
    }

    private static SimScript TeammatesCard(string name, params SimAction[] body)
    {
        var card = new SimCard(name, SimCardType.Attack) { Tags = name.Contains("Shot", StringComparison.Ordinal) ? new HashSet<SimCardTag> { SimCardTag.Shoot } : new() };
        return new SimScript { Name = name, Actions = { new CardPlayAction(new SimCardPlay(card, Who.Teammate(teammateIndex: 0), Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), body) } };
    }

    private static SimScript TeammatesShot() =>
        TeammatesCard("Shot", new ShootAction(), new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 2, SimProps.Move | SimProps.FromArrow)) { NeedsArrow = true }, new ImpaleAction());

    private static SimScript TeammatesStrike(int hits) => TeammatesCard("Strike", new AttackAction(hits, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move)));

    private static SimScript Both(params SimScript[] scripts)
    {
        var both = new SimScript { Name = "plays" };
        foreach (var script in scripts) both.Actions.AddRange(script.Actions);
        return both;
    }

    [Fact]
    public void ATeammatesShotImpalesWithTheirArrowAndTheirHitsPullItOutForThem()
    {
        // Their shot spends their arrow (not yours: you have none) and impales the enemy with it; three powered hits from their cards then count their
        // copy down to 0 and pull the arrow out: back to them, their Twine blocks 3.
        var state = Board();
        var shot = Assert.Single(ScriptBuilder.After(state, TeammatesShot()));
        Assert.Equal(0, shot.Teammates[0].Arrows);
        Assert.True(SimEngine.IsImpaled(shot, enemy: 0));
        var pulled = Assert.Single(ScriptBuilder.After(state, Both(TeammatesShot(), TeammatesStrike(hits: 3))));
        Assert.Equal(1, pulled.Teammates[0].Arrows);
        Assert.Equal(3, pulled.Teammates[0].Block);
        Assert.False(SimEngine.IsImpaled(pulled, enemy: 0));
    }

    [Fact]
    public void YourHitsDontCountATeammatesArrowsDown()
    {
        // Your powered hits from your card: their copy's applier isn't you, so their arrow stays in.
        var state = Board();
        var yourStrike = new SimScript { Name = "Strike", Actions = { new CardPlayAction(new SimCardPlay(new SimCard("Strike", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            new SimAction[] { new AttackAction(Hits: 3, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move)) }) } };
        var after = Assert.Single(ScriptBuilder.After(state, Both(TeammatesShot(), yourStrike)));
        Assert.Equal(0, after.Teammates[0].Arrows);
        Assert.True(SimEngine.IsImpaled(after, enemy: 0));
    }
}
