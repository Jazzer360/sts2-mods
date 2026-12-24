using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The powers a play changes, by its simulation (decision #479, SimOutcome.PlayPowersChanged): what the play audit explains a power's change in the game by,
/// where it named the Fool's powers a play may touch (Fool.PowersTouched). Each creature's powers right after the play against the start: an amount, a
/// Data, a power's own field (Impaled's arrows and hit counter, each copy's), a power that came or went.
/// </summary>
public class PlayPowersChangedTests
{
    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 100 } } };
        state.You.Hp = 50;
        state.You.HandCount = 5;
        return state;
    }

    private static SimScript Yours(string name, SimCardType type, params SimAction[] body) => new()
    {
        Name = name,
        Actions = { new CardPlayAction(new SimCardPlay(new SimCard(name, type), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), body) },
    };

    private static IReadOnlyCollection<string> Changed(SimState state, SimScript play) => SimEngine.Run(state, play).PlayPowersChanged;

    [Fact]
    public void ABlockPlayChangesNoPower()
        => Assert.Empty(Changed(Board(), Yours("Defend", SimCardType.Skill, new GainBlockAction(Times: 1, Base: 5, SimProps.Move))));

    [Fact]
    public void AnAppliedPowerIsChanged()
    {
        var vulnerable = new ApplyPowerAction(PowerId.Vulnerable, Amount: 2) { Debuff = true };
        Assert.Equal(new[] { PowerId.Vulnerable.Name }, Changed(Board(), Yours("Bash", SimCardType.Attack, vulnerable)));
    }

    [Fact]
    public void YourHitsOnYourArrowsChangeImpaled()
    {
        // One hit counts your copy down (its hit counter, a field of its own); three pull the arrow out and take the copy off.
        var state = Board();
        ScriptBuilder.Impale(state, enemyId: 0, Who.You, arrows: 1, hitCounter: 3);
        var once = Yours("Strike", SimCardType.Attack, new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move)));
        Assert.Contains(PowerId.Impaled.Name, Changed(state, once));
        var thrice = Yours("Strike", SimCardType.Attack, new AttackAction(Hits: 3, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move)));
        Assert.Contains(PowerId.Impaled.Name, Changed(state, thrice));
    }

    [Fact]
    public void AnUnpoweredHitLeavesImpaledAlone()
        => Assert.DoesNotContain(PowerId.Impaled.Name, Changed(WithArrow(), Yours("Zap", SimCardType.Skill,
            new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Unpowered)))));

    private static SimState WithArrow()
    {
        var state = Board();
        ScriptBuilder.Impale(state, enemyId: 0, Who.You, arrows: 1, hitCounter: 3);
        return state;
    }

    [Fact]
    public void NoPlayChangesNothing() => Assert.Empty(SimEngine.Run(WithArrow()).PlayPowersChanged);

    [Fact]
    public void AnImpaledThatCameAndWentInThePlayIsChanged()
    {
        // Issue #144's board: Hobbling Shot+ (14) at a 17-HP enemy; ArrowCmd.ImpaleTarget applies Impaled after the hit, and Explosive Arrows' 8 on
        // AfterArrowImpaled kills it, so Impaled's AfterDeath lets the arrow go and removes the copy (PowerCmd.Remove). The game logged the Impaled
        // applied (History.PowerReceived): a power that came and went in the play is one it changed, though the board after it has none.
        var state = Board();
        state.Enemies[0].Hp = 17;
        state.You.Arrows = 1;
        state.You.Powers = state.You.Powers.With(PowerId.ExplosiveArrows, amount: 8);
        var shot = Yours("HobblingShot", SimCardType.Attack, new ShootAction(),
            new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 14, SimProps.Move | SimProps.FromArrow)) { NeedsArrow = true }, new ImpaleAction());
        var outcome = SimEngine.Run(state, shot);
        Assert.All(outcome.Branches, after => Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.Impaled)));
        Assert.Contains(PowerId.Impaled.Name, outcome.PlayPowersChanged);
        // The enemy at 30 lives: its Impaled stays, changed as before.
        state.Enemies[0].Hp = 30;
        Assert.Contains(PowerId.Impaled.Name, Changed(state, shot));
    }

    [Fact]
    public void AnImpaledTakenOffByWhatThePlaySetsOffIsChanged()
    {
        // Issue #151's board: a Foolish Shot of 22 at a Tunneler on 21 HP and 7 block leaves it on 6, impaled; the turn's third Attack sets off Kusarigama,
        // whose 6 kill it, and its Impaled goes with it: in the game's log (PowerReceived), not on the board after the play.
        var state = Board();
        state.Enemies[0].Hp = 21;
        state.Enemies[0].Block = 7;
        state.You.Arrows = 1;
        var shot = Yours("FoolishShot", SimCardType.Attack, new ShootAction(),
            new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 22, SimProps.Move | SimProps.FromArrow)) { NeedsArrow = true }, new ImpaleAction(),
            new FixedHitsAction(SimPlay.Target.Single, TargetId: 0, Damage: new Dictionary<int, int> { [0] = 6 }, Times: 1));
        var outcome = SimEngine.Run(state, shot);
        Assert.All(outcome.Branches, after => Assert.False(after.Enemy(id: 0)!.Alive));
        Assert.Contains(PowerId.Impaled.Name, outcome.PlayPowersChanged);
    }
}
