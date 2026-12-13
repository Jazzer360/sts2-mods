using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A copy of a card Ethereal only through Hex's keyword pass (HexPower.TryModifyKeywordsInCombat: its owner's Hexed cards, both branches). A clone keeps
/// the card's local keywords and its affliction (CardModel.CreateClone → DeepCloneFields: `GetKeywordsWithSources(KeywordSources.Local)`, then the
/// affliction cloned), never a keyword a pass adds (computed on demand, `KeywordSources.Global`). So Burning Sticks' copy of a Hexed Skill is Hexed and
/// Ethereal only while Hex is on you, as the card copied was: Hex removed as its caster dies (HexPower.AfterDeath) leaves the copy in your hand as your
/// turn ends. Music Box's copy is Ethereal of its own (CardCmd.ApplyKeyword on the copy), whatever the card copied.
/// </summary>
public class HexedCopyTests
{
    private const int Caster = 1;

    /// <summary>
    /// You with Burning Sticks unused, Feel No Pain 3 and Charon's Ashes (3 to every enemy for each card exhausted), Hex on you cast by enemy 1 at
    /// <paramref name="casterHp"/>, and your hand's one card a Hexed Skill, Ethereal only through Hex (or of its own too).
    /// </summary>
    private static SimState Hexed(int casterHp, bool etherealByPasses = true)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = Caster, Name = "Caster", Hp = casterHp }, new SimEnemy { Id = 2, Name = "Other", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1;
        state.You.Fading = 1;
        if (etherealByPasses) state.You.KeywordFading = new[] { SimHexTests.HexedCard() };
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3).With(PowerId.Hex, amount: 2, data: DataCreature.Of(Caster));
        return state;
    }

    /// <summary>The Hexed Skill played, exhausting itself (its Ethereal Hex's alone: SimCard.EtherealByPasses).</summary>
    private static SimPlay HexedExhaustSkill(bool etherealByPasses = true)
    {
        var card = new SimCard("Skill", SimCardType.Skill) { ExhaustsSelf = true, Ethereal = true, EtherealByPasses = etherealByPasses, Affliction = SimAffliction.Hexed };
        var play = new SimPlay
        {
            Name = "Skill", HandCard = 1, HandDelta = -1, FadingDelta = -1, KeywordFadingLeaves = etherealByPasses ? SimHexTests.HexedCard() : null,
            Card = new SimCardPlay(card, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.After.Add(new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = card });
        return play;
    }

    [Fact]
    public void TheCopyStaysInYourHandOnceHexsCasterDies()
    {
        // The play's exhaust: Feel No Pain 3, Charon's Ashes 3 to each enemy, which kills the caster (3), and Hex comes off. The copy is Hexed and no
        // longer Ethereal: it stays in your hand as your turn ends (no more block, the other enemy hit once).
        var branch = Assert.Single(SimEngine.Run(Hexed(casterHp: 3), HexedExhaustSkill()).Branches);
        Assert.Equal(3, branch.You.Block);
        Assert.Equal(47, branch.Enemy(id: 2)!.Hp);
    }

    [Fact]
    public void TheCopyExhaustsWhileHexStays()
    {
        // The caster lives: the copy is Ethereal through Hex as your turn ends, and exhausts (Feel No Pain 3 more, Charon's Ashes 3 more).
        var branch = Assert.Single(SimEngine.Run(Hexed(casterHp: 50), HexedExhaustSkill()).Branches);
        Assert.Equal(6, branch.You.Block);
        Assert.Equal(44, branch.Enemy(id: 2)!.Hp);
    }

    [Fact]
    public void ACopyOfACardEtherealOfItsOwnStillExhausts()
    {
        // The card copied is Ethereal of its own (and Hexed): its copy keeps that Ethereal, so it exhausts with Hex gone.
        var branch = Assert.Single(SimEngine.Run(Hexed(casterHp: 3, etherealByPasses: false), HexedExhaustSkill(etherealByPasses: false)).Branches);
        Assert.Equal(6, branch.You.Block);
        Assert.Equal(44, branch.Enemy(id: 2)!.Hp);
    }

    [Fact]
    public void ACardAPickTookIsEtherealByHexWhereItsProfileIs()
    {
        // A card your pick exhausted (True Grit's, Burning Sticks then copying it) as its draw-pile profile has it: Ethereal only through Hex where the
        // profile holds it so (SimDrawCard.KeywordFading), and a copy of it is held by its facts for the pass; of its own, the copy is Ethereal of its own.
        var byHex = SimEngine.PickedCard(new SimDrawCard("hexed") { Fading = true, KeywordFading = SimHexTests.HexedCard() });
        Assert.True(byHex.EtherealByPasses);
        Assert.Equal(SimAffliction.Hexed, SimEngine.CopiedByPasses(byHex)!.Affliction);
        var own = SimEngine.PickedCard(new SimDrawCard("ethereal") { Fading = true });
        Assert.False(own.EtherealByPasses);
        Assert.Null(SimEngine.CopiedByPasses(own));
    }
}
