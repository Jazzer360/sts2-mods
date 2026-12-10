using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;

// In a namespace of the game's root, so the hook reader reads its hooks as a game class's (HookReader.RunHooks reads only MegaCrit classes').
namespace MegaCrit.TestRelics;

/// <summary>
/// A run modifier shaped as Waterfall Giant's dominion is (decision #701): an enemy joining the fight is put in a list of one, filtered by a power it
/// mustn't have (no Minion), and given Strength of an amount its own method works out from the encounter of the room the fight is in (a ?. chain on the
/// list's first creature, tested is CombatRoom): 2 in an elite fight, 3 in a weak one, else 1, kept in a local on each way. Written for the tests, never
/// in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
internal sealed class FilteredFortitude : ModifierModel
{
    public override async Task AfterCreatureAddedToCombat(Creature creature)
    {
        if (creature.Side == CombatSide.Player) return;
        await Joined([creature]);
    }

    private async Task Joined(IReadOnlyList<Creature> creatures)
    {
        var joining = creatures.Where(each => !each.HasPower<MinionPower>()).ToArray();
        if (joining.Length == 0) return;
        if (joining[0].CombatState?.RunState.CurrentRoom is not CombatRoom room) return;
        await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), joining, AmountFor(room.Encounter), null, null);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "an instance method, as the dominion's GetExplosiveAmount is: the shape the reader is tested on")]
    private int AmountFor(EncounterModel encounter)
    {
        int amount;
        if (encounter.RoomType == RoomType.Elite) amount = 2;
        else if (encounter.IsWeak) amount = 3;
        else amount = 1;
        return amount;
    }
}
