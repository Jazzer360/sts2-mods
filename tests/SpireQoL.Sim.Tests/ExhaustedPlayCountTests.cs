using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Drum of Battle's energy as it's exhausted (decision #534): DrumOfBattle.AfterCardExhausted asks its own GeneratePlayCount(base.CombatState, null)
/// at that moment, how many times it would be played now (its enchantment's replays + 1, then Hook.ModifyCardPlayCount for Drum itself, then
/// AfterModifyingCardPlayCount for each listener that changed it), and gains its Energy that many times. With Burst (Drum is a Skill) or Duplication
/// pending, exhausting it uses one up and gives its energy twice; Echo Form adds one while fewer first plays than its amount have started this turn
/// (the card exhausting it among them); Glam and Spiral add their replays. The engine gave it once and used nothing up. Confirmed in game by the
/// owner (2026-12-04): with 2 Echo Form and an upgraded True Grit as the turn's first card, exhausting Drum of Battle gave its energy twice.
/// How many times is the hook's shape, read from its code (decision #536: SimExhaustTimes), never assumed.
/// </summary>
public class ExhaustedPlayCountTests
{
    private static ExhaustingCard Drum(int id, int replays = 0) => new(HandCard: id, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount, replays);

    private static SimState Hand(params ExhaustingCard[] exhausting)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.HandCount = 3;
        state.You.ExhaustingInHand = exhausting.ToList();
        return state;
    }

    /// <summary>The branches right after the play (before your turn ends, which takes Burst and the others off).</summary>
    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var after, out _);
        return after;
    }

    /// <summary>An Attack played from your hand (id 7) that exhausts every other card of your hand (Fiend Fire's take).</summary>
    private static SimPlay FiendFire() => new()
    {
        Name = "Exhauster", IsAttack = true, HandCard = 7, HandDelta = -3,
        Card = new SimCardPlay(new SimCard("Exhauster", SimCardType.Attack) { HandId = 7 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new CardEventAction(CardEvent.Exhausted, 2) { Indirect = true }, new ExhaustFromHandAction(ExhaustPick.All) },
    };

    [Fact]
    public void WithNothingThatChangesThePlayCountItsEnergyIsOnce()
    {
        var branch = Assert.Single(Played(Hand(Drum(id: 21)), FiendFire()));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(2, branch.You.Energy);
    }

    [Fact]
    public void AnEtherealOneIsAnotherBranch()
    {
        // Decision #945: branches whose Drum of Battle gives its energy as the turn ends in one only aren't one branch, one card in hand or two.
        foreach (var others in new[] { Array.Empty<ExhaustingCard>(), new[] { Drum(id: 23) } })
        {
            var keys = new[] { Drum(id: 21), Drum(id: 21) with { Ethereal = true }, Drum(id: 21) with { EtherealByPasses = SimHexTests.HexedCard() } }
                .Select(drum => Hand(others.Prepend(drum).ToArray()).Key()).ToList();
            Assert.Equal(3, keys.Distinct().Count());
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AnEtherealOneGivesItsEnergyAsYourTurnEnds(bool ofItsOwn, bool hexed)
    {
        // Decision #945: CombatManager.DoTurnEnd exhausts the Ethereal cards of your hand (CardCmd.Exhaust, causedByEthereal), and its AfterCardExhausted asks
        // only that the card is itself. Hex's own cards are Ethereal only while Hex is on you.
        var state = Hand(Drum(id: 21) with { Ethereal = ofItsOwn, EtherealByPasses = ofItsOwn ? null : SimHexTests.HexedCard() }, Drum(id: 23));
        state.You.Fading = 1;
        if (!ofItsOwn) state.You.KeywordFading = new[] { SimHexTests.HexedCard() };
        if (hexed && !ofItsOwn) state.You.Powers = state.You.Powers.With(PowerId.Hex, 1);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(hexed ? 2 : 0, branch.You.Energy);
    }

    [Fact]
    public void BurstGivesItTwiceAndIsSpent()
    {
        var state = Hand(Drum(id: 21));
        state.You.Powers = state.You.Powers.With(PowerId.Burst, 1);
        var branch = Assert.Single(Played(state, FiendFire()));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(4, branch.You.Energy);
        Assert.False(branch.You.Powers.Has(PowerId.Burst));
    }

    [Fact]
    public void DuplicationGivesItTwiceAndIsSpent()
    {
        var state = Hand(Drum(id: 21));
        state.You.Powers = state.You.Powers.With(PowerId.Duplication, 1);
        var branch = Assert.Single(Played(state, FiendFire()));
        Assert.Null(branch.Unmodelled);
        // One charge: the Attack that exhausts Drum asks first, as it's played (doubled, the charge used up); none is left when Drum is exhausted.
        Assert.Equal(2, branch.You.Energy);
        Assert.False(branch.You.Powers.Has(PowerId.Duplication));
        // Two charges: one used up by the Attack as it's played, the other by exhausting Drum, which gives its energy twice.
        var twice = Hand(Drum(id: 21));
        twice.You.Powers = twice.You.Powers.With(PowerId.Duplication, 2);
        var both = Assert.Single(Played(twice, FiendFire()));
        Assert.Equal(4, both.You.Energy);
        Assert.False(both.You.Powers.Has(PowerId.Duplication));
    }

    [Fact]
    public void EchoFormCountsTheCardsStartedThisTurnTheExhaustingOneAmongThem()
    {
        // Echo Form 1: the Attack that exhausts the Drum is the turn's first card, started (CardPlaysStarted) before the Drum's GeneratePlayCount
        // asks: nothing left for the Drum. Echo Form 2: one left, the Drum's energy twice.
        var firstPlaysStarted = new HistoryQuery(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.FirstInSeries };
        var once = Hand(Drum(id: 21));
        once.History = new[] { firstPlaysStarted };
        once.You.Powers = once.You.Powers.With(PowerId.EchoForm, 1);
        Assert.Equal(2, Assert.Single(Played(once, FiendFire())).You.Energy);
        var twice = Hand(Drum(id: 21));
        twice.History = new[] { firstPlaysStarted };
        twice.You.Powers = twice.You.Powers.With(PowerId.EchoForm, 2);
        Assert.Equal(4, Assert.Single(Played(twice, FiendFire())).You.Energy);
    }

    [Fact]
    public void AModifierWhoseTestDrumFailsLeavesItOnceAndIsntUsedUp()
    {
        // One-Two Punch (Attacks) and Signal Boost (Powers) ask the card's type: Drum is a Skill, and so is the card exhausting it here.
        var state = Hand(Drum(id: 21));
        state.You.Powers = state.You.Powers.With(PowerId.OneTwoPunch, 1).With(PowerId.SignalBoost, 1);
        var exhauster = FiendFire();
        exhauster.IsAttack = false;
        exhauster.Card = exhauster.Card! with { Card = exhauster.Card.Card with { Type = SimCardType.Skill } };
        var branch = Assert.Single(Played(state, exhauster));
        Assert.Equal(2, branch.You.Energy);
        Assert.True(branch.You.Powers.Has(PowerId.OneTwoPunch));
        Assert.True(branch.You.Powers.Has(PowerId.SignalBoost));
    }

    [Fact]
    public void ThrowingAxeIsUsedByTheCardPlayedBeforeDrumIsExhausted()
    {
        // Throwing Axe adds one to the first card play of the fight and is used then (UsedThisCombat): the Attack exhausting Drum asked first.
        var state = Hand(Drum(id: 21));
        state.You.Relics = state.You.Relics.With(RelicId.ThrowingAxe, amount: 0, data: 0);
        Assert.Equal(2, Assert.Single(Played(state, FiendFire())).You.Energy);
    }

    [Fact]
    public void AnEnchantmentsReplaysAreItsPlaysToo()
    {
        // Spiral's replay (GetEnchantedReplayCount, read live at the board): two plays, twice the energy.
        var branch = Assert.Single(Played(Hand(Drum(id: 21, replays: 1)), FiendFire()));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(4, branch.You.Energy);
    }

    [Fact]
    public void ItsOwnExhaustAfterItsPlayWithAReplayingEnchantmentIsUnknown()
    {
        // Played, then sent to the exhaust pile (its own Exhaust): Glam's replay may be spent by the play, so its exhaust's count isn't known.
        var drum = new SimCard("DrumOfBattle", SimCardType.Skill) { ExhaustsSelf = true, ExhaustEnergy = 2, ExhaustTimes = SimExhaustTimes.PlayCount, ExhaustReplays = 1 };
        var play = new SimPlay
        {
            Name = "DrumOfBattle", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(drum, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            After = { new ExhaustedEnergyAction(drum, Energy: 2, Player: Who.You) },
        };
        var outcome = SimEngine.Run(Hand(), play);
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.OwnExhaustReplaysUnknown, branch.Unmodelled));
    }

    [Fact]
    public void AHookReadAsOnceGivesItOnceAndUsesNothingUp()
    {
        // Decision #536: how many times is its hook's shape, read from its code. A hook that gains its energy once (no GeneratePlayCount) asks no
        // listener: Burst stays.
        var state = Hand(Drum(id: 21) with { Times = SimExhaustTimes.Once });
        state.You.Powers = state.You.Powers.With(PowerId.Burst, 1);
        var branch = Assert.Single(Played(state, FiendFire()));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(2, branch.You.Energy);
        Assert.True(branch.You.Powers.Has(PowerId.Burst));
    }

    [Fact]
    public void AHookWhoseShapeIsntReadIsUnknown()
    {
        // Decision #536: neither once nor once for each play its count gives (a game patch changed it): the energy given is unknown, never a guess.
        var branch = Assert.Single(Played(Hand(Drum(id: 21) with { Times = SimExhaustTimes.Unread }), FiendFire()));
        Assert.Equal(SimEngine.ExhaustTimesUnread, branch.Unmodelled);
        // Its own exhaust after its play likewise; and a hook read as once asks no play count, so a replaying enchantment leaves it known.
        var unread = new SimCard("DrumOfBattle", SimCardType.Skill) { ExhaustsSelf = true, ExhaustEnergy = 2 };
        Assert.All(SimEngine.Run(Hand(), OwnExhaust(unread)).Branches, after => Assert.Equal(SimEngine.ExhaustTimesUnread, after.Unmodelled));
        var once = unread with { ExhaustTimes = SimExhaustTimes.Once, ExhaustReplays = 1 };
        Assert.All(SimEngine.Run(Hand(), OwnExhaust(once)).Branches, after => Assert.Null(after.Unmodelled));
    }

    private static SimPlay OwnExhaust(SimCard drum) => new()
    {
        Name = "DrumOfBattle", HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(drum, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        After = { new ExhaustedEnergyAction(drum, Energy: 2, Player: Who.You) },
    };
}
