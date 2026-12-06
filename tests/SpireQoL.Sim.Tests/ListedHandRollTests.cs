using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A random exhaust from your hand (True Grit's CombatCardSelection.NextItem of the hand, decision #445) where the play's read of the hand
/// (TakeFromHandAction.PickedFrom) no longer holds it, a card having been made into it earlier in the simulation: the cards an end-of-turn pick takes from
/// (SimPlayer.AutoHand), where they're every card in your hand, are the hand by profile, each card a branch with its type (decision #616). Unknown as before
/// where they aren't.
/// </summary>
public class ListedHandRollTests
{
    private const string AutoPlayUnknown = "an end-of-turn auto-play from a hand that changed in a way not simulated";

    private static readonly SimDrawCard AttackProfile = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard SkillProfile = new("skill") { Type = SimCardType.Skill };

    private static SimHandCard HandCard(int id, string name, SimCardType type) => new()
    {
        Id = id, Name = name, IsAttack = type == SimCardType.Attack, Cost = 1, LocalCost = 1, Card = new SimCard(name, type),
        Plays = { new SimPlay { Name = name, IsAttack = type == SimCardType.Attack, HandCard = id, HandDelta = -1 } },
    };

    /// <summary>The made Attack as the adapter builds it (its profile, and its play from your hand as itself).</summary>
    private static SimDrawCard MadeAttack(bool listed = true) => new("made attack")
    {
        Type = SimCardType.Attack, Pickable = listed, Auto = listed ? HandCard(id: 77, name: "Shiv", SimCardType.Attack) : null,
    };

    /// <summary>
    /// Burning Sticks unused, Stampede on you, your hand a Strike and a Defend beside True Grit (each in the lists, as the board reads them with Stampede),
    /// three plain cards to draw, and the Attack its Maker makes read.
    /// </summary>
    private static SimState Board(SimDrawCard made)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.Stampede = 1;
        // The Strike, the Defend and True Grit (the Maker is played from elsewhere).
        state.You.HandCount = 2 + 1;
        state.You.AutoHand = new List<SimHandCard> { HandCard(id: 11, name: "Strike", SimCardType.Attack), HandCard(id: 12, name: "Defend", SimCardType.Skill) };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Made"] = made };
        return state;
    }

    /// <summary>The Maker's play (an Attack made into your hand), then True Grit's random exhaust, its read of your hand the Strike and the Defend.</summary>
    private static SimScript MakeThenTrueGrit()
    {
        var script = Play(Card("Maker", SimCardType.Skill), target: Who.None, plays: 1,
            new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, MadeCard = "Made" });
        var trueGrit = new SimPlay
        {
            Name = "TrueGrit", HandCard = 13, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("TrueGrit", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1,
                PickedFrom = new[] { new SimDrawGroup(AttackProfile, Count: 1), new SimDrawGroup(SkillProfile, Count: 1) } } },
        };
        script.Actions.AddRange(SimScript.Of(trueGrit).Actions);
        return script;
    }

    [Fact]
    public void ARandomExhaustAfterACardMadeIsABranchPerCardInYourHand()
    {
        // Three cards: the Strike, the Defend and the made Attack. Burning Sticks copies the Defend in a third of the rolls; before, the card exhausted
        // wasn't known (True Grit's read of the hand was two cards), so Burning Sticks' test was `?`. Its copy of the Defend, a card whose profile isn't
        // read, leaves Stampede's pick unknown in those rolls only.
        var outcome = SimEngine.Run(Board(MadeAttack()), MakeThenTrueGrit());
        Assert.Equal(new[] { AutoPlayUnknown }, outcome.UnmodelledReasons);
        Assert.Equal(2.0 / 3, outcome.Branches.Where(branch => branch.Unmodelled == null).Sum(branch => branch.Weight), precision: 6);
        var copied = outcome.LoggedChance(fired => fired.Has(RelicId.BurningSticks.Name));
        Assert.Equal(1.0 / 3, copied.Low, precision: 6);
        Assert.Equal(1.0 / 3, copied.High, precision: 6);
    }

    [Fact]
    public void ACardTheListsDontHoldLeavesItUnknown()
    {
        // A Skill made under Stampede (no pick takes it, so the lists don't hold it): the card exhausted can't be named, as before.
        var made = MadeAttack(listed: false) with { Type = SimCardType.Skill };
        Assert.Contains(ReadModel.TakenTypeUnread, SimEngine.Run(Board(made), MakeThenTrueGrit()).UnmodelledReasons);
    }
}
