using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The game's code the adapter reads on a fight's first board, read once a launch on a worker as the mod loads (decision #254, as the cards'
/// programs are: decision #237), so the first frame of the first fight doesn't read it on the game's thread. Only code is read here, never a
/// game object: what's read is what the board read asks the same caches for, so a class a fight meets before this is done is read then.
/// </summary>
public static partial class SimAdapter
{
    /// <summary>
    /// Reads every monster's moves (MoveOf), AfterAddedToRoom (StartingPowers) and AfterCardGeneratedForCombat (GenerationTouchesOnlyTheCard), every power's AfterDeath (SpawnsOf), the questions every
    /// card, power and relic asks of the fight's log (HistoryLedger.QueriesFor), every card's energy commands (CardEnergy) and the shape of its gain as it's exhausted, the powers each
    /// card's play applies and the cards it makes (CardCoverage.PowersApplied, MadeCards), every monster's own numbers its move rules ask and the moves that set them, the rules told from
    /// the game's code (BranchRules), the monster and power classes by name (the spawns' and the moves' powers), what each read model works out
    /// on its first ask, and the intents' code: each move's powers and block (MovePowers) and each conditional branch's test (MoveConditions).
    /// </summary>
    /// <returns>How many programs were read.</returns>
    internal static int ReadFightCode(IReadOnlyList<Type> modelTypes)
    {
        _ = BranchRules.MainRulesNow();
        foreach (var rule in BranchRules.All) _ = BranchRules.BetaBehaviour(rule);
        var programs = 0;
        var monsters = MonsterCode.Monsters(GameClasses.On(typeof(MonsterModel).Assembly)).ToList();
        // A move's program is asked by the class declaring its perform method: a monster's own, or a base class's (MonsterCode.Monsters has both).
        foreach (var monster in monsters)
        {
            foreach (var perform in MonsterCode.Moves(monster))
            {
                _ = ModelPrograms.Of(monster, perform.Name);
                programs++;
            }
            if (monster.IsAbstract) continue;
            _ = ModelPrograms.Of(monster, "AfterAddedToRoom");
            _ = MonsterType(monster.Name);
            // Whether its AfterCardGeneratedForCombat only changes the card (a made card's profile on its board: decision #635).
            _ = GenerationTouchesOnlyTheCard(monster);
            // The numbers of its own its move rules ask (MoveConditions.CounterKeys, the getters behind them) and which of them each of its moves sets
            // (CountersWritten: its own moves and the ones a base class declares), as a board with it asks.
            _ = MoveConditions.CounterKeys(monster);
            for (var declaring = monster; declaring != null && typeof(MonsterModel).IsAssignableFrom(declaring); declaring = declaring.BaseType)
                foreach (var perform in MonsterCode.Moves(declaring))
                    _ = CountersWritten(monster, perform);
            programs++;
        }
        foreach (var type in modelTypes)
        {
            if (typeof(PowerModel).IsAssignableFrom(type))
            {
                _ = ModelPrograms.Of(type, "AfterDeath");
                _ = PowerType(type.Name);
                programs++;
            }
            // What a read model works out on its first ask (whether it keeps its applier, its own fields: SimReaders' board read).
            if (SimModels.Get(type.Name) is ReadModel read)
            {
                _ = read.UsesApplier;
                // Each field's reader for the board probe, compiled here: the first fight's first frame compiled one a field of every power in it.
                foreach (var own in read.OwnFields) _ = SimReaders.FieldHasher(type, own.Field);
            }
            if (typeof(CardModel).IsAssignableFrom(type))
            {
                // The energy a card gives as it's exhausted (the profile of each card in your piles).
                _ = CardEnergy.CallsOf(type);
                // How many times it gives it there, read from its hook (decision #536).
                if (CardEnergy.GainsAsExhausted(type)) _ = CardEnergy.ExhaustTimesOf(type);
                // The powers its play applies (a card in your hand giving Stampede or Simpleton: GivenFromHand) and the cards it makes (one it turns into
                // after its play: TurnsIntoAfterPlay), read from its compiled code as each card in your piles asks.
                _ = Diagnostics.CardCoverage.PowersApplied(type);
                _ = MadeCards.Of(type);
                programs++;
            }
            if (typeof(CardModel).IsAssignableFrom(type) || typeof(PowerModel).IsAssignableFrom(type) || typeof(RelicModel).IsAssignableFrom(type))
            {
                _ = HistoryLedger.QueriesOf(type);
                programs++;
            }
            // A fight listener's powers on a creature joining (a modifier's, a dominion's: decisions #695, #698), read once a class, so a Dread act's or a
            // Murderous run's first board doesn't read it on the frame.
            if ((typeof(ModifierModel).IsAssignableFrom(type) || type.Namespace == "MegaCrit.Sts2.Core.Models.Dread.Dominions")
                && type.GetMethod(nameof(AbstractModel.AfterCreatureAddedToCombat))?.DeclaringType != typeof(AbstractModel))
            {
                _ = FightListenerRules(type);
                programs++;
            }
        }
        // The intents: each move's powers and block (Intent Details, the intents' corners), each conditional branch's test (Intent Forecast).
        programs += MovePowers.ReadAtLoad(monsters);
        programs += MoveConditions.ReadAtLoad(monsters);
        // The game's commands that change a creature's HP (decision #845: a later move's test of its own life, MoveBranches.CantHurt).
        programs += MoveBranches.HpChanging.Count > 0 ? 1 : 0;
        return programs;
    }
}
