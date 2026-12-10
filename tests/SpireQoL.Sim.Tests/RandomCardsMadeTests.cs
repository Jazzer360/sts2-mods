using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards of a type made at random into a hand (decision #268: MakeRandomInHandStep, Calamity's CardFactory.GetForCombat of its owner's character's
/// Attacks): each joins the hand and is told to Hook.AfterCardGeneratedForCombat in turn, a card of that type whose class is the roll's, so a test of
/// its class is unknown, never a certainty.
/// </summary>
public class RandomCardsMadeTests
{
    private static SimState Board()
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.HandCount = 2;
        return state;
    }

    [Fact]
    public void CalamityMakesItsAmountOfRandomAttacksOnAnAttack()
    {
        // CalamityPower: BeforeCardPlayed binds an Attack of its owner's; AfterCardPlayed makes base.Amount Attacks into their hand.
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Calamity, amount: 2);
        var after = Assert.Single(After(state, Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 6))));
        Assert.Equal(4, after.You.HandCount);
        Assert.True(after.Fired.Has(PowerId.Calamity.Name));
        Assert.Null(after.Unmodelled);
        // A Skill isn't bound: nothing made.
        var skill = Assert.Single(After(Board().WithPower(PowerId.Calamity, amount: 2), Play(Card("Defend", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 5))));
        Assert.Equal(2, skill.You.HandCount);
        Assert.False(skill.Fired.Has(PowerId.Calamity.Name));
    }

    [Fact]
    public void ARandomCardsClassIsUnknownToAHookThatTestsIt()
    {
        // A created-card hook asking `card is Shiv` of a card made at random: the roll decides it, so the simulation is unknown.
        var asksShiv = new HookTest("Test.AfterCardGeneratedForCombat:0001", new HookFactValue(HookFact.CardIs) { Of = CardId.Shiv.Name });
        var model = new ReadModel(new ModelSpec("TestShivPower", ModelKind.Power, new[] { new HookProgram(HookName.AfterCardGeneratedForCombat, new HookStep[] { new DrawStep(new HookConstant(1m)) { When = asksShiv } }) }));
        var state = Board().WithPower(new PowerId("TestShivPower"), amount: 1);
        state.EventCard = new SimCard("", SimCardType.Attack) { RandomClass = true };
        var after = Assert.Single(model.AfterCardEvent(state, Who.You, CardEvent.Generated, Who.You));
        Assert.NotNull(after.Unmodelled);
        // A card whose class is known is answered.
        var known = Board().WithPower(new PowerId("TestShivPower"), amount: 1);
        known.EventCard = new SimCard(CardId.Shiv.Name, SimCardType.Attack);
        Assert.Null(Assert.Single(model.AfterCardEvent(known, Who.You, CardEvent.Generated, Who.You)).Unmodelled);
    }

    private static readonly SimCardPool Colorless = new(new[] { new SimPoolCard("Finesse", SimCardType.Skill, Array.Empty<SimCardTag>()), new SimPoolCard("Panache", SimCardType.Power, Array.Empty<SimCardTag>()) });
    private static readonly SimCardPool Attacks = new(new[] { new SimPoolCard("Bash", SimCardType.Attack, new[] { SimCardTag.Strike }), new SimPoolCard("Clash", SimCardType.Attack, Array.Empty<SimCardTag>()) });

    /// <summary>A power that makes two random cards of its pool into its owner's hand before its hand draw (Spectrum Shift's roll, as its code reads).</summary>
    private static ReadModel Roller(SimCardType type, SimCardPool? pool) => new(new ModelSpec("TestRollPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeHandDraw, new HookStep[] { new MakeRandomInHandStep(new HookConstant(2m), type) { Cards = pool == null ? null : new SimPoolSource(pool) } }),
    }));

    private static readonly HistoryQuery MadeAttacks = new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { CardType = SimCardType.Attack };
    private static readonly HistoryQuery MadeStrikes = MadeAttacks with { CardType = SimCardType.None, CardTag = SimCardTag.Strike };

    private static SimState Rolled(SimCardType type, SimCardPool? pool)
    {
        var state = Board().WithPower(PowerId.Smokestack, amount: 3).WithPower(PowerId.AllIsWell, amount: 4);
        state.History = new[] { MadeAttacks, MadeStrikes };
        return Assert.Single(Roller(type, pool).BeforeHandDraw(state, Who.You, Who.You));
    }

    [Fact]
    public void ARelicOrPowersRollCarriesItsPoolToTheHooksAndTheLog()
    {
        // Decision #686: a relic's or power's roll (Spectrum Shift's colorless cards, Calamity's Attacks) carries the pool its code reads: a created-card hook
        // asking its type or class (Smokestack's Status, All Is Well's Sadness) is what every card of it answers, and so is the fight's log.
        var colorless = Rolled(SimCardType.None, Colorless);
        Assert.Null(colorless.Unmodelled);
        Assert.Equal(4, colorless.You.HandCount);
        Assert.Equal(50, colorless.Enemy(id: 0)!.Hp); // no Status
        Assert.Equal(0, colorless.You.Block);          // no Sadness
        Assert.Equal(0, SimEngine.HistoryCount(colorless, Who.You, MadeAttacks));
        // An Attack pool (Calamity's): every card made is an Attack to the log; whether it's a Strike, the roll decides.
        var attacks = Rolled(SimCardType.Attack, Attacks);
        Assert.Equal(2, SimEngine.HistoryCount(attacks, Who.You, MadeAttacks));
        Assert.Null(SimEngine.HistoryCount(attacks, Who.You, MadeStrikes));
        // No pool read: a roll of no one type is unknown to a hook asking its type, never "no"; one of a type (Calamity's Attacks as the simulator tests read
        // them) answers by its type, and is unknown to the log.
        Assert.Equal(ReadModel.MadeTypeUnread, Rolled(SimCardType.None, pool: null).Unmodelled);
        var typed = Rolled(SimCardType.Attack, pool: null);
        Assert.Equal(50, typed.Enemy(id: 0)!.Hp);
        Assert.NotNull(typed.Unmodelled); // All Is Well: whether an Attack of no pool read is a Sadness isn't known to it
        Assert.Null(SimEngine.HistoryCount(typed, Who.You, MadeAttacks));
    }

    /// <summary>
    /// "Your character's" pool as a read model reads it (decision #694): every character's cards for an owner whose character isn't known (a superset: a
    /// Status among them, and a character who keeps none of a kind in some run, so its fewest is 0), the owner's character's own where the simulation
    /// knows it (SimPlayer.Character): only Attacks here, two in every run.
    /// </summary>
    private static readonly SimPoolSource YourCharacters = new(character => character == "Ironclad"
        ? new SimCardPool(Attacks.Cards) { Least = 2 }
        : new SimCardPool(Attacks.Cards.Append(new SimPoolCard("Slimed", SimCardType.Status, Array.Empty<SimCardTag>())).ToList()));

    private static SimState RolledFor(string? character, int count)
    {
        var model = new ReadModel(new ModelSpec("TestRollPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.BeforeHandDraw, new HookStep[] { new MakeRandomInHandStep(new HookConstant(count), SimCardType.None) { UpToPool = true, Cards = YourCharacters } }),
        }));
        var state = Board().WithPower(PowerId.Smokestack, amount: 3);
        state.You.Character = character;
        state.History = new[] { MadeAttacks };
        return Assert.Single(model.BeforeHandDraw(state, Who.You, Who.You));
    }

    [Fact]
    public void ARollOfYourCharactersPoolIsYourCharactersWhereTheSimulationKnowsIt()
    {
        // The owner's character known: its pool keeps two cards in every run, all Attacks: a roll of two is made, Smokestack (a Status made) settled as not
        // acting, two Attacks to the log.
        var known = RolledFor(character: "Ironclad", count: 2);
        Assert.Null(known.Unmodelled);
        Assert.Equal(4, known.You.HandCount);
        Assert.Equal(50, known.Enemy(id: 0)!.Hp);
        Assert.Equal(2, SimEngine.HistoryCount(known, Who.You, MadeAttacks));
        // Its character not known: every character's pool, whose fewest cards can't be told, so how many the roll makes isn't known.
        Assert.NotNull(RolledFor(character: null, count: 2).Unmodelled);
        // Another character's pool is theirs, not Ironclad's (here one whose fewest can't be told): unknown.
        Assert.NotNull(RolledFor(character: "Silent", count: 1).Unmodelled);
        // A roll past the owner's pool's fewest is unknown even where it's known.
        Assert.NotNull(RolledFor(character: "Ironclad", count: 3).Unmodelled);
    }

    [Fact]
    public void APoolSourceResolvesEachCharacterOnceAndEveryOwnersWithoutOne()
    {
        var asked = new List<string?>();
        var source = new SimPoolSource(character => { lock (asked) asked.Add(character); return character == null ? Colorless : Attacks; });
        Assert.Same(Attacks, source.For(character: "Ironclad"));
        Assert.Same(Attacks, source.For(character: "Ironclad"));
        Assert.Same(Colorless, source.For(character: null));
        Assert.Same(Colorless, source.Value);
        Assert.Equal(new string?[] { "Ironclad", null }, asked);
    }
}

public class RollThatMayFindNoCardTests
{
    private static readonly SimCardPool Powers = new(new[] { new SimPoolCard("Inflame", SimCardType.Power, Array.Empty<SimCardTag>()), new SimPoolCard("Barricade", SimCardType.Power, Array.Empty<SimCardTag>()) }) { Least = 1 };

    /// <summary>
    /// Creative AI's BeforeHandDraw as its code reads (decision #688): Amount times, the first of a roll of one Power of its owner's pool made into their hand
    /// where it isn't null.
    /// </summary>
    private static ReadModel CreativeAi(SimCardPool? pool) => new(new ModelSpec("TestCreativeAiPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeHandDraw, new HookStep[]
        {
            new RepeatStep(new HookFactValue(HookFact.Amount), new HookStep[]
            {
                new MakeRandomInHandStep(new HookConstant(1m), SimCardType.Power) { UpToPool = true, Cards = pool == null ? null : new SimPoolSource(pool) },
            }),
        }),
    }));

    private static readonly HistoryQuery MadePowers = new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { CardType = SimCardType.Power };

    private static SimState Drawn(SimCardPool? pool, int amount)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(new PowerId("TestCreativeAiPower"), amount);
        state.History = new[] { MadePowers };
        return Assert.Single(CreativeAi(pool).BeforeHandDraw(state, Who.You, Who.You));
    }

    [Fact]
    public void ARollsFirstCardIsMadeEachTimeWherePoolIsSureToHoldOne()
    {
        // Its pool keeps a Power in every run: each of its Amount rounds makes one into your hand, a Power to the log.
        var made = Drawn(Powers, amount: 2);
        Assert.Null(made.Unmodelled);
        Assert.Equal(4, made.You.HandCount);
        Assert.Equal(2, SimEngine.HistoryCount(made, Who.You, MadePowers));
    }

    [Fact]
    public void ARollsFirstCardIsUnknownWhereItsPoolCanRunShortOrIsntRead()
    {
        // A pool that may keep no card in some run (Least 0), or no pool read: whether the card is made isn't known, never "made".
        var shortPool = new SimCardPool(Powers.Cards);
        Assert.NotNull(Drawn(shortPool, amount: 1).Unmodelled);
        Assert.NotNull(Drawn(pool: null, amount: 1).Unmodelled);
        // No rounds: nothing made, nothing unknown.
        var none = Drawn(pool: null, amount: 0);
        Assert.Null(none.Unmodelled);
        Assert.Equal(2, none.You.HandCount);
    }

    /// <summary>
    /// Spectrum Shift's BeforeHandDraw as its code reads (decision #689): CardPileCmd.AddGeneratedCardsToCombat of GetDistinctForCombat(its pool, Amount),
    /// whose TakeRandom(count) gives no more cards than the pool holds.
    /// </summary>
    private static ReadModel DistinctRoll(SimCardPool? pool) => new(new ModelSpec("TestSpectrumShiftPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeHandDraw, new HookStep[]
        {
            new MakeRandomInHandStep(new HookFactValue(HookFact.Amount), SimCardType.Power) { UpToPool = true, Cards = pool == null ? null : new SimPoolSource(pool) },
        }),
    }));

    private static SimState Rolled(SimCardPool? pool, int amount)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(new PowerId("TestSpectrumShiftPower"), amount);
        state.History = new[] { MadePowers };
        return Assert.Single(DistinctRoll(pool).BeforeHandDraw(state, Who.You, Who.You));
    }

    [Fact]
    public void ARollOfDistinctCardsMakesItsCountWherePoolIsSureToHoldThatMany()
    {
        // A pool keeping two cards in every run: a roll of two makes both (each heard as a Power made), a roll of three can find only two in some run, so
        // how many it makes is unknown, never three.
        var two = Rolled(new SimCardPool(Powers.Cards) { Least = 2 }, amount: 2);
        Assert.Null(two.Unmodelled);
        Assert.Equal(4, two.You.HandCount);
        Assert.Equal(2, SimEngine.HistoryCount(two, Who.You, MadePowers));
        var three = Rolled(new SimCardPool(Powers.Cards) { Least = 2 }, amount: 3);
        Assert.NotNull(three.Unmodelled);
        Assert.Equal(2, three.You.HandCount);
        // A pool whose fewest cards can't be told (a filter left out: Least 0), or none read: unknown.
        Assert.NotNull(Rolled(new SimCardPool(Powers.Cards), amount: 1).Unmodelled);
        Assert.NotNull(Rolled(pool: null, amount: 1).Unmodelled);
    }
}

public class PoolHoldsTests
{
    private static readonly SimCardPool Attacks = new(new[] { new SimPoolCard("Bash", SimCardType.Attack, Array.Empty<SimCardTag>()), new SimPoolCard("Clash", SimCardType.Attack, Array.Empty<SimCardTag>()) }) { Least = 2 };

    private static readonly HistoryQuery MadeAttacks = new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { CardType = SimCardType.Attack };

    /// <summary>
    /// Crossbow's AfterSideTurnStart as its code reads (decision #690): if its pool of your character's Attacks is empty, nothing; else one Attack of a roll
    /// of distinct cards of it, free this turn, made into your hand.
    /// </summary>
    private static ReadModel Crossbow(SimCardPool? pool)
    {
        var cards = pool == null ? null : new SimPoolSource(pool);
        return new ReadModel(new ModelSpec("TestCrossbowPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterSideTurnStart, new HookStep[]
            {
                new MakeRandomInHandStep(new HookConstant(1m), SimCardType.Attack) { UpToPool = true, FreeThisTurn = true, Cards = cards, When = new HookPoolHolds("YourCharacter of Attack") { Cards = cards } },
            }),
        }));
    }

    private static SimState TurnStarted(SimCardPool? pool)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(new PowerId("TestCrossbowPower"), 1);
        state.History = new[] { MadeAttacks };
        return Assert.Single(Crossbow(pool).AfterSideTurnStart(state, Who.You));
    }

    [Fact]
    public void ATestThatAPoolHoldsACardHoldsWhereItKeepsOneInEveryRun()
    {
        // Its pool keeps Attacks in every run: the test holds and its Attack joins your hand, an Attack made to the log.
        var made = TurnStarted(Attacks);
        Assert.Null(made.Unmodelled);
        Assert.Equal(3, made.You.HandCount);
        Assert.Equal(1, SimEngine.HistoryCount(made, Who.You, MadeAttacks));
    }

    [Fact]
    public void ATestThatAPoolHoldsACardIsUnknownWhereItCanRunShortOrIsntRead()
    {
        // A pool whose fewest cards can't be told (Least 0), or none read: whether it holds one isn't known, never "it does".
        Assert.NotNull(TurnStarted(new SimCardPool(Attacks.Cards)).Unmodelled);
        Assert.NotNull(TurnStarted(pool: null).Unmodelled);
    }

    /// <summary>
    /// Call of the Void's BeforeHandDraw as its code reads (decision #691): where its pool holds a card, Amount rounds of the first card of a roll of one, given
    /// Ethereal, made into your hand.
    /// </summary>
    private static ReadModel CallOfTheVoid(SimCardPool? pool)
    {
        var cards = pool == null ? null : new SimPoolSource(pool);
        return new ReadModel(new ModelSpec("TestCallOfTheVoidPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.BeforeHandDraw, new HookStep[]
            {
                new RepeatStep(new HookFactValue(HookFact.Amount), new HookStep[]
                {
                    new MakeRandomInHandStep(new HookConstant(1m), SimCardType.None) { UpToPool = true, Ethereal = true, Cards = cards },
                }) { When = new HookPoolHolds("YourCharacter") { Cards = cards } },
            }),
        }));
    }

    [Fact]
    public void EachRoundsCardGivenEtherealJoinsYourHandEthereal()
    {
        // Two rounds: two cards made into your hand, each Ethereal (they exhaust as your turn ends), each a card made to the log.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(new PowerId("TestCallOfTheVoidPower"), 2);
        var made = Assert.Single(CallOfTheVoid(Attacks).BeforeHandDraw(state, Who.You, Who.You));
        Assert.Null(made.Unmodelled);
        Assert.Equal(4, made.You.HandCount);
        Assert.Equal(2, made.You.Fading);
        // A pool that can run short: unknown.
        Assert.NotNull(Assert.Single(CallOfTheVoid(new SimCardPool(Attacks.Cards)).BeforeHandDraw(state, Who.You, Who.You)).Unmodelled);
    }

    [Fact]
    public void APickOfAListThatKeepsCardsMakesACardEachRound()
    {
        // Mythic Form's BeforeHandDraw as its code reads (decision #692): Amount rounds of a random pick of a list of cards (beta's Tarot cards), one card made
        // each round up to the list. A list that keeps cards in every run: each round's card made, not Ethereal; one that may hold none: unknown.
        static ReadModel MythicForm(SimCardPool pool)
        {
            var cards = new SimPoolSource(pool);
            return new ReadModel(new ModelSpec("TestMythicFormPower", ModelKind.Power, new[]
            {
                new HookProgram(HookName.BeforeHandDraw, new HookStep[]
                {
                    new RepeatStep(new HookFactValue(HookFact.Amount), new HookStep[] { new MakeRandomInHandStep(new HookConstant(1m), SimCardType.None) { UpToPool = true, Cards = cards } }),
                }),
            }));
        }
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 1;
        state.You.Powers = state.You.Powers.With(new PowerId("TestMythicFormPower"), 3);
        var made = Assert.Single(MythicForm(Attacks).BeforeHandDraw(state, Who.You, Who.You));
        Assert.Null(made.Unmodelled);
        Assert.Equal(4, made.You.HandCount);
        Assert.Equal(0, made.You.Fading);
        Assert.NotNull(Assert.Single(MythicForm(new SimCardPool(Attacks.Cards)).BeforeHandDraw(state, Who.You, Who.You)).Unmodelled);
    }

    [Fact]
    public void YourPickAmongARollMakesTheCardsYouTakeOfItsPool()
    {
        // Toolbox's BeforeHandDraw and Choices Paradox's AfterPlayerTurnStart as their code reads (decision #697): your pick among a roll of its Cards of a pool
        // (Toolbox: one on a choose-a-card screen you can't skip; Choices Paradox: exactly one on a grid), made into your hand: the fewer of what you pick and
        // what the roll offers, cards of its pool whichever you take, made where the pool is sure to hold them. A roll of none offers nothing to take.
        // A model of its own for each roll's count.
        static string Name(decimal rolled) => $"TestToolbox{rolled}Power";
        static ReadModel Picker(SimCardPool pool, decimal rolled)
        {
            var cards = new SimPoolSource(pool);
            return new ReadModel(new ModelSpec(Name(rolled), ModelKind.Power, new[]
            {
                new HookProgram(HookName.BeforeHandDraw, new HookStep[]
                {
                    new MakeRandomInHandStep(new HookMath(HookOperation.Min, new HookConstant(1m), new HookVar("Cards") { Canonical = rolled }), SimCardType.None) { UpToPool = true, Cards = cards },
                }),
            }));
        }
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 50) } };
        state.You.HandCount = 1;
        state.You.Powers = state.You.Powers.With(new PowerId(Name(3)), 1).With(new PowerId(Name(0)), 1);
        state.History = new[] { MadeAttacks };
        var picked = Assert.Single(Picker(Attacks, rolled: 3).BeforeHandDraw(state.Clone(), Who.You, Who.You));
        Assert.Null(picked.Unmodelled);
        Assert.Equal(2, picked.You.HandCount);
        Assert.Equal(1, SimEngine.HistoryCount(picked, Who.You, MadeAttacks));
        var none = Assert.Single(Picker(Attacks, rolled: 0).BeforeHandDraw(state.Clone(), Who.You, Who.You));
        Assert.Null(none.Unmodelled);
        Assert.Equal(1, none.You.HandCount);
        // A pool that can run short: unknown.
        Assert.NotNull(Assert.Single(Picker(new SimCardPool(Attacks.Cards), rolled: 3).BeforeHandDraw(state.Clone(), Who.You, Who.You)).Unmodelled);
    }
}

internal static class RandomCardsMadeBoards
{
    public static SimState WithPower(this SimState state, PowerId power, int amount)
    {
        state.You.Powers = state.You.Powers.With(power, amount);
        return state;
    }
}
