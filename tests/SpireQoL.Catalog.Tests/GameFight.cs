using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Runs;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A fight built from the installed game's own objects, outside the game, for checking what the mod reads from a card in a
/// known state (BoardCounts and the adapter: step 1 of every prediction). Uses the game's test factories (RunState.CreateForTest, the Deprived
/// test character) and its combat state (CombatState.AddPlayer, CreateCard, the piles' AddInternal); nothing is played.
/// </summary>
internal sealed class GameFight
{
    public RunState Run { get; }
    public CombatState Combat { get; }
    public Player Me { get; }

    /// <summary>The other players in the fight, after you (none by default).</summary>
    public IReadOnlyList<Player> Teammates { get; }

    public GameFight(int teammates = 0)
    {
        GameModels.EnsureLoaded();
        var players = Enumerable.Range(1, 1 + teammates)
            .Select(netId => Player.CreateForNewRun<Deprived>(MegaCrit.Sts2.Core.Unlocks.UnlockState.all, (ulong)netId)).ToArray();
        Me = players[0];
        Teammates = players.Skip(1).ToList();
        Run = RunState.CreateForTest(players, seed: "TESTSEED");
        Combat = new CombatState(null, Run);
        foreach (var player in players)
        {
            player.ResetCombatState();
            Combat.AddPlayer(player);
        }
    }

    /// <summary>
    /// The game's log of the fight (CombatManager.Instance.History's entries), shared by every fight: a test that adds to it clears it
    /// before and after (the game only logs during a live fight).
    /// </summary>
    public static List<MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry> Log => (List<MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry>)typeof(MegaCrit.Sts2.Core.Combat.History.CombatHistory)
        .GetField("_entries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(CombatManager.Instance.History)!;

    /// <summary>A new card of this type, owned by <paramref name="owner"/>, put into one of their piles.</summary>
    public T AddFor<T>(Player owner, PileType pile) where T : CardModel
    {
        var card = Combat.CreateCard<T>(owner);
        pile.GetPile(owner).AddInternal(card);
        return card;
    }

    /// <summary>
    /// This fight in progress for the game's code that asks (CombatManager.IsInProgress, until disposed): a turn state of this combat, in progress
    /// and past its start, as CombatManager.StartCombatInternal leaves it. Outside one the game's CalculatedVar.Calculate gives its multiplier 0, so
    /// a calculated value read in a test fight was its CalculationBase alone where a fight gives the count's (Mind Blast's draw pile, Perfected
    /// Strike's Strikes), and a card put into a pile isn't added as in a fight (CardPile.AddInternal: a Shoot card gives a player with no arrow
    /// slot one). The card snapshots' boards set it (CardPlaySnapshotTests); the manager is shared, so it's put back after.
    /// </summary>
    public IDisposable InProgress()
    {
        var manager = CombatManager.Instance;
        var field = typeof(CombatManager).GetField("_turnState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("CombatManager._turnState not found");
        var before = field.GetValue(manager);
        var turnState = Activator.CreateInstance(field.FieldType, Combat)!;
        field.FieldType.GetProperty("IsInProgress")!.SetValue(turnState, true);
        field.FieldType.GetProperty("IsStarting")!.SetValue(turnState, false);
        field.SetValue(manager, turnState);
        return new PutBack(() => field.SetValue(manager, before));
    }

    /// <summary>
    /// The fight inside an extra turn these players take (CombatTurnState.PlayersTakingExtraTurn, with their turn numbers raised as CombatManager.SwitchSides
    /// does), in an <see cref="InProgress"/> fight; none: an ordinary turn, every player's.
    /// </summary>
    public static void ExtraTurnOf(params Player[] taking)
    {
        var turnState = typeof(CombatManager).GetField("_turnState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(CombatManager.Instance)!;
        var players = (List<Player>)turnState.GetType().GetProperty("PlayersTakingExtraTurn")!.GetValue(turnState)!;
        players.Clear();
        players.AddRange(taking);
        foreach (var player in taking) player.PlayerCombatState!.IncrementTurnNumber();
    }

    private sealed class PutBack(Action putBack) : IDisposable
    {
        public void Dispose() => putBack();
    }

    /// <summary>
    /// Your Osty in the fight at <paramref name="hp"/> of <paramref name="maxHp"/>: created and added as PlayerCmd.AddPet does (CreateCreature on your
    /// side, the combat's creature, your pet), without the summon's hooks.
    /// </summary>
    public MegaCrit.Sts2.Core.Entities.Creatures.Creature AddOsty(int hp, int maxHp)
    {
        var osty = Combat.CreateCreature(ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Osty>().ToMutable(), Me.Creature.Side, slot: null);
        Combat.AddCreature(osty);
        Me.PlayerCombatState!.AddPetInternal(osty);
        osty.SetMaxHpInternal(maxHp);
        osty.SetCurrentHpInternal(hp);
        return osty;
    }

    /// <summary>A new card of this type, owned by you, put into a pile (your hand by default).</summary>
    public T Add<T>(PileType pile = PileType.Hand, bool upgraded = false) where T : CardModel
    {
        var card = Combat.CreateCard<T>(Me);
        if (upgraded) { card.UpgradeInternal(); card.FinalizeUpgradeInternal(); }
        pile.GetPile(Me).AddInternal(card);
        return card;
    }
}

/// <summary>
/// Tests that build game fights (GameFight) share the game's static state (the run, its acts): they run one at a time, never
/// in parallel ("No default act for index 3!" when two set it up at once).
/// </summary>
[Xunit.CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GameFightCollection
{
    public const string Name = "game fights";
}
