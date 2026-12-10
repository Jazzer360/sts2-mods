using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's own hook the engine doesn't run, neither reviewed, is unknown where it acts (decision #515), on the game's classes as read (read-models.json):
/// Midnight's AfterCardExhausted changes only card costs, so a cost read after an exhaust is unknown (SimState.CostsUnknown, with why); Kingly Punch's
/// AfterCardDrawn changes only its own values, so an auto-play from the hand after a draw is (SimState.AutoPlaysUnknown); Normality's ShouldPlay doesn't
/// read, so an auto-play's ask is (HookUnknown). Where it doesn't act, nothing changes: each only where its code's own condition holds (decision #524:
/// Pinpoint's on its owner's Skill, Kingly Punch's on its own draw), and Enthralled's ShouldPlay, true for every auto-play, run.
/// </summary>
public class CardHookUnknownTests
{
    private static SimHandCard Card(int id, string name, SimCardType type, int cost)
    {
        var attack = type == SimCardType.Attack;
        var play = new SimPlay { Name = name, IsAttack = attack, HandCard = id, HandDelta = -1, TargetId = attack ? 0 : Who.None };
        play.Card = new SimCardPlay(new SimCard(name, type), Who.You, Target: play.TargetId, PlayIndex: 0, PlayCount: 1, AutoPlay: true);
        if (attack) { play.HitTarget = SimPlay.Target.Single; play.HitDamage[0] = 6; play.Hits = 1; }
        else { play.BlockAmount = 5; play.BlockGains = 1; }
        return new SimHandCard { Id = id, Name = name, IsAttack = attack, Cost = cost, LocalCost = cost, Card = new SimCard(name, type), Plays = { play } };
    }

    /// <summary>You, with a card of <paramref name="card"/>'s class in your piles when given, an enemy, and two cards in hand at 1 and 2 energy.</summary>
    private static SimState Board(CardId? card)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = new() { 6 } } } };
        state.You.Hp = 40;
        state.You.HandCount = 4;
        if (card is { } listening) state.You.Cards = state.You.Cards.With(listening, amount: 1);
        state.You.AutoHand = new() { Card(id: 11, "Strike", SimCardType.Attack, cost: 1), Card(id: 12, "Defend", SimCardType.Skill, cost: 2) };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 2) } };
        return state;
    }

    private static SimPlay Event(CardEvent cardEvent) =>
        new() { Name = cardEvent.ToString(), HandCard = 7, HandDelta = 0, Draws = cardEvent == CardEvent.Drawn ? 1 : 0, Body = { new CardEventAction(cardEvent, Count: 1) } };

    /// <summary>The play's branches as it ends.</summary>
    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var branches, out _);
        return branches;
    }

    [Fact]
    public void MidnightsCostAfterAnExhaustLeavesACostReadUnknown()
    {
        Assert.IsType<ReadModel>(SimModels.Get(CardId.Midnight.Name));
        var exhausted = Assert.Single(Played(Board(CardId.Midnight), Event(CardEvent.Exhausted)));
        Assert.Contains("Midnight's AfterCardExhausted isn't followed", exhausted.CostsUnknown);
        // A cost read after it is unknown (Simpleton's pick, Mummified Hand's: SimEngine.HandCost).
        Assert.Null(SimEngine.HandCost(exhausted, Who.You, exhausted.You.AutoHand![0]));
        // Not where it doesn't act (a discard), nor without it in your piles.
        Assert.Null(Assert.Single(Played(Board(CardId.Midnight), Event(CardEvent.Discarded))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(card: null), Event(CardEvent.Exhausted))).CostsUnknown);
        Assert.Equal(1, SimEngine.HandCost(Assert.Single(Played(Board(card: null), Event(CardEvent.Exhausted))), Who.You, exhausted.You.AutoHand![0]));
    }

    /// <summary><paramref name="card"/>'s board whose draw pile holds only a copy of it (a drawn profile naming its class, as the adapter reads one).</summary>
    private static SimState DrawsItself(CardId card)
    {
        var state = Board(card);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard(card.Name) { Type = SimCardType.Attack, Listens = card.Name }, Count: 1) } };
        return state;
    }

    [Fact]
    public void KinglyPunchsDamageAfterItsOwnDrawLeavesAnAutoPlayUnknown()
    {
        // Decision #524: its AfterCardDrawn acts only where the card drawn is itself (card == this), so another card's draw leaves nothing unknown.
        Assert.IsType<ReadModel>(SimModels.Get(CardId.KinglyPunch.Name));
        Assert.All(Played(DrawsItself(CardId.KinglyPunch), Event(CardEvent.Drawn)), branch => Assert.True(branch.AutoPlaysUnknown));
        Assert.All(Played(Board(CardId.KinglyPunch), Event(CardEvent.Drawn)), branch => Assert.False(branch.AutoPlaysUnknown));
        Assert.All(Played(Board(card: null), Event(CardEvent.Drawn)), branch => Assert.False(branch.AutoPlaysUnknown));
        // An auto-play from your hand after it is unknown; after another card's draw it's known.
        var state = DrawsItself(CardId.KinglyPunch);
        state.You.Stampede = 1;
        Assert.True(SimEngine.Run(state, Event(CardEvent.Drawn)).AnyUnmodelled);
        var other = Board(CardId.KinglyPunch);
        other.You.Stampede = 1;
        Assert.False(SimEngine.Run(other, Event(CardEvent.Drawn)).AnyUnmodelled);
    }

    [Fact]
    public void KinglyKicksCostAfterItsOwnDrawIsFollowed()
    {
        // Its AfterCardDrawn: base.EnergyCost.AddThisCombat(-1) if card == this, read from its code since decision #753 (DrawnOwnCostTests), where it was
        // unknown after its own draw (decision #524): no cost is unknown after its draw or another card's.
        Assert.IsType<ReadModel>(SimModels.Get(CardId.KinglyKick.Name));
        Assert.Null(Assert.Single(Played(DrawsItself(CardId.KinglyKick), Event(CardEvent.Drawn))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.KinglyKick), Event(CardEvent.Drawn))).CostsUnknown);
    }

    /// <summary>A play of yours (or a teammate's) of a card of <paramref name="type"/>, Ethereal or not, that changes nothing else.</summary>
    private static SimPlay PlayOf(SimCardType type, bool ethereal = false, int owner = Who.You) => new()
    {
        Name = type.ToString(), HandCard = 21, HandDelta = -1, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard(type.ToString(), type) { Ethereal = ethereal }, owner, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    [Fact]
    public void PinpointsCostIsUnknownOnlyAfterItsOwnersSkill()
    {
        // AfterCardPlayed: ReduceCostBy(1) if cardPlay.Card.Owner == base.Owner and its Type is Skill (decision #524); before, after any card played.
        Assert.Contains("Pinpoint's AfterCardPlayed isn't followed", Assert.Single(Played(Board(CardId.Pinpoint), PlayOf(SimCardType.Skill))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.Pinpoint), PlayOf(SimCardType.Attack))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.Pinpoint), PlayOf(SimCardType.Power))).CostsUnknown);
    }

    [Fact]
    public void StompsCostIsUnknownOnlyAsItsOwnersAttackStarts()
    {
        // BeforeCardPlayed: ReduceCostBy(1) if cardPlay.Card.Owner == base.Owner and its Type is Attack (decision #524).
        Assert.Contains("Stomp's BeforeCardPlayed isn't followed", Assert.Single(Played(Board(CardId.Stomp), PlayOf(SimCardType.Attack))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.Stomp), PlayOf(SimCardType.Skill))).CostsUnknown);
    }

    /// <summary>An attack of yours at the enemy, made by you or by your Osty.</summary>
    private static SimPlay AttackBy(bool osty)
    {
        var play = PlayOf(SimCardType.Attack);
        play.TargetId = 0;
        play.IsAttack = true;
        play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move) { Fixed = true }) { ByOsty = osty });
        return play;
    }

    [Fact]
    public void FlattensCostIsUnknownOnlyAfterItsOwnersOstyAttacks()
    {
        // AfterAttack: ReduceCost() if command.Attacker is there and is base.Owner.Osty (decision #530: HookFact.AttackerIsOwnersOsty); before, after
        // any attack.
        var board = Board(CardId.Flatten);
        board.You.OstyHp = 10;
        board.You.OstyMaxHp = 10;
        Assert.Contains("Flatten's AfterAttack isn't followed", Assert.Single(Played(board, AttackBy(osty: true))).CostsUnknown);
        Assert.Null(Assert.Single(Played(board, AttackBy(osty: false))).CostsUnknown);
    }

    [Fact]
    public void MelancholysCostIsUnknownAfterAPetsDeath()
    {
        // Its AfterDeath (any creature's death not held back) hears a pet's too: CreatureCmd.Kill runs Hook.AfterDeath for every creature it kills,
        // Osty killed by a card (Sacrifice's KillOstyAction) as much as an enemy (decision #621). Before, a pet's death told no one.
        var board = Board(CardId.Melancholy);
        board.You.WithOsty(hp: 10);
        board.You.OstyMaxHp = 10;
        var kill = new SimPlay { Name = "Sacrifice", HandCard = 7, HandDelta = 0, Body = { new KillOstyAction() } };
        var killed = Assert.Single(Played(board, kill));
        Assert.Equal(0, killed.You.OstyHp);
        Assert.Contains("Melancholy's AfterDeath isn't followed", killed.CostsUnknown);
        var without = Board(card: null);
        without.You.WithOsty(hp: 10);
        Assert.Null(Assert.Single(Played(without, kill)).CostsUnknown);
    }

    [Fact]
    public void BansheesCrysCostIsUnknownOnlyAfterItsOwnersEtherealCard()
    {
        // AfterCardPlayed: AddThisCombat(-Energy) if cardPlay.Card.Owner == base.Owner and its Keywords hold Ethereal (decision #524).
        Assert.Contains("BansheesCry's AfterCardPlayed isn't followed", Assert.Single(Played(Board(CardId.BansheesCry), PlayOf(SimCardType.Skill, ethereal: true))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.BansheesCry), PlayOf(SimCardType.Skill))).CostsUnknown);
    }

    [Fact]
    public void RocketPunchsCostIsUnknownOnlyAfterAStatusItsOwnerMakes()
    {
        // AfterCardGeneratedForCombat: AddUntilPlayed(-1) if creator == base.Owner, card.Owner == base.Owner and card.Type == Status (decision #524).
        SimPlay Makes(SimCardType type) => new()
        {
            Name = "makes", HandCard = 7, HandDelta = 0,
            Body = { new CardEventAction(CardEvent.Generated, Count: 1) { JoinsHand = true, Card = new SimCard("Made", type), MadeCard = "Made" } },
        };
        Assert.Contains("RocketPunch's AfterCardGeneratedForCombat isn't followed", Assert.Single(Played(Board(CardId.RocketPunch), Makes(SimCardType.Status))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(CardId.RocketPunch), Makes(SimCardType.Attack))).CostsUnknown);
    }

    [Fact]
    public void NormalitysAnswerToAnAutoPlayOfItsOwnersCardIsUnknown()
    {
        Assert.IsType<ReadModel>(SimModels.Get(CardId.Normality.Name));
        var state = Board(CardId.Normality);
        Assert.False(SimEngine.Run(state).AnyUnmodelled);
        state.You.Stampede = 1;
        Assert.Contains(SimEngine.Run(state).Branches, branch => branch.Unmodelled?.Contains("Normality's ShouldPlay isn't followed", StringComparison.Ordinal) == true);
        var plain = Board(card: null);
        plain.You.Stampede = 1;
        Assert.False(SimEngine.Run(plain).AnyUnmodelled);
        // Decision #524: another player's card plays (card.Owner != base.Owner: true), whatever its pile; asked of its owner's card, unknown.
        var normality = SimModels.Get(CardId.Normality.Name)!;
        var asked = Board(CardId.Normality);
        Assert.True(normality.ShouldPlay(asked, Who.You, PlayOf(SimCardType.Attack, owner: Who.Teammate(0)).Card!));
        Assert.Null(asked.Unmodelled);
        Assert.True(normality.ShouldPlay(asked, Who.You, PlayOf(SimCardType.Attack).Card!));
        Assert.Contains("Normality's ShouldPlay isn't followed", asked.Unmodelled);
    }

    [Fact]
    public void EnthralledLetsEveryAutoPlayPlay()
    {
        // Its ShouldPlay is false only for a play from the hand (autoPlayType None: CardModel.CanPlay's), never asked by an auto-play (decision #524): run, true.
        var state = Board(CardId.Enthralled);
        state.You.Stampede = 1;
        var run = SimEngine.Run(state);
        Assert.False(run.AnyUnmodelled);
        var plain = Board(card: null);
        plain.You.Stampede = 1;
        static IEnumerable<string> Outcomes(SimOutcome branches) =>
            branches.Branches.Select(branch => $"{branch.You.Hp}/{branch.Enemies[0].Hp}/{branch.You.Block}").OrderBy(outcome => outcome, StringComparer.Ordinal);
        Assert.Equal(Outcomes(SimEngine.Run(plain)), Outcomes(run));
    }

    [Fact]
    public void CostsLeftUnknownPartWayKeepABranchApart()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        var other = state.Clone();
        other.CostsUnknown = "a cost the simulation doesn't follow";
        Assert.NotEqual(state.Key(), other.Key());
    }
}
