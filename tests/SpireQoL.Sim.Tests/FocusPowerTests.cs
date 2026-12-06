using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Plain Focus as a power (decision #631). A card's or a potion's FocusPower is PowerCmd.Apply&lt;FocusPower&gt;(owner, amount, owner, card) (Defragment,
/// Biased Cognition, Focus Potion): the amount's passes (Hook.ModifyPowerAmountGiven, Hook.ModifyPowerAmountReceived: Unsettling Lamp's doubling,
/// Artifact), the fight's log (PowerReceivedEntry) and Hook.AfterPowerAmountChanged, as every other power. FocusPower.ModifyOrbValue reads its amount
/// live (Math.Max(value + Amount, 0)), so your orbs' values move whatever changes it: a landing, a decrement or a removal.
/// </summary>
public class FocusPowerTests
{
    private static SimState Defect(int focus = 0)
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.OrbCapacity = 3;
        state.You.Focus = focus;
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 3 + focus, Evoke = 8 + focus } };
        return state;
    }

    private static ApplyPowerAction Focus(int amount) => new(PowerId.Focus, amount) { To = ApplyPowerAction.Where.You };

    private static SimState AfterPlay(SimState state, params SimAction[] body) =>
        Assert.Single(After(state, Play(Card("Defragment", SimCardType.Power), target: Who.None, plays: 1, body)));

    [Fact]
    public void AFocusGainIsInTheFightsLogAsTheGameLogsAnyPower()
    {
        // PowerCmd.Apply logs a PowerReceivedEntry (the power, who applied it) before Hook.AfterPowerAmountChanged; as FocusAction, the Focus wasn't logged
        // and no listener heard it.
        var received = new HistoryQuery(HistoryKind.PowerReceived, HistoryScope.ThisTurn, HistoryWhose.Owner) { Power = PowerId.Focus };
        var state = Defect();
        state.History = new[] { received };
        var after = AfterPlay(state, Focus(amount: 1));
        Assert.Equal(1, after.You.Focus);
        Assert.Equal((4, 9), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
        Assert.Equal(1, SimEngine.HistoryCount(after, Who.You, received));
    }

    [Fact]
    public void UnsettlingLampDoublesAFocusLossFromTheCardItBoundTo()
    {
        // UnsettlingLamp.ModifyPowerAmountGivenMultiplicative: the card it bound to (its Weak on an enemy, BeforePowerAmountChanged) has every debuff it gives
        // doubled, whoever it lands on; FocusPower at -1 is a debuff (a counter that can go below 0: GetTypeForAmount), so you lose 2. As FocusAction the
        // amount went round the passes: 1.
        var state = Defect();
        state.You.Relics = state.You.Relics.With(RelicId.UnsettlingLamp, amount: 0, data: (int)RelicUse.Armed);
        var play = new SimPlay { Name = "Weak and Focus down", TargetId = 0, HandCard = 1, HandDelta = -1 };
        play.Card = new SimCardPlay(new SimCard(play.Name, SimCardType.Skill) { Energy = 1 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.Add(new ApplyPowerAction(PowerId.Weak, Amount: 1) { To = ApplyPowerAction.Where.Target, Debuff = true });
        play.Body.Add(Focus(amount: -1));
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var states, out _);
        var after = Assert.Single(states);
        Assert.Equal(2, after.Enemies[0].Powers[PowerId.Weak]);
        Assert.Equal(-2, after.You.Focus);
        Assert.Equal((1, 6), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
    }

    [Fact]
    public void ArtifactTakesAFocusLossWhole()
    {
        // ArtifactPower.TryModifyPowerAmountReceived: a debuff for its amount on its owner (Focus -2) is taken whole, a charge spent; the orbs keep their values.
        var state = Defect();
        state.You.Powers = state.You.Powers.With(PowerId.Artifact, amount: 1);
        SimEngine.ApplyPlayTo(state, new SimPlay { Name = "Focus down", FocusDelta = -2 }, out var states, out _);
        var after = Assert.Single(states);
        Assert.Equal(0, after.You.Focus);
        Assert.False(after.You.Powers.Has(PowerId.Artifact));
        Assert.Equal((3, 8), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
    }

    [Fact]
    public void ATeammatesFocusIsTheirsNotYours()
    {
        // Defragment played by a teammate: PowerCmd.Apply on its owner's creature. FocusAction moved your Focus whoever played it.
        var state = Defect();
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, OrbCapacity = 3 });
        var teammatePlay = new SimPlay { Name = "Defragment" };
        teammatePlay.Card = new SimCardPlay(new SimCard("Defragment", SimCardType.Power) { Energy = 1 }, Who.Teammate(0), Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        teammatePlay.Body.Add(Focus(amount: 2));
        SimEngine.RunScriptTo(state, SimScript.Of(teammatePlay), out var states, out _);
        var after = Assert.Single(states);
        Assert.Equal(0, after.You.Focus);
        Assert.Equal(2, after.Teammates[0].Focus);
        Assert.Equal((3, 8), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
    }

    [Fact]
    public void FocusTakenAwayMovesYourOrbsBack()
    {
        // PowerCmd.Remove of FocusPower (a removal by class, a move's loop) and PowerCmd.Decrement: the orbs read the amount left live, so a removal of 2 Focus
        // puts the Lightning back at 3 and 8, and a decrement from 2 to 1 at 4 and 9. Before, only PowerCmd.Apply worked the values out again.
        var removed = Defect(focus: 2);
        SimEngine.RemovePower(removed, Who.You, PowerId.Focus);
        Assert.Equal(0, removed.You.Focus);
        Assert.Equal((3, 8), (removed.You.Orbs[0].Passive, removed.You.Orbs[0].Evoke));
        var decremented = Defect(focus: 2);
        SimEngine.DecrementPower(decremented, Who.You, PowerId.Focus);
        Assert.Equal(1, decremented.You.Focus);
        Assert.Equal((4, 9), (decremented.You.Orbs[0].Passive, decremented.You.Orbs[0].Evoke));
        // A card's removal of your own Focus (RemoveOwnPowerAction, PowerCmd.Remove of the play owner's power) the same.
        var byCard = AfterPlay(Defect(focus: 2), new RemoveOwnPowerAction(PowerId.Focus));
        Assert.Equal((3, 8), (byCard.You.Orbs[0].Passive, byCard.You.Orbs[0].Evoke));
    }
}
