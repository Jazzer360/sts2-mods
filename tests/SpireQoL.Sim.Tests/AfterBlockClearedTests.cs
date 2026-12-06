using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Hook.AfterBlockCleared as the players' next turn starts (decision #567; decompile v0.114.0, main the same): CombatManager.StartTurn clears each
/// creature's block (Creature.AfterTurnStart), then tells every listener AfterBlockCleared(creature) for each creature of the side, before any player's
/// SetupPlayerTurn. Its listeners are read from their code: Block Next Turn's and Self-Forming Clay's block (then each removes itself), Toric
/// Toughness's (then it takes 1 from itself), Horn Cleat's on turn 2, Captain's Wheel's on turn 3, Sparkling Rouge's Strength and Dexterity on turn 3,
/// each only for its own owner (`creature == base.Owner`). And the cards that give the powers: Dodge and Roll's amount is what its gain came to,
/// Glitterstream's its BlockNextTurn through the block math, Prolong's your block as it lands, Toric Toughness's Block its gain's.
/// </summary>
public class AfterBlockClearedTests
{
    private static SimEnemy Attacker(int hp, int hit) =>
        new() { Id = 0, Name = "E0", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight()
    {
        var state = new SimState { Enemies = { Attacker(hp: 60, hit: 6) } };
        state.You.Hp = 80;
        state.Teammates.Add(new SimPlayer { Hp = 70 });
        return state;
    }

    private static SimState Told(SimState state, string model, int creature) =>
        Assert.Single(SimModels.Get(model)!.AfterBlockCleared(state.Clone(), owner: Who.You, creature: creature));

    [Fact]
    public void BlockNextTurnGainsItsAmountUnpoweredThenGoes()
    {
        // BlockNextTurnPower.AfterBlockCleared: creature == Owner → CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered), PowerCmd.Remove(this).
        // Unpowered: Dexterity adds nothing.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.BlockNextTurn, amount: 7).With(PowerId.Dexterity, amount: 2);
        var told = Told(state, PowerId.BlockNextTurn.Name, creature: Who.You);
        Assert.Equal(7, told.You.Block);
        Assert.False(told.You.Powers.Has(PowerId.BlockNextTurn));
        // Another creature's block cleared: not its owner, nothing.
        var other = Told(state, PowerId.BlockNextTurn.Name, creature: Who.Teammate(teammateIndex: 0));
        Assert.Equal(0, other.You.Block);
        Assert.Equal(7, SimEngine.PowerOn(other, Who.You, PowerId.BlockNextTurn));
    }

    [Fact]
    public void SelfFormingClayGainsItsAmountThenGoes()
    {
        // SelfFormingClayPower.AfterBlockCleared: the same as Block Next Turn's (without its Flash).
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.SelfFormingClay, amount: 3);
        var told = Told(state, PowerId.SelfFormingClay.Name, creature: Who.You);
        Assert.Equal(3, told.You.Block);
        Assert.False(told.You.Powers.Has(PowerId.SelfFormingClay));
    }

    [Fact]
    public void ToricToughnessGainsWhatTheCardsGainCameToEachTurn()
    {
        // ToricToughness.OnPlay: blockAmount = await CreatureCmd.GainBlock(Owner.Creature, Block, cardPlay); PowerCmd.Apply<ToricToughnessPower>(Turns)
        // ?.SetBlock(blockAmount). With 1 Dexterity its 5 comes to 6, and the power's Block is 6. ToricToughnessPower.AfterBlockCleared: GainBlock(Owner,
        // its Block: a BlockVar(0, Unpowered), so Dexterity doesn't add to it again), then PowerCmd.Decrement(this): 2 turns become 1.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Dexterity, amount: 1);
        var played = Assert.Single(After(state, Play(Card("ToricToughness", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 5, SimProps.Move) { KeepsAmount = true },
            new ApplyPowerAction(PowerId.ToricToughness, Amount: 2) { To = ApplyPowerAction.Where.You },
            new SetAppliedPowerVarAction(PowerId.ToricToughness, Var: "Block", Value: 0) { FromBlockGained = true })));
        Assert.Null(played.Unmodelled);
        Assert.Equal(6, played.You.Block);
        played.You.Block = 0;
        var told = Told(played, PowerId.ToricToughness.Name, creature: Who.You);
        Assert.Equal(6, told.You.Block);
        Assert.Equal(1, SimEngine.PowerOn(told, Who.You, PowerId.ToricToughness));
    }

    [Fact]
    public void HornCleatsBlockOnTurnTwoOnly()
    {
        // HornCleat.AfterBlockCleared: creature == Owner.Creature && CombatState.TurnNumber == 2 → CreatureCmd.GainBlock(14, Unpowered).
        var state = Fight();
        state.TurnNumber = 2;
        Assert.Equal(14, Told(state, RelicId.HornCleat.Name, creature: Who.You).You.Block);
        Assert.Equal(0, Told(state, RelicId.HornCleat.Name, creature: Who.Teammate(teammateIndex: 0)).You.Block);
        state.TurnNumber = 3;
        Assert.Equal(0, Told(state, RelicId.HornCleat.Name, creature: Who.You).You.Block);
    }

    [Fact]
    public void CaptainsWheelsBlockOnTurnThreeOnly()
    {
        // CaptainsWheel.AfterBlockCleared: creature == Owner.Creature && TurnNumber == 3 → CreatureCmd.GainBlock(18, Unpowered).
        var state = Fight();
        state.TurnNumber = 3;
        Assert.Equal(18, Told(state, RelicId.CaptainsWheel.Name, creature: Who.You).You.Block);
        state.TurnNumber = 2;
        Assert.Equal(0, Told(state, RelicId.CaptainsWheel.Name, creature: Who.You).You.Block);
    }

    [Fact]
    public void SparklingRougesStrengthAndDexterityOnTurnThree()
    {
        // SparklingRouge.AfterBlockCleared: creature == Owner.Creature && TurnNumber == 3 → PowerCmd.Apply<StrengthPower>(1), then <DexterityPower>(1).
        var state = Fight();
        state.TurnNumber = 3;
        var told = Told(state, RelicId.SparklingRouge.Name, creature: Who.You);
        Assert.Equal(1, SimEngine.PowerOn(told, Who.You, PowerId.Strength));
        Assert.Equal(1, SimEngine.PowerOn(told, Who.You, PowerId.Dexterity));
        Assert.Equal(0, SimEngine.PowerOn(Told(state, RelicId.SparklingRouge.Name, creature: Who.Teammate(teammateIndex: 0)), Who.You, PowerId.Strength));
        state.TurnNumber = 4;
        Assert.Equal(0, SimEngine.PowerOn(Told(state, RelicId.SparklingRouge.Name, creature: Who.You), Who.You, PowerId.Strength));
    }

    [Fact]
    public void SparklingRougeNoLongerLeavesTheNextTurnUnknown()
    {
        // Its AfterBlockCleared ran nowhere before (turn-start-gaps.json): a projected turn with it on the board was unknown. Read and run as your next
        // turn starts (turn 3 here), the jab is followed.
        var state = Fight();
        state.Teammates.Clear();
        state.TurnNumber = 2;
        state.You.Relics = state.You.Relics.With(RelicId.SparklingRouge, 0);
        var jab = new ProjectedMove("JAB") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true };
        var hits = SimEngine.Project(state, new[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (jab, 1.0) }) } }).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        Assert.Equal(new[] { 6 }, hits.Lands);
    }

    [Fact]
    public void NoListenerActsAsTheEnemiesTurnStarts()
    {
        // Each waits on its own owner's block being cleared (creature == Owner), and only players have these: as the enemies' turn starts none can act,
        // so a card's simulation, which ends with the enemy turn, isn't made unknown by them (SimEngine.BlockClearedOnTheEnemiesSide).
        foreach (var name in new[] { PowerId.BlockNextTurn.Name, PowerId.SelfFormingClay.Name, PowerId.ToricToughness.Name, RelicId.HornCleat.Name,
                     RelicId.CaptainsWheel.Name, RelicId.SparklingRouge.Name })
        {
            var model = SimModels.Get(name)!;
            Assert.True(model.Overrides(nameof(SimModel.AfterBlockCleared)), name);
            Assert.False(model.MayActOnTheEnemiesSide(Fight(), nameof(SimModel.AfterBlockCleared), Who.You), name);
        }
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.BlockNextTurn, amount: 5);
        state.You.Relics = state.You.Relics.With(RelicId.SparklingRouge, 0);
        Assert.False(SimEngine.Run(state).AnyUnmodelled);
    }

    [Fact]
    public void DodgeAndRollsPowerIsWhatItsGainCameTo()
    {
        // DodgeAndRoll.OnPlay: amount = await CreatureCmd.GainBlock(Owner.Creature, Block, cardPlay); PowerCmd.Apply<BlockNextTurnPower>(amount). With 2
        // Dexterity its 4 comes to 6: 6 block now, 6 Block Next Turn.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Dexterity, amount: 2);
        var played = Assert.Single(After(state, Play(Card("DodgeAndRoll", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 4, SimProps.Move) { KeepsAmount = true },
            new ApplyPowerAction(PowerId.BlockNextTurn, Amount: 0) { To = ApplyPowerAction.Where.You, FromBlockGained = true })));
        Assert.Equal(6, played.You.Block);
        Assert.Equal(6, SimEngine.PowerOn(played, Who.You, PowerId.BlockNextTurn));
    }

    [Fact]
    public void GlitterstreamsPowerIsItsValueThroughTheBlockMath()
    {
        // Glitterstream.OnPlay: blockNextTurnAmount = Hook.ModifyBlock(CombatState, Owner.Creature, BlockNextTurn.BaseValue, its Props, this, cardPlay);
        // CreatureCmd.GainBlock(Block); PowerCmd.Apply<BlockNextTurnPower>(blockNextTurnAmount). With 2 Dexterity: 11 + 2 now, 5 + 2 next turn.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Dexterity, amount: 2);
        var played = Assert.Single(After(state, Play(Card("Glitterstream", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 11, SimProps.Move),
            new ApplyPowerAction(PowerId.BlockNextTurn, Amount: 0) { To = ApplyPowerAction.Where.You, BlockOf = new SimBlockAmount(Base: 5, SimProps.Move, Captured: null) })));
        Assert.Equal(13, played.You.Block);
        Assert.Equal(7, SimEngine.PowerOn(played, Who.You, PowerId.BlockNextTurn));
    }

    [Fact]
    public void GlitterstreamsOwnGainDoesntChangeItsWorkedOutBlock()
    {
        // The game works the amount out before the card's own gain, the simulator as the power lands, after it. The terms a gain changes don't count the
        // play in progress (UnmovablePower: e.CardPlay != cardPlay; Vambrace: TriggeringCard == cardSource), so both agree: Unmovable 1 doubles both,
        // 22 now and 10 next turn.
        var history = SimModels.Get(PowerId.Unmovable.Name) is ReadModel read
            ? read.Spec.Values().OfType<HookHistory>().Select(asked => asked.Query).Distinct().ToArray()
            : Array.Empty<HistoryQuery>();
        var state = Fight();
        state.History = history;
        state.You.Powers = PowerSet.Empty.With(PowerId.Unmovable, amount: 1);
        var played = Assert.Single(After(state, Play(Card("Glitterstream", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 11, SimProps.Move),
            new ApplyPowerAction(PowerId.BlockNextTurn, Amount: 0) { To = ApplyPowerAction.Where.You, BlockOf = new SimBlockAmount(Base: 5, SimProps.Move, Captured: null) })));
        Assert.Equal(22, played.You.Block);
        Assert.Equal(10, SimEngine.PowerOn(played, Who.You, PowerId.BlockNextTurn));
    }

    [Fact]
    public void ProlongsPowerIsYourBlockAsItLands()
    {
        // Prolong.OnPlay: PowerCmd.Apply<BlockNextTurnPower>(creature, creature.Block): your block as it runs, not as the board was read.
        var state = Fight();
        state.You.Block = 9;
        var played = Assert.Single(After(state, Play(Card("Prolong", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 3, SimProps.Move),
            new ApplyPowerAction(PowerId.BlockNextTurn, Amount: 0) { To = ApplyPowerAction.Where.You, FromOwnBlock = true })));
        Assert.Equal(12, SimEngine.PowerOn(played, Who.You, PowerId.BlockNextTurn));
    }
}
