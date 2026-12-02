using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Hex (decision #85; read from its code, decision #481, decompile: HexPower, both branches). While it's on you, your Hexed cards are Ethereal
/// (TryModifyKeywordsInCombat, asked again as your turn ends: SimEngine.KeywordAdded). It's removed when the enemy that cast it dies (AfterDeath), and the
/// Ethereal goes with it: those cards don't exhaust at the end of your turn. Ethereal of a card's own (or Music Box's) stays.
/// </summary>
public class SimHexTests
{
    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hits.ToList() };

    private static SimPlay Strike(int target, int damage)
        => new() { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1 };

    /// <summary>A Hexed card of yours, by its facts.</summary>
    internal static SimCard HexedCard(SimCardType type = SimCardType.Skill) => new("", type) { Affliction = SimAffliction.Hexed, Ethereal = true };

    /// <summary>Hex on you, cast by <paramref name="caster"/>, and <paramref name="cards"/> cards in your hand Ethereal only through it.</summary>
    internal static void Hexed(SimState state, int caster, int cards)
    {
        state.You.Powers = state.You.Powers.With(PowerId.Hex, amount: 2, data: DataCreature.Of(caster));
        state.You.KeywordFading = Enumerable.Range(0, cards).Select(_ => HexedCard()).ToList();
    }

    /// <summary>
    /// In game (the Knights elite): Spectral Knight (1) cast Hex, Magi Knight (2) is at 6 with a big attack, Charon's Ashes
    /// deals 3 to every enemy per card exhausted, two Hexed cards in hand.
    /// </summary>
    private static SimState Knights()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 5, hits: 10), Enemy(id: 2, hp: 6, hits: 35) } };
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        state.You.Fading = 2;
        Hexed(state, caster: 1, cards: 2);
        return state;
    }

    [Fact]
    public void HexIsReadFromItsCode() => Assert.IsType<ReadModel>(SimModels.Get(PowerId.Hex.Name));

    [Fact]
    public void HexedCardsExhaustWhileTheCasterLives()
    {
        var outcome = SimEngine.Run(Knights());
        Assert.True(outcome.DeadInAll(enemyId: 1));
        Assert.True(outcome.DeadInAll(enemyId: 2));
    }

    [Fact]
    public void KillingTheCasterEndsTheirEthereal()
    {
        // The caster dies before your turn ends: Hex goes, the cards stay in hand, and Charon's Ashes doesn't fire.
        var outcome = SimEngine.Run(Knights(), Strike(target: 1, damage: 9));
        Assert.True(outcome.DeadInAll(enemyId: 1));
        Assert.False(outcome.DeadInAny(enemyId: 2));
        Assert.Equal(35, outcome.TakenMax);
    }

    [Fact]
    public void StampedeKillingTheCasterEndsTheirEthereal()
    {
        // The auto-play phase comes before the Ethereal exhausts: a Stampede pick that kills the caster ends them too.
        var state = Knights();
        state.You.Stampede = 1;
        state.You.AutoHand = new()
        {
            new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { Strike1(target: 1, hand: 11), Strike1(target: 2, hand: 11) } },
        };
        var outcome = SimEngine.Run(state);
        // Aimed at the caster (1): it dies, the cards stay, Magi Knight lives. Aimed at Magi Knight (2): it dies, and so does the caster.
        Assert.Equal(0.5, outcome.DeadChance(enemyId: 2), 3);
        Assert.True(outcome.DeadInAll(enemyId: 1));
    }

    private static SimPlay Strike1(int target, int hand)
    {
        var play = Strike(target, damage: 9);
        play.HandCard = hand;
        return play;
    }

    [Fact]
    public void TheirOwnEtherealStillExhausts()
    {
        // One card Ethereal of its own, one only through Hex: with the caster dead, one still exhausts (3 to Magi Knight).
        var state = Knights();
        state.You.KeywordFading = new[] { HexedCard() };
        state.Enemies[1].Hp = 3;
        var outcome = SimEngine.Run(state, Strike(target: 1, damage: 9));
        Assert.True(outcome.DeadInAll(enemyId: 2));
    }

    [Fact]
    public void PlayingAHexedCardTakesItOffTheCount()
    {
        // Played: it's no longer in hand to exhaust or to lose its Ethereal.
        var state = Knights();
        var play = Strike(target: 1, damage: 9);
        play.FadingDelta = -1;
        play.KeywordFadingLeaves = HexedCard();
        state.You.Fading = 3; // one more of its own
        state.Enemies[1].Hp = 3;
        var outcome = SimEngine.Run(state, play);
        Assert.True(outcome.DeadInAll(enemyId: 2)); // the card of its own exhausts: 3
    }

    [Fact]
    public void HexTakenOffEndsTheirEtherealWhoeverRemovesIt()
    {
        // Hex isn't on you (gone as the board is read: nothing grants Ethereal), so its Hexed cards stay in hand: Magi Knight lives.
        var state = Knights();
        state.You.Powers = state.You.Powers.Without(PowerId.Hex);
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.DeadInAny(enemyId: 2));
    }

    [Fact]
    public void AHexedCardOfATeammatesIsAskedForThem()
    {
        // Hex on you doesn't make a teammate's Hexed card Ethereal (card.Owner != base.Owner.Player): the pass asked of their card adds none.
        var state = Knights();
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 40, HandCount = 2 });
        Assert.True(SimEngine.KeywordAdded(state, Who.You, HexedCard(), SimKeyword.Ethereal));
        Assert.False(SimEngine.KeywordAdded(state, Who.Teammate(teammateIndex: 0), HexedCard(), SimKeyword.Ethereal));
        Assert.False(SimEngine.KeywordAdded(state, Who.You, new SimCard("", SimCardType.Skill), SimKeyword.Ethereal));
    }
}
