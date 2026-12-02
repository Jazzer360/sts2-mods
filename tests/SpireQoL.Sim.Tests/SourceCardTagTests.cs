using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The tag of the card a damage or block comes from, read from a class's code (decision #491: cardSource.Tags.Contains(CardTag.X), HookFact.SourceCardTag):
/// Accuracy's Shivs, Strike Dummy's and Fake Strike Dummy's Strikes, Fasten's Defends, Vitruvian Minion's Minions are read whole and modelled from their
/// code, where the adapter captured their terms from the game for each hit it read. Each one's term on the card's tags as the simulator holds them
/// (SimCard.Tags, as SimReaders.Card reads them), and a power one applied during a simulation acting on the cards after it there.
/// </summary>
public class SourceCardTagTests
{
    private static SimState Board()
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 100, Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 60;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        return state;
    }

    private static SimCardPlay Played(string name, int owner, SimCardType type, params SimCardTag[] tags) =>
        new(new SimCard(name, type) { Tags = tags.ToHashSet() }, owner, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static int Hit(SimState state, SimCardPlay? play, int dealer, int baseDamage = 6) =>
        SimEngine.CalcDamage(state, baseDamage, new DamageCtx(dealer, Target: 0, SimProps.Move, play?.Card, play));

    private static int Block(SimState state, SimCardPlay? play, int gainer, int baseBlock = 5) =>
        SimEngine.CalcBlock(state, baseBlock, new BlockCtx(gainer, SimProps.Move, play?.Card, play));

    [Theory]
    [InlineData("StrikeDummy")]
    [InlineData("FakeStrikeDummy")]
    public void AStrikeDummyAddsItsDamageToItsOwnersStrikes(string relic)
    {
        var state = Board().WithRelic(Who.You, RelicId.Of(relic), "ExtraDamage", value: 3);
        Assert.Equal(9, Hit(state, Played("Strike", Who.You, SimCardType.Attack, SimCardTag.Strike), Who.You));
        Assert.Equal(6, Hit(state, Played("Bash", Who.You, SimCardType.Attack), Who.You));
        // A teammate's Strike, dealt by them: neither the dealer nor the card is its owner's.
        Assert.Equal(6, Hit(state, Played("Strike", Who.Teammate(teammateIndex: 0), SimCardType.Attack, SimCardTag.Strike), Who.Teammate(teammateIndex: 0)));
        // No card: no Strike.
        Assert.Equal(6, Hit(state, play: null, Who.You));
    }

    [Fact]
    public void AccuracyAddsItsAmountToItsOwnersShivs()
    {
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Accuracy, amount: 4);
        Assert.Equal(10, Hit(state, Played("Shiv", Who.You, SimCardType.Attack, SimCardTag.Shiv), Who.You));
        Assert.Equal(6, Hit(state, Played("Strike", Who.You, SimCardType.Attack, SimCardTag.Strike), Who.You));
        Assert.Equal(6, Hit(state, Played("Shiv", Who.Teammate(teammateIndex: 0), SimCardType.Attack, SimCardTag.Shiv), Who.Teammate(teammateIndex: 0)));
    }

    [Fact]
    public void AccuracyAppliedInASimulationActsOnTheShivsAfterIt()
    {
        // Accuracy played, then a Shiv, in one script: the Shiv deals 4 more, where the power's term was captured only for the board as it was read.
        var state = Board();
        var accuracy = new SimPlay { Name = "Accuracy", HandCard = 1, HandDelta = -1 };
        accuracy.Card = new SimCardPlay(new SimCard("Accuracy", SimCardType.Power), Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        accuracy.Body.Add(new ApplyPowerAction(PowerId.Accuracy, Amount: 4) { To = ApplyPowerAction.Where.You });
        var shiv = new SimPlay { Name = "Shiv", TargetId = 0, HandCard = 2, HandDelta = -1, IsAttack = true };
        shiv.Card = Played("Shiv", Who.You, SimCardType.Attack, SimCardTag.Shiv);
        shiv.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 4, SimProps.Move)));
        var script = new SimScript { Name = "accuracy then shiv" };
        script.Actions.AddRange(SimScript.Of(accuracy).Actions);
        script.Actions.AddRange(SimScript.Of(shiv).Actions);
        SimEngine.RunScriptTo(state, script, out var after, out _);
        Assert.Equal(92, Assert.Single(after).Enemies[0].Hp);
    }

    [Fact]
    public void FastenAddsItsAmountToItsOwnersDefendsAndToBlockFromNoCard()
    {
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Fasten, amount: 3);
        Assert.Equal(8, Block(state, Played("Defend", Who.You, SimCardType.Skill, SimCardTag.Defend), Who.You));
        Assert.Equal(5, Block(state, Played("Shrug", Who.You, SimCardType.Skill), Who.You));
        // Block from no card (a move's, a relic's powered block): `cardSource != null && !Defend` doesn't stop it.
        Assert.Equal(8, Block(state, play: null, Who.You));
        // A teammate's Defend on the teammate: not its owner's block.
        Assert.Equal(5, Block(state, Played("Defend", Who.Teammate(teammateIndex: 0), SimCardType.Skill, SimCardTag.Defend), Who.Teammate(teammateIndex: 0)));
    }

    [Fact]
    public void VitruvianMinionDoublesItsOwnersMinionCards()
    {
        var state = Board().WithRelic(Who.You, RelicId.VitruvianMinion, "Unused", value: 0);
        Assert.Equal(12, Hit(state, Played("Minion Strike", Who.You, SimCardType.Attack, SimCardTag.Minion), Who.You));
        Assert.Equal(6, Hit(state, Played("Strike", Who.You, SimCardType.Attack, SimCardTag.Strike), Who.You));
        Assert.Equal(10, Block(state, Played("Minion Guard", Who.You, SimCardType.Skill, SimCardTag.Minion), Who.You));
        Assert.Equal(5, Block(state, Played("Minion Guard", Who.Teammate(teammateIndex: 0), SimCardType.Skill, SimCardTag.Minion), Who.Teammate(teammateIndex: 0)));
    }
}
