using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Unsettling Lamp read from its code (decision #494): its BeforePowerAmountChanged binds the card a power application names as its cardSource where a
/// shown debuff for its amount lands from its owner on an enemy without Artifact while it's unused; its ModifyPowerAmountGivenMultiplicative doubles every
/// debuff that card gives (whoever it lands on) but one a temporary power it doubled applies inside; its AfterCardPlayed of that card uses it up. A hook's
/// application names no card (the game's hooks pass null), so it never binds or doubles.
/// </summary>
public class SimUnsettlingLampTests
{
    private static readonly string Finished = RelicId.UnsettlingLamp.Name + ".IsFinishedTriggering";

    private static SimState Board(bool teammate = false)
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 80, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.You.Relics = state.You.Relics.With(RelicId.UnsettlingLamp, amount: 0, data: (int)RelicUse.Armed);
        if (teammate) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        return state;
    }

    private static SimPlay Card(string name, int owner, params SimAction[] actions)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = actions.OfType<AttackAction>().Any() };
        play.Card = new SimCardPlay(new SimCard(name, play.IsAttack ? SimCardType.Attack : SimCardType.Skill) { Energy = 1 }, owner, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.AddRange(actions);
        return play;
    }

    private static ApplyPowerAction Weak(int amount, ApplyPowerAction.Where to = ApplyPowerAction.Where.Target) => new(PowerId.Weak, amount) { To = to, Debuff = true };

    private static SimState After(SimState state, params SimPlay[] plays)
    {
        foreach (var play in plays)
        {
            SimEngine.RunScriptTo(state, SimScript.Of(play), out var after, out _);
            state = Assert.Single(after);
        }
        return state;
    }

    [Fact]
    public void ItDoublesTheFirstDebuffingCardsDebuffsThenIsUsedUp()
    {
        var after = After(Board(), Card("Weak on every enemy", Who.You, Weak(2, ApplyPowerAction.Where.AllEnemies)));
        Assert.Equal(4, after.Enemies[0].Powers[PowerId.Weak]);
        Assert.Equal(4, after.Enemies[1].Powers[PowerId.Weak]);
        Assert.True(after.Fired.Has(RelicId.UnsettlingLamp.Name));
        Assert.Equal(1, SimEngine.FieldsOf(after, Who.You)[Finished]);
        var next = After(after, Card("Weak", Who.You, Weak(1)));
        Assert.Equal(5, next.Enemies[0].Powers[PowerId.Weak]);
    }

    [Fact]
    public void ItDoesntBindOnAnEnemyWithArtifactOrABuffButDoublesTheCardAfter()
    {
        var state = Board();
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Artifact, 1);
        var after = After(state, Card("Weak", Who.You, Weak(1)), Card("Strength", Who.You, new ApplyPowerAction(PowerId.Strength, 2) { To = ApplyPowerAction.Where.Target }));
        Assert.Equal(0, after.Enemies[0].Powers[PowerId.Weak]);
        Assert.Equal(2, after.Enemies[0].Powers[PowerId.Strength]);
        Assert.Equal(0, SimEngine.FieldsOf(after, Who.You)[Finished]);
        Assert.Equal(2, After(after, Card("Weak", Who.You, Weak(1))).Enemies[0].Powers[PowerId.Weak]);
    }

    [Fact]
    public void AHooksDebuffDuringThePlayNamesNoCardSoItNeitherBindsNorDoubles()
    {
        // Envenom's Poison on a powered hit (PowerCmd.Apply with no cardSource): the Lamp stays unused, and the next debuff card's Weak is doubled.
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Envenom, 2);
        var after = After(state, Card("Strike", Who.You, new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move))));
        Assert.Equal(2, after.Enemies[0].Powers[PowerId.Poison]);
        Assert.False(after.Fired.Has(RelicId.UnsettlingLamp.Name));
        Assert.Equal(0, SimEngine.FieldsOf(after, Who.You)[Finished]);
        Assert.Equal(2, After(after, Card("Weak", Who.You, Weak(1))).Enemies[0].Powers[PowerId.Weak]);
    }

    [Fact]
    public void ItDoublesEveryDebuffTheCardGivesTheCardsOwnPlayerToo()
    {
        // ModifyPowerAmountGivenMultiplicative tests the card and the power's type for its amount, not whom it lands on.
        var after = After(Board(), Card("Weak and Frail on you", Who.You, Weak(1), new ApplyPowerAction(PowerId.Frail, 1) { To = ApplyPowerAction.Where.You }));
        Assert.Equal(2, after.Enemies[0].Powers[PowerId.Weak]);
        Assert.Equal(2, after.You.Powers[PowerId.Frail]);
    }

    [Fact]
    public void ATeammatesCardDoesntBindIt()
    {
        var after = After(Board(teammate: true), Card("Teammate's Weak", Who.Teammate(teammateIndex: 0), Weak(1)));
        Assert.Equal(1, after.Enemies[0].Powers[PowerId.Weak]);
        Assert.Equal(3, After(after, Card("Weak", Who.You, Weak(1))).Enemies[0].Powers[PowerId.Weak]);
    }

    [Fact]
    public void AReplaysLaterPlayIsntDoubled()
    {
        // AfterCardPlayed of the card's first play uses it up (each play of a replay tells it).
        var weakTwice = Card("Weak twice", Who.You, Weak(1));
        weakTwice.Plays = 2;
        weakTwice.Card = weakTwice.Card! with { PlayCount = 2 };
        Assert.Equal(3, After(Board(), weakTwice).Enemies[0].Powers[PowerId.Weak]);
    }

    [Fact]
    public void ADebuffATemporaryPowerItDoubledAppliesInsideIsntDoubledAgain()
    {
        // Its HasDoubledTemporaryPowerSource, read over the game's ITemporaryPower classes: with Piercing Wail kept as doubled for the card, the Strength it
        // applies inside isn't doubled again; a Weak from the same card is.
        var model = Assert.IsType<ReadModel>(SimModels.Get(RelicId.UnsettlingLamp.Name));
        var state = Board();
        SimEngine.SetField(state, Who.You, model.FieldKey("TriggeringCard"), 7);
        state.PowerCardSource = 7;
        Assert.Equal(2m, model.ModifyPowerAmountGivenMultiplicative(state, Who.You, PowerId.Strength, amount: -3, applier: Who.You, target: 0, debuff: true));
        SimEngine.SetField(state, Who.You, model.FieldKey(KeepPowerStep.KeyOf("DoubledPowers", PowerId.PiercingWail.Name)), 1);
        Assert.Equal(1m, model.ModifyPowerAmountGivenMultiplicative(state, Who.You, PowerId.Strength, amount: -3, applier: Who.You, target: 0, debuff: true));
        Assert.Equal(2m, model.ModifyPowerAmountGivenMultiplicative(state, Who.You, PowerId.Weak, amount: 1, applier: Who.You, target: 0, debuff: true));
        // Another card's application (or a hook's, naming none) isn't doubled.
        state.PowerCardSource = 0;
        Assert.Equal(1m, model.ModifyPowerAmountGivenMultiplicative(state, Who.You, PowerId.Weak, amount: 1, applier: Who.You, target: 0, debuff: true));
    }

    [Fact]
    public void ACardsChangeOfAnAimedCopyIsToldBeforeItsAmountsPasses()
    {
        // PowerCmd.ModifyAmount of an enemy's copy of a debuff aimed at you (decision #497): Hook.BeforePowerAmountChanged(power, 1, the enemy, you,
        // the card) first, so the unused Lamp binds the card (a shown debuff of its owner's on the other side), then its ModifyPowerAmountGiven doubles
        // the offset (its cardSource the card kept): the copy 2 + 2. Not told, the Lamp neither bound nor doubled (2 + 1).
        var state = Board();
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Vulnerable, amount: 2);
        state.Enemies[0].Fields = state.Enemies[0].Fields.With(SimKeys.Aimed(PowerId.Vulnerable.Name, Who.You), 2);
        var raise = new ModifyAimedPowerAction(PowerId.Vulnerable, AimHolder.FirstEnemyWithPower, AimedPlayer.PlayOwner, Amount: 1) { HolderPower = PowerId.Vulnerable };
        var after = After(state, Card("Raise the aimed copy", Who.You, raise));
        Assert.Equal(4, SimEngine.AimedAmount(after, holder: 0, PowerId.Vulnerable, Who.You));
        Assert.True(after.Fired.Has(RelicId.UnsettlingLamp.Name));
        Assert.Equal(1, SimEngine.FieldsOf(after, Who.You)[Finished]);
        // A hook's change names no card (Sandpit's PowerCmd.Decrement): the Lamp stays unused.
        var byHook = Board();
        byHook.Enemies[0].Powers = byHook.Enemies[0].Powers.With(PowerId.Vulnerable, amount: 2);
        byHook.Enemies[0].Fields = byHook.Enemies[0].Fields.With(SimKeys.Aimed(PowerId.Vulnerable.Name, Who.You), 2);
        var changed = Assert.Single(SimEngine.ModifyAimedCopy(byHook, holder: 0, PowerId.Vulnerable, Who.You, offset: 1, applier: Who.You));
        Assert.Equal(3, SimEngine.AimedAmount(changed, holder: 0, PowerId.Vulnerable, Who.You));
        Assert.Equal(0, SimEngine.FieldsOf(changed, Who.You)[Finished]);
    }
}
