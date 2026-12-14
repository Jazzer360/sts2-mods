using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A stun judged on how the turn ends that comes after the play (decision #570), on a dev review's board (2026-12-04, report fd4216: "didn't fire:
/// ShriekPower (every outcome of this play sets it off)", played Pinpoint): the Terror Eel at 93 of 150 with Shriek 75, Weak 3, Poison 13 and Vigor 6,
/// the Silent with Strength 1. Pinpoint's 16 left it at 77; its Poison tick at its own turn's start took it to 64, at or below 75, and
/// ShriekPower.AfterDamageReceived stunned it then. The tab (stunned for its turn in every outcome where ending the turn now wouldn't: the tick alone
/// leaves it at 80) is right, but the play itself never sets Shriek off, so the play check isn't held to its flash: it counts why instead.
/// </summary>
public class StunAfterThePlayTests
{
    private const int Eel = 1;

    private static SimState Board()
    {
        var eel = new SimEnemy { Id = Eel, Name = "TerrorEel", Hp = 93, MaxHp = 150, Hits = { 18 }, IntendsToAttack = true };
        eel.Powers = eel.Powers.With(PowerId.Shriek, amount: 75).With(PowerId.Weak, amount: 3).With(PowerId.Poison, amount: 13).With(PowerId.Vigor, amount: 6);
        var state = new SimState { TurnNumber = 3, Enemies = { eel } };
        state.You.Hp = 34;
        state.You.MaxHp = 70;
        state.You.Energy = 2;
        state.You.HandCount = 3;
        state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 1);
        return state;
    }

    /// <summary>An attack on the eel for <paramref name="damage"/> as it lands (the shorthand's fixed amount: Pinpoint's 16 with your Strength).</summary>
    private static SimPlay Attack(int damage)
    {
        var play = new SimPlay { Name = "Pinpoint", IsAttack = true, TargetId = Eel, Hits = 1, HitTarget = SimPlay.Target.Single,
            Card = new SimCardPlay(new SimCard("Pinpoint", SimCardType.Attack) { Energy = 2 }, Who.You, Eel, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[Eel] = damage;
        return play;
    }

    private static CardTabs Tabs(SimState board, SimOutcome played)
    {
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        var sources = board.Enemy(Eel)!.Powers.Items.Select(power => new TabSource(power.Name.Name, power.Name.Name, Eel, OutcomePass: 0)).ToList();
        tabs.Add(sources, board, SimEngine.Run(board), new[] { played });
        return tabs;
    }

    [Fact]
    public void PinpointsStunComesAtTheEelsPoisonTickAfterThePlay()
    {
        var board = Board();
        var played = SimEngine.Run(board, Attack(damage: 16));
        // The play leaves it at 77, above Shriek's 75; its tick stuns it at its turn's start.
        Assert.True(played.StunnedInAll(Eel));
        Assert.False(SimEngine.Run(board).StunnedInAll(Eel));
        var tabs = Tabs(board, played);
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
        // Not held to a flash in the play: the play itself sets nothing off; set off after it.
        Assert.Equal(new[] { false }, tabs.FiresBy[PowerId.Shriek.Name].Every);
        Assert.Equal(new[] { true }, tabs.AfterThePlay[PowerId.Shriek.Name]);
    }

    [Fact]
    public void AHitThatTakesItToItsThresholdIsHeldToShrieksFlash()
    {
        // 21: 93 to 72, at or below 75 during the play, where Shriek flashes as it stuns.
        var board = Board();
        var tabs = Tabs(board, SimEngine.Run(board, Attack(damage: 21)));
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
        Assert.Equal(new[] { true }, tabs.FiresBy[PowerId.Shriek.Name].Every);
        Assert.False(tabs.AfterThePlay.ContainsKey(PowerId.Shriek.Name));
    }

    /// <summary>
    /// Plow the same way (issue #625: "didn't fire: PlowPower", played Leading Strike): the Ceremonial Beast at 166 with Plow 160 and Poison 2, your
    /// Envenom 2. Leading Strike's 3 leaves it at 163 and Envenom takes its Poison to 4; its tick at its turn's start takes it to 159, at or below
    /// 160, and PlowPower.AfterDamageReceived stuns it then. Ending the turn now, its tick leaves it at 164. The tab shows; the play isn't held to its flash.
    /// </summary>
    [Fact]
    public void LeadingStrikesEnvenomStunsTheBeastAtItsPoisonTickAfterThePlay()
    {
        var beast = new SimEnemy { Id = 0, Name = "CeremonialBeast", Monster = "CeremonialBeast", Hp = 166, MaxHp = 262, Hits = { 19 }, IntendsToAttack = true };
        beast.Powers = beast.Powers.With(PowerId.Plow, amount: 160).With(PowerId.Strength, amount: 6).With(PowerId.Weak, amount: 3).With(PowerId.Poison, amount: 2);
        var board = new SimState { TurnNumber = 5, Enemies = { beast } };
        board.You.Hp = 41;
        board.You.MaxHp = 70;
        board.You.Energy = 1;
        board.You.HandCount = 4;
        board.You.Powers = board.You.Powers.With(PowerId.Envenom, amount: 2);
        var card = new SimCard(CardId.LeadingStrike.Name, SimCardType.Attack) { Energy = 1 };
        var leadingStrike = new SimPlay
        {
            Name = CardId.LeadingStrike.Name, IsAttack = true, HandCard = 7, HandDelta = -1, TargetId = 0,
            Card = new SimCardPlay(card, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { ScriptBuilder.Attack(baseDamage: 3) with { TargetId = 0 } },
        };
        var played = SimEngine.Run(board, leadingStrike);
        Assert.True(played.StunnedInAll(enemyId: 0));
        Assert.False(SimEngine.Run(board).StunnedInAll(enemyId: 0));
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        var sources = beast.Powers.Items.Select(power => new TabSource(power.Name.Name, power.Name.Name, Owner: 0, OutcomePass: 0)).ToList();
        tabs.Add(sources, board, SimEngine.Run(board), new[] { played });
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Plow.Name));
        Assert.Equal(new[] { false }, tabs.FiresBy[PowerId.Plow.Name].Every);
        Assert.Equal(new[] { true }, tabs.AfterThePlay[PowerId.Plow.Name]);
    }

    [Fact]
    public void AStrikeOnTheSameBoardIsSetOffAfterThePlayToo()
    {
        // Strike's 7 (6 and Strength 1): 93 to 86, the tick to 73: stunned at its turn's start, not by the play (the report's Strike tab).
        var board = Board();
        var tabs = Tabs(board, SimEngine.Run(board, Attack(damage: 7)));
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.Shriek.Name));
        Assert.Equal(new[] { true }, tabs.AfterThePlay[PowerId.Shriek.Name]);
    }
}
