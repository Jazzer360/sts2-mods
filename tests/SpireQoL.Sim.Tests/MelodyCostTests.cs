using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cho Limbs' and Coda's own cost read from their code as card listeners (decision #540): TryModifyEnergyCostInCombat, card == this and its cost above 0,
/// takes 2 off once a Wah or Ki melody was played this turn (ChoLimbs.HasWahOrKiMelody), or 2 for each melody played this turn (Coda: 2 *
/// MelodyCmd.MelodiesThisTurn, a Wah, a Cho and a Ki each once), never below 0, the melodies their owner's (CardPlaysStarted this turn, by its player).
/// A board with either in a pile had every hand card's live cost unknown (SimState.CostsUnknown).
/// </summary>
public class MelodyCostTests
{
    private static SimHandCard Costed(int id, string name, SimCardType type, int cost, SimCard? facts = null, params SimPlay[] plays) => new()
    {
        Id = id, Name = name, IsAttack = type == SimCardType.Attack, Cost = cost, LocalCost = cost, Card = facts ?? new SimCard(name, type), Plays = plays.ToList(),
    };

    private static SimHandCard ChoLimbs(int cost = 2) => Costed(id: 3, CardId.ChoLimbs.Name, SimCardType.Skill, cost);

    private static SimHandCard Coda(int cost = 6) => Costed(id: 4, CardId.Coda.Name, SimCardType.Attack, cost);

    /// <summary>A board with a Cho Limbs and a Coda in your piles, and the melodies played this turn (a play started of each tag given).</summary>
    private static SimState Board(params SimCardTag[] melodies)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 30, Hits = { 4 } } } };
        state.You.Cards = state.You.Cards.With(CardId.ChoLimbs, amount: 1).With(CardId.Coda, amount: 1);
        foreach (var melody in melodies) state.You.Turn = SimKeys.CountPlay(state.You.Turn, PlayStage.Started, SimCardType.Skill, new[] { melody });
        return state;
    }

    [Fact]
    public void BothAreReadAsCardListeners()
    {
        Assert.True(Assert.IsType<ReadModel>(SimModels.Get(CardId.ChoLimbs.Name)).ListensAsACard);
        Assert.True(Assert.IsType<ReadModel>(SimModels.Get(CardId.Coda.Name)).ListensAsACard);
    }

    [Fact]
    public void ChoLimbsCostsTwoLessAfterAWahOrAKi()
    {
        Assert.Equal(2, SimEngine.HandCost(Board(), Who.You, ChoLimbs()));
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Wah), Who.You, ChoLimbs()));
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Ki), Who.You, ChoLimbs()));
        // A Cho isn't one it asks for; two of its melodies take 2 off once.
        Assert.Equal(2, SimEngine.HandCost(Board(SimCardTag.Cho), Who.You, ChoLimbs()));
        Assert.Equal(1, SimEngine.HandCost(Board(SimCardTag.Wah, SimCardTag.Ki), Who.You, ChoLimbs(cost: 3)));
    }

    [Fact]
    public void CodaCostsTwoLessForEachMelody()
    {
        Assert.Equal(6, SimEngine.HandCost(Board(), Who.You, Coda()));
        Assert.Equal(4, SimEngine.HandCost(Board(SimCardTag.Wah), Who.You, Coda()));
        Assert.Equal(2, SimEngine.HandCost(Board(SimCardTag.Wah, SimCardTag.Cho), Who.You, Coda()));
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki), Who.You, Coda()));
        // Each melody counts once, however many times it was played.
        Assert.Equal(4, SimEngine.HandCost(Board(SimCardTag.Ki, SimCardTag.Ki), Who.You, Coda()));
        // Never below 0.
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Wah, SimCardTag.Cho), Who.You, Coda(cost: 3)));
    }

    [Fact]
    public void ACostOfZeroStaysAsItIs()
    {
        // originalCost <= 0: false, nothing changed (a cost made 0 by an earlier pass stays 0).
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Wah), Who.You, ChoLimbs(cost: 0)));
        Assert.Equal(0, SimEngine.HandCost(Board(SimCardTag.Wah, SimCardTag.Ki), Who.You, Coda(cost: 0)));
    }

    [Fact]
    public void AnotherCardsCostIsntChanged()
    {
        // card != this: a Strike's cost is its own, whatever the melodies, and no history is asked for it.
        var strike = Costed(id: 5, "Strike", SimCardType.Attack, cost: 2);
        var state = Board(SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki);
        Assert.Equal(2, SimEngine.HandCost(state, Who.You, strike));
        Assert.Null(state.Unmodelled);
    }

    [Fact]
    public void ATeammatesMelodiesAndCopiesAreTheirs()
    {
        // Their Wah doesn't count for your Cho Limbs (e.CardPlay.Player == player: its owner's), and their Cho Limbs answers only for their own copies.
        var state = Board();
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, Cards = CardSet.Empty.With(CardId.ChoLimbs, amount: 1) };
        mate.Turn = SimKeys.CountPlay(mate.Turn, PlayStage.Started, SimCardType.Attack, new[] { SimCardTag.Wah });
        state.Teammates.Add(mate);
        Assert.Equal(2, SimEngine.HandCost(state, Who.You, ChoLimbs()));
        Assert.Equal(0, SimEngine.HandCost(state, Who.Teammate(teammateIndex: 0), ChoLimbs()));
        // Without one in their piles, nothing of yours answers for their card.
        var yoursOnly = Board(SimCardTag.Wah);
        yoursOnly.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        Assert.Equal(2, SimEngine.HandCost(yoursOnly, Who.Teammate(teammateIndex: 0), ChoLimbs()));
    }

    [Fact]
    public void ACardWhoseClassOnlyARollOrAPickKnowsIsUnknown()
    {
        // A card made at random (Calamity's) or known only by your pick: whether it's this card isn't followed.
        var state = Board(SimCardTag.Wah);
        SimEngine.HandCost(state, Who.You, Costed(id: 6, "Random", SimCardType.Skill, cost: 2, new SimCard("Random", SimCardType.Skill) { RandomClass = true }));
        Assert.Contains(CardId.ChoLimbs.Name, state.Unmodelled ?? "", StringComparison.Ordinal);
        var picked = Board(SimCardTag.Wah);
        SimEngine.HandCost(picked, Who.You, Costed(id: 6, "Picked", SimCardType.Skill, cost: 2, new SimCard("Picked", SimCardType.Skill) { Picked = true }));
        Assert.Equal(ReadModel.PickedClassUnread, picked.Unmodelled);
    }

    [Fact]
    public void SimpletonPicksTheCheapestByItsOwnCost()
    {
        // A Strike costing 1 that kills, a Cho Limbs costing 2 that blocks: Simpleton plays the Strike. After a Wah this turn Cho Limbs costs 0: it plays
        // Cho Limbs and the enemy lives. Both known: a board with Cho Limbs in it had the pick unknown.
        SimState Turn(params SimCardTag[] melodies)
        {
            var state = Board(melodies);
            state.Enemies[0].Hp = 6;
            state.You.Simpleton = 1;
            state.You.AutoHand = new()
            {
                Costed(id: 11, "Strike", SimCardType.Attack, cost: 1, plays: new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = 6 }, Hits = 1, HandCard = 11, HandDelta = -1 }),
                Costed(id: 12, CardId.ChoLimbs.Name, SimCardType.Skill, cost: 2, plays: new SimPlay { Name = "Cho Limbs", BlockAmount = 5, BlockGains = 2, HandCard = 12, HandDelta = -1 }),
            };
            return state;
        }
        var plain = SimEngine.Run(Turn());
        Assert.True(plain.DeadInAll(enemyId: 1));
        Assert.All(plain.Branches, branch => Assert.Null(branch.Unmodelled));
        var afterWah = SimEngine.Run(Turn(SimCardTag.Wah));
        Assert.False(afterWah.DeadInAny(enemyId: 1));
        Assert.All(afterWah.Branches, branch => Assert.Null(branch.Unmodelled));
    }
}
