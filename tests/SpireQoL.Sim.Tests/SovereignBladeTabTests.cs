using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The tabs on Sovereign Blade's play from the powers buffing it (decision #572, the owner's call of 2026-12-04): Seeking Edge's and Parry's tabs stay
/// (SovereignBladeBuff, the owner's call of 2026-12-02); Sword Sage's replays are the Blade's own replay count (SwordSagePower raises its
/// BaseReplayCount), which the replay tab shows, so Sword Sage has no tab of its own.
/// </summary>
public class SovereignBladeTabTests
{
    private const int Enemy = 1;

    private static CardTabs Tabs(params PowerId[] powers)
    {
        var state = new SimState { TurnNumber = 2, Enemies = { new SimEnemy { Id = Enemy, Name = "E1", Hp = 80, Hits = { 6 }, IntendsToAttack = true } } };
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        foreach (var power in powers) state.You.Powers = state.You.Powers.With(power, amount: 1);
        var play = new SimPlay { Name = CardId.SovereignBlade.Name, IsAttack = true, TargetId = Enemy, Hits = 1, HitTarget = SimPlay.Target.Single,
            Card = new SimCardPlay(new SimCard(CardId.SovereignBlade.Name, SimCardType.Attack) { Energy = 2 }, Who.You, Enemy, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[Enemy] = 10;
        var sources = state.You.Powers.Items.Select(power => new TabSource(power.Name.Name, power.Name.Name, Who.You, OutcomePass: 2)).ToList();
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        return tabs;
    }

    [Fact]
    public void SeekingEdgeAndParryTabTheBladeAndSwordSageDoesnt()
    {
        var tabs = Tabs(PowerId.SeekingEdge, PowerId.Parry, PowerId.SwordSage);
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.SeekingEdge.Name));
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Parry.Name));
        Assert.DoesNotContain(tabs.Tabs.Keys, key => key.Contains(PowerId.SwordSage.Name, StringComparison.Ordinal));
        // Nor is the play held to a Sword Sage flash: its code never flashes on the Blade's play.
        Assert.False(tabs.FiresBy.ContainsKey(PowerId.SwordSage.Name));
    }

    [Fact]
    public void SwordSageAloneGivesTheBladeNoTab()
    {
        var tabs = Tabs(PowerId.SwordSage);
        Assert.Empty(tabs.Tabs);
    }
}
