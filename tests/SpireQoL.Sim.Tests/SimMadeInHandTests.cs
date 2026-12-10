using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards a relic or power puts into your hand (CardPileCmd.AddGeneratedCardToCombat to the hand), and a played card Feral sends
/// back there, join the hand (SimEngine.AddToHand): a full hand sends them to the discard pile instead, the cards being played
/// still holding their slots. Reports: the hand after a play was one short with Feral, Withering Presence's Wither, and Wish.
/// </summary>
public class SimMadeInHandTests
{
    private static SimState Hand(int cards)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.HandCount = cards;
        return state;
    }

    /// <summary>A card played from your hand: it leaves the hand when it resolves (HandDelta -1).</summary>
    private static SimPlay Played(string name, SimCardType type, int energy = 1) => new()
    {
        Name = name, IsAttack = type == SimCardType.Attack, HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard(name, type) { Energy = energy }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    /// <summary>The hand and piles as the play leaves them.</summary>
    private static SimState After(SimState state, SimPlay play) => Assert.Single(ThePlay.Leaves(state, play));

    /// <summary>After the turn's end too (what the cards in hand do then).</summary>
    private static SimState AfterTheTurn(SimState state, SimPlay play) => Assert.Single(SimEngine.Run(state, play).Branches);

    [Fact]
    public void FeralKeepsAFreeAttackInYourHand()
    {
        // Neutralize (0 energy) with Feral 1 in a hand of 7: it goes back to the hand, so 7 stay (a report: predicted 6, actual 7).
        var state = Hand(cards: 7);
        state.You.Powers = state.You.Powers.With(PowerId.Feral, amount: 1, data: 0); // none came back yet (FeralPower.zeroCostAttacksPlayed)
        var after = After(state, Played("Neutralize", SimCardType.Attack, energy: 0));
        Assert.True(after.Fired.Has("FeralPower"));
        Assert.Equal(7, after.You.HandCount);

        // Its charge used: the next free attack leaves the hand.
        Assert.Equal(6, After(after, Played("Neutralize", SimCardType.Attack, energy: 0)).You.HandCount);
    }

    [Fact]
    public void WitheringPresencePutsAWitherInYourHand()
    {
        // The card that completes its count (1 left) leaves the hand and a Wither joins it: 5 stay (a report: predicted 4, actual 5).
        var state = Hand(cards: 5);
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 1);
        var after = After(state, Played("DefendSilent", SimCardType.Skill));
        Assert.True(after.Fired.Has("WitheringPresencePower@0"));
        Assert.Equal(5, after.You.HandCount);

        // Any other card: no Wither.
        state = Hand(cards: 5);
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 3);
        Assert.Equal(4, After(state, Played("DefendSilent", SimCardType.Skill)).You.HandCount);
    }

    [Fact]
    public void ATeammatesWitheringPresenceCountsTheirCards()
    {
        // Decision #472: an Aeonglass gives each player a copy (Aeonglass.AfterAddedToRoom), each counting the cards of its Target's player
        // (cardPlay.Card.Owner == base.Target.Player): a teammate's play completes their copy's count, and the Wither joins their hand, not yours;
        // your copy doesn't count their card. Only your copy was read before.
        var state = Hand(cards: 5);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4 });
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 1);
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.Teammate(teammateIndex: 0), cardsLeft: 1);
        var teammatesPlay = new SimPlay
        {
            Name = "DefendRegent", HandCard = 7, HandDelta = 0,
            Card = new SimCardPlay(new SimCard("DefendRegent", SimCardType.Skill) { Energy = 1 }, Who.Teammate(teammateIndex: 0), Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        var after = After(state, teammatesPlay);
        Assert.Equal(5, after.Teammates[0].HandCount);
        Assert.Equal(5, after.You.HandCount);
        var fields = SimEngine.FieldsOf(after, id: 0);
        Assert.Equal(1, fields[PowerId.WitheringPresence.Name + "@1." + HookField.VarPrefix + "CardsLeft"]);
        Assert.Equal(6, fields[PowerId.WitheringPresence.Name + "@2." + HookField.VarPrefix + "CardsLeft"]);
        // Your play completes yours: the Wither joins your hand, the teammate's copy uncounted.
        var yours = After(after, Played("DefendSilent", SimCardType.Skill));
        Assert.Equal(5, yours.You.HandCount);
        Assert.Equal(5, yours.Teammates[0].HandCount);
        Assert.Equal(6, SimEngine.FieldsOf(yours, id: 0)[PowerId.WitheringPresence.Name + "@1." + HookField.VarPrefix + "CardsLeft"]);
        Assert.Equal(6, SimEngine.FieldsOf(yours, id: 0)[PowerId.WitheringPresence.Name + "@2." + HookField.VarPrefix + "CardsLeft"]);
    }

    [Fact]
    public void WitheringPresencesWitherIsMadeByNoOne()
    {
        // A dev review of the owner's Regent run: WitheringPresencePower.AfterCardPlayed makes its Wither with CardPileCmd.AddToCombatAndPreview(..., creator:
        // null), so no created-card hook hears it as yours: Pillar of Creation (creator != null && creator.Creature == Owner) gave no block for it.
        var state = Hand(cards: 5);
        state.You.Powers = state.You.Powers.With(PowerId.PillarOfCreation, amount: 3);
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 1);
        var after = After(state, Played("DefendSilent", SimCardType.Skill));
        Assert.Equal(5, after.You.HandCount);
        Assert.Equal(0, after.You.Block);
        Assert.False(after.Fired.Has(PowerId.PillarOfCreation.Name));
        // Still a card made into your hand during the play: the play audit counts it whoever made it (a dev review: "1 more created cards than the card's own 0").
        Assert.True(after.Fired.Has(SimKeys.PlayEvent(CardEvent.Generated)));
    }

    [Fact]
    public void AWitherMadeIntoYourHandBurnsYouAsTheTurnEnds()
    {
        // Decision #364: the Wither's profile read at the board (SimPlayer.MadeCards) joins the cards acting in hand as the turn ends (its 3 damage to you).
        var state = Hand(cards: 5);
        state.You.Hp = 50;
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 1);
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { [CardId.Wither.Name] = new("wither") { TurnEnd = new TurnEndCard(CardId.Wither.Name, "Wither", Amount: 3) } };
        Assert.Equal(CardId.Wither.Name, Assert.Single(After(state, Played("DefendSilent", SimCardType.Skill)).You.TurnEndCards).Card);
        Assert.Equal(3, AfterTheTurn(state, Played("DefendSilent", SimCardType.Skill)).You.Taken);
        // With no profile read for it (a board that didn't read one), the hand counts it, as before, and nothing acts.
        state.You.MadeCards = null;
        Assert.Empty(After(state, Played("DefendSilent", SimCardType.Skill)).You.TurnEndCards);
    }

    [Fact]
    public void AnEtherealCardMadeIntoYourHandExhaustsAsTheTurnEnds()
    {
        // A card a power makes into your hand whose own profile is Ethereal (Fading): it counts among the cards that exhaust as the turn ends.
        var state = Hand(cards: 5);
        ScriptBuilder.GiveWitheringPresence(state, enemyId: 0, aimedAt: Who.You, cardsLeft: 1);
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { [CardId.Wither.Name] = new("wither") { Fading = true } };
        Assert.Equal(1, After(state, Played("DefendSilent", SimCardType.Skill)).You.Fading);
    }

    [Fact]
    public void MusicBoxsCopyIsEtherealInYourHand()
    {
        // The first attack of the turn is copied into the hand, Ethereal: the hand keeps its size, and the copy exhausts at end of turn.
        var state = Hand(cards: 5);
        state.You.Relics = state.You.Relics.With(RelicId.MusicBox, amount: 0, data: 1);
        var after = After(state, Played("StrikeSilent", SimCardType.Attack));
        Assert.True(after.Fired.Has("MusicBox"));
        Assert.Equal(5, after.You.HandCount); // the card played left, its copy joined
        Assert.Equal(1, after.You.Fading); // the copy, Ethereal: it exhausts as the turn ends
    }

    [Fact]
    public void MusicBoxIsReadFromItsCode()
    {
        // MusicBox.BeforeCardPlayed keeps the first Attack its owner plays (CardBeingPlayed = cardPlay.Card) while !WasUsedThisTurn; its
        // AfterCardPlayed makes cardPlay.Card.CreateClone() with CardCmd.ApplyKeyword(Ethereal) into the hand, then WasUsedThisTurn = true.
        var music = Assert.IsType<ReadModel>(SimModels.Get(RelicId.MusicBox.Name));
        var state = Hand(cards: 5);
        state.You.Relics = state.You.Relics.With(RelicId.MusicBox, amount: 0, data: 0);
        var after = After(state, Played("StrikeSilent", SimCardType.Attack));
        Assert.Equal(1, after.You.Fading);
        Assert.Equal(1, after.You.Fields[music.FieldKey("WasUsedThisTurn")]);
        Assert.False(after.Bound.Has(SimKeys.Owned(RelicId.MusicBox.Name, Who.You))); // let go once its copy is made
        // A Skill isn't kept; once used this turn, nothing.
        Assert.Equal(0, After(state, Played("DefendSilent", SimCardType.Skill)).You.Fading);
        state.You.Fields = state.You.Fields.With(music.FieldKey("WasUsedThisTurn"), 1);
        var used = After(state, Played("StrikeSilent", SimCardType.Attack));
        Assert.Equal(0, used.You.Fading);
        Assert.False(used.Fired.Has(RelicId.MusicBox.Name));
    }

    [Fact]
    public void ACardYouMakeForATeammateJoinsTheirHandAndItsEventIsYours()
    {
        // Largesse: CardPileCmd.AddGeneratedCardToCombat(the card made for the target's player, Hand, creator: you). The card goes to its
        // owner's hand (the teammate's), and the created-card hooks hear its creator (Hook.AfterCardGeneratedForCombat(card, creator)).
        var state = Hand(cards: 5);
        state.Teammates.Add(new SimPlayer { Hp = 50, MaxHp = 50, HandCount = 3 });
        var play = Played("Largesse", SimCardType.Skill);
        play.Body.Add(new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, IntoHandOf = Who.Teammate(teammateIndex: 0) });
        var after = After(state, play);
        Assert.Equal(4, after.You.HandCount);
        Assert.Equal(4, after.Teammates[0].HandCount);
        Assert.Equal(1, after.Fired[SimKeys.PlayEvent(CardEvent.Generated)]);
    }

    [Fact]
    public void ACardMadeIntoAFullHandGoesToTheDiscardPile()
    {
        // Calamity 3 on an attack played from a full hand: the attack still holds its slot when the cards are made, so one fits;
        // it leaves, and the hand is full again (10), not 12.
        var state = Hand(cards: 10);
        state.You.Powers = state.You.Powers.With(PowerId.Calamity, amount: 3);
        Assert.Equal(10, After(state, Played("StrikeSilent", SimCardType.Attack)).You.HandCount);
    }
}
