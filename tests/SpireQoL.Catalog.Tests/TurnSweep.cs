using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace SpireQoL.Catalog.Tests;

/// <summary>What you have as your turn ends, built the same way each time.</summary>
internal sealed record TurnBoard(string Name, Action<HeadlessFight> SetUp, int Hp = 300)
{
    /// <summary>The board in a fight with <paramref name="encounter"/>'s own enemies.</summary>
    public HeadlessFight Fight(CharacterModel character, EncounterModel encounter, string seed)
    {
        var fight = new HeadlessFight(character, seed, encounter);
        fight.Me.Creature.SetMaxHpInternal(Hp + 20);
        fight.Me.Creature.SetCurrentHpInternal(Hp);
        fight.Me.PlayerCombatState!.Energy = 2;
        SetUp(fight);
        return fight;
    }

    private static void Piles(HeadlessFight fight, int hand, int draw, int discard)
    {
        CardModel[] cycle = { ModelDb.Card<StrikeIronclad>(), ModelDb.Card<DefendIronclad>(), ModelDb.Card<Inflame>(), ModelDb.Card<Dazed>(), ModelDb.Card<ShrugItOff>(), ModelDb.Card<Burn>(), ModelDb.Card<Zap>() };
        for (var i = 0; i < hand; i++) fight.Add(cycle[i % cycle.Length]);
        for (var i = 0; i < draw; i++) fight.Add(cycle[(i + 1) % cycle.Length], PileType.Draw);
        for (var i = 0; i < discard; i++) fight.Add(cycle[(i + 3) % cycle.Length], PileType.Discard);
    }

    public static readonly TurnBoard[] All =
    {
        new("a hand and block", fight => { Piles(fight, hand: 3, draw: 12, discard: 4); fight.Me.Creature.GainBlockInternal(9); }),
        new("nothing", _ => { }),
        new("statuses", fight => { Piles(fight, hand: 7, draw: 6, discard: 9); fight.Me.PlayerCombatState!.Energy = 0; }),
        new("powers", fight =>
        {
            Piles(fight, hand: 2, draw: 8, discard: 3);
            fight.Apply(ModelDb.Power<ThornsPower>(), fight.Me.Creature, 3);
            fight.Apply(ModelDb.Power<PlatingPower>(), fight.Me.Creature, 5);
            fight.Apply(ModelDb.Power<VulnerablePower>(), fight.Me.Creature, 2);
            fight.Apply(ModelDb.Power<PoisonPower>(), fight.Combat.Enemies[^1], 7);
            fight.Apply(ModelDb.Power<WeakPower>(), fight.Combat.Enemies[0], 1);
        }),
        new("orbs and Osty", fight =>
        {
            Piles(fight, hand: 4, draw: 7, discard: 2);
            var choices = new BlockingPlayerChoiceContext();
            HeadlessFight.Finished(OrbCmd.AddSlots(fight.Me, 4));
            HeadlessFight.Finished(OrbCmd.Channel<LightningOrb>(choices, fight.Me));
            HeadlessFight.Finished(OrbCmd.Channel<FrostOrb>(choices, fight.Me));
            HeadlessFight.Finished(OrbCmd.Channel<DarkOrb>(choices, fight.Me));
            HeadlessFight.Finished(OstyCmd.Summon(choices, fight.Me, 9, source: null));
        }),
        new("almost dead", fight =>
        {
            Piles(fight, hand: 3, draw: 5, discard: 2);
            fight.Me.Creature.GainBlockInternal(4);
            foreach (var enemy in fight.Combat.Enemies) enemy.SetCurrentHpInternal(Math.Min(enemy.CurrentHp, 6));
            fight.Apply(ModelDb.Power<ThornsPower>(), fight.Me.Creature, 2);
            fight.Apply(ModelDb.Power<PoisonPower>(), fight.Combat.Enemies[0], 4);
        }, Hp: 25),
        // Every enemy goes through its HP thresholds (Plow's, Shriek's, a move rule's half) as its own turn starts, an eighth of its HP at a time.
        new("poisoned", fight =>
        {
            Piles(fight, hand: 3, draw: 8, discard: 2);
            foreach (var enemy in fight.Combat.Enemies.ToList()) fight.Apply(ModelDb.Power<PoisonPower>(), enemy, Math.Max(2, enemy.MaxHp / 8));
        }),
    };
}

/// <summary>
/// One case: a board against an encounter, ended turn after turn, alone or with a move forced, a power, a relic, an orb or a card in hand. As
/// <see cref="PlayCase"/>'s, everything about it comes from its name.
/// </summary>
internal sealed record TurnCase(EncounterModel Encounter, TurnBoard Board, int Turns = 1, string? Monster = null, string? Move = null, PowerModel? Power = null, PowerOn On = PowerOn.You,
    RelicModel? Relic = null, OrbModel? Orb = null, CardModel? Card = null, bool Upgraded = false, int Seed = 1, TurnMix? Mix = null, bool Played = false)
{
    public override string ToString() =>
        $"{Encounter.GetType().Name} [{Board.Name}]{(Move != null ? $" {Monster}.{Move}" : "")}{(Power != null ? $" {Power.GetType().Name} on {On}" : "")}{(Relic != null ? $" {Relic.GetType().Name}" : "")}"
        + $"{(Orb != null ? $" {Orb.GetType().Name}" : "")}{(Card != null ? $" {Card.GetType().Name}{(Upgraded ? "+" : "")} {(Played ? "played" : "in hand")}" : "")}{(Seed != 1 ? $" seed {Seed}" : "")}{Mix}";

    public List<TurnCheck> Run()
    {
        var roll = PlayCase.StableHash(ToString());
        using var fight = Board.Fight(Card != null ? PlayBoard.CharacterOf(Card) : ModelDb.Character<Ironclad>(), Encounter, $"SEED{Seed}");
        if (Move != null)
            foreach (var enemy in fight.Combat.Enemies.Where(enemy => enemy.Monster!.GetType().Name == Monster))
            {
                var machine = enemy.Monster!.MoveStateMachine!;
                var move = (MoveState)machine.States[Move];
                enemy.Monster.SetMoveImmediate(move, forceTransition: true);
                machine.StateLog.Add(move); // as rolled: a stun that names no move after it goes on to the last one rolled (Creature.StunInternal)
            }
        if (Relic != null) Hold(fight, Relic);
        if (Power != null && !Give(fight, Power, On, roll))
            return new List<TurnCheck> { new(Turn: 1, TurnPart.EnemiesTurn, new PlayCheck(PlayResult.NotPlayable, new[] { "no enemy here can have it" })) };
        if (Mix != null)
        {
            foreach (var card in Mix.Cards) fight.Add(card);
            foreach (var relic in Mix.Relics) Hold(fight, relic);
            foreach (var (power, on) in Mix.Powers) Give(fight, power, on, PlayCase.StableHash($"{this} {power.GetType().Name}"));
        }
        if (Orb != null)
        {
            HeadlessFight.Finished(OrbCmd.AddSlots(fight.Me, 3));
            for (var i = 0; i < 2; i++) HeadlessFight.Finished(OrbCmd.Channel(new BlockingPlayerChoiceContext(), Orb.ToMutable(), fight.Me));
        }
        if (Card != null && fight.Add(Card, upgraded: Upgraded) is var added && Played)
        {
            (fight.Me.PlayerCombatState!.Energy, fight.Me.PlayerCombatState.Stars) = (20, 20);
            if (added is MadScience science) PlayCase.Tinker(science, roll);
            var target = added.TargetType == TargetType.AnyEnemy ? fight.Combat.Enemies[(int)(roll % (uint)fight.Combat.Enemies.Count)] : null;
            if (!added.CanPlayTargeting(target)) return new List<TurnCheck> { new(Turn: 1, TurnPart.EnemiesTurn, new PlayCheck(PlayResult.NotPlayable, new[] { "it can't be played here" })) };
            HeadlessFight.Play(added, target);
            if (CombatManager.Instance.IsOverOrEnding) return new List<TurnCheck> { new(Turn: 1, TurnPart.EnemiesTurn, new PlayCheck(PlayResult.NotPlayable, new[] { "it won the fight" })) };
        }
        return TurnsAgainstTheGame.Check(fight, Turns).ToList();
    }

    private static void Hold(HeadlessFight fight, RelicModel canonical)
    {
        var relic = canonical.ToMutable();
        fight.Me.AddRelicInternal(relic, silent: true);
        HeadlessFight.Finished(relic.AfterRoomEntered(fight.Run.CurrentRoom!));
        HeadlessFight.Finished(relic.BeforeCombatStart());
    }

    /// <summary>The power put on you or on an enemy that can have it, picked by <paramref name="roll"/> with its amount; false where none can.</summary>
    private static bool Give(HeadlessFight fight, PowerModel power, PowerOn on, uint roll)
    {
        // A power whose code reads its creature as one monster goes on that monster; one that makes its creature a minion (OwnerIsSecondaryEnemy) never on
        // the last that isn't, which would win the fight before the turn.
        var named = PowerReach.MonstersNamedBy(power.GetType());
        var owners = on == PowerOn.You ? new[] { fight.Me.Creature }
            : fight.Combat.Enemies.Where(enemy => (named.Count == 0 || named.Contains(enemy.Monster!.GetType()))
                && (!power.OwnerIsSecondaryEnemy || fight.Combat.Enemies.Any(other => other != enemy && other.IsPrimaryEnemy))).ToArray();
        if (owners.Length == 0) return false;
        var owner = owners[roll % (uint)owners.Length];
        fight.Apply(power, owner, power.StackType == PowerStackType.Single ? 1 : 1 + (int)(roll / 7 % 4));
        // One given a card once it's applied (NightmarePower.SetSelectedCard).
        if (owner.Powers.FirstOrDefault(applied => applied.GetType() == power.GetType()) is { } landed)
            foreach (var takes in landed.GetType().GetMethods().Where(method => method.DeclaringType == landed.GetType() && method.GetBaseDefinition() == method
                         && method.ReturnType == typeof(void) && method.GetParameters() is [{ ParameterType: { } given }] && given == typeof(CardModel)))
                takes.Invoke(landed, new object[] { fight.Combat.CreateCard(ModelDb.Card<StrikeIronclad>(), fight.Me) });
        return true;
    }
}

/// <summary>Several things at once, each picked by the mix's number: what one does to another's effect.</summary>
internal sealed record TurnMix(int Number, IReadOnlyList<(PowerModel Power, PowerOn On)> Powers, IReadOnlyList<RelicModel> Relics, IReadOnlyList<CardModel> Cards)
{
    public override string ToString() =>
        $" mix {Number}: {string.Join(", ", Powers.Select(power => $"{power.Power.GetType().Name} on {power.On}").Concat(Relics.Select(relic => relic.GetType().Name)).Concat(Cards.Select(card => $"{card.GetType().Name} in hand")))}";
}

/// <summary>The turns' cases, in an order that never changes.</summary>
internal static class TurnSweep
{
    private static readonly Lazy<List<EncounterModel>> AllEncounters = new(() =>
        ModelDb.AllEncounters.Where(encounter => encounter.GetType().Namespace?.Contains("Mocks", StringComparison.Ordinal) != true)
            .DistinctBy(encounter => encounter.GetType()).OrderBy(encounter => encounter.GetType().Name, StringComparer.Ordinal).ToList());

    public static IReadOnlyList<EncounterModel> EncountersAll => AllEncounters.Value;

    /// <summary>Every encounter on every board, five turns in a row: its enemies' own moves, in their own order.</summary>
    public static IEnumerable<TurnCase> Encounters(int seeds = 2) =>
        from encounter in EncountersAll
        from board in TurnBoard.All
        from seed in Enumerable.Range(1, seeds)
        select new TurnCase(encounter, board, Turns: 5, Seed: seed);

    /// <summary>Every move of every monster, in each encounter's first fight that has it: the move, then what it does after it.</summary>
    public static IEnumerable<TurnCase> Moves()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var encounter in EncountersAll)
            for (var seed = 1; seed <= 4; seed++)
            {
                var moves = new List<(string Monster, string Move)>();
                try
                {
                    using var fight = TurnBoard.All[0].Fight(ModelDb.Character<Ironclad>(), encounter, $"SEED{seed}");
                    // A move with nothing after it is one the game never makes (Rocket's PRECISE_SMASH_MOVE_2, a copy left in its list): its machine throws at
                    // the roll after it (MoveState.GetNextState).
                    foreach (var monster in fight.Combat.Enemies.Select(enemy => enemy.Monster!))
                        foreach (var move in monster.MoveStateMachine!.States.Values.OfType<MoveState>().Where(move => move.FollowUpState != null || move.FollowUpStateId != null)) moves.Add((monster.GetType().Name, move.Id));
                }
                catch (Exception) { continue; } // the encounter's own cases say why
                foreach (var (monster, move) in moves)
                {
                    if (!seen.Add($"{monster}.{move}")) continue;
                    foreach (var board in TurnBoard.All) yield return new TurnCase(encounter, board, Turns: 2, Monster: monster, Move: move, Seed: seed);
                }
            }
    }

    private const int EncountersPerSource = 8;

    /// <summary>Each power whose code answers a turn's end or start, damage, block or a death, on each side a fight can put it on.</summary>
    public static IEnumerable<TurnCase> Powers() =>
        from power in ModelDb.AllPowers.Where(power => ReactsToTurns(power.GetType())).OrderBy(power => power.GetType().Name, StringComparer.Ordinal)
        let sides = PowerReach.SidesOf(power)
        from side in new[] { PowerOn.You, PowerOn.Enemy }
        let named = PowerReach.MonstersNamedBy(power.GetType())
        where sides.Contains(side == PowerOn.You ? CombatSide.Player : CombatSide.Enemy) && (side == PowerOn.Enemy || named.Count == 0 && !PowerReach.Stuns(power.GetType()))
        from picked in Picked($"{power.GetType().Name} {side}", encounter => named.Count == 0 || encounter.AllPossibleMonsters.Any(monster => named.Contains(monster.GetType())))
        select new TurnCase(picked.Encounter, picked.Board, Turns: 3, Power: power, On: side);

    public static IEnumerable<TurnCase> Relics() =>
        from relic in ModelDb.AllRelics.Where(relic => ReactsToTurns(relic.GetType())).OrderBy(relic => relic.GetType().Name, StringComparer.Ordinal)
        from picked in Picked(relic.GetType().Name)
        select new TurnCase(picked.Encounter, picked.Board, Turns: 4, Relic: relic);

    public static IEnumerable<TurnCase> Orbs() =>
        from orb in ModelDb.Orbs.OrderBy(orb => orb.GetType().Name, StringComparer.Ordinal)
        from encounter in EncountersAll.Where((_, index) => index % 3 == 0)
        from board in TurnBoard.All
        select new TurnCase(encounter, board, Turns: 2, Orb: orb);

    /// <summary>Every card held as your turn ends: what its code does there, and what others ask of it.</summary>
    public static IEnumerable<TurnCase> Hands() =>
        from card in PlaySweep.Cards
        from upgraded in card.IsUpgradable ? new[] { false, true } : new[] { false }
        from picked in Picked($"{card.GetType().Name}{upgraded}").Take(3)
        select new TurnCase(picked.Encounter, picked.Board, Turns: 1, Card: card, Upgraded: upgraded);

    /// <summary>Every Attack played, then played again as your next turn starts (History Course): the enemies' intents after it are the forecast's.</summary>
    public static IEnumerable<TurnCase> Replays() =>
        from card in PlaySweep.Cards.Where(card => card.Type == CardType.Attack)
        from upgraded in card.IsUpgradable ? new[] { false, true } : new[] { false }
        from picked in Picked($"{card.GetType().Name}{upgraded} played")
        select new TurnCase(picked.Encounter, picked.Board, Turns: 1, Relic: ModelDb.Relic<HistoryCourse>(), Card: card, Upgraded: upgraded, Played: true);

    /// <summary>Boards with three powers, two relics and two cards at once, of those above, each picked by its number (the first of them always the same).</summary>
    public static IEnumerable<TurnCase> Mixes(int count)
    {
        var powers = (from power in ModelDb.AllPowers.Where(power => ReactsToTurns(power.GetType())).OrderBy(power => power.GetType().Name, StringComparer.Ordinal)
            let sides = PowerReach.SidesOf(power)
            from side in new[] { PowerOn.You, PowerOn.Enemy }
            where sides.Contains(side == PowerOn.You ? CombatSide.Player : CombatSide.Enemy)
                && (side == PowerOn.Enemy || PowerReach.MonstersNamedBy(power.GetType()).Count == 0 && !PowerReach.Stuns(power.GetType()))
            select (Power: power, On: side)).ToList();
        var relics = ModelDb.AllRelics.Where(relic => ReactsToTurns(relic.GetType())).OrderBy(relic => relic.GetType().Name, StringComparer.Ordinal).ToList();
        var cards = PlaySweep.Cards.ToList();
        for (var number = 0; number < count; number++)
        {
            T Of<T>(IReadOnlyList<T> all, string what) => all[(int)(PlayCase.StableHash($"{number} {what}") % (uint)all.Count)];
            yield return new TurnCase(Of(EncountersAll, "encounter"), Of(TurnBoard.All, "board"), Turns: 3, Mix: new TurnMix(number,
                Enumerable.Range(0, 3).Select(at => Of(powers, $"power {at}")).DistinctBy(given => given.Power.GetType()).ToList(),
                Enumerable.Range(0, 2).Select(at => Of(relics, $"relic {at}")).Distinct().ToList(), Enumerable.Range(0, 2).Select(at => Of(cards, $"card {at}")).ToList()));
        }
    }

    /// <summary>Encounters and boards picked by a name, each a different one: among the encounters <paramref name="with"/> says yes to (null: all).</summary>
    private static IEnumerable<(EncounterModel Encounter, TurnBoard Board)> Picked(string name, Func<EncounterModel, bool>? with = null)
    {
        var roll = PlayCase.StableHash(name);
        var among = with == null ? EncountersAll : EncountersAll.Where(with).ToList();
        if (among.Count == 0) yield break;
        var picked = new HashSet<(int, int)>();
        for (var i = 0; i < EncountersPerSource; i++)
        {
            var (encounter, board) = ((int)((roll + (uint)(i * 11)) % (uint)among.Count), (int)((roll / 97 + (uint)i) % (uint)TurnBoard.All.Length));
            if (picked.Add((encounter, board))) yield return (among[encounter], TurnBoard.All[board]);
        }
    }

    /// <summary>
    /// Its code overrides a hook a turn's end, the enemies' turn or your next turn's start can run: any of the game's hooks but those of a card's play, a
    /// potion, or outside a fight.
    /// </summary>
    public static bool ReactsToTurns(Type model)
    {
        for (var type = model; type != null && type != typeof(PowerModel) && type != typeof(RelicModel) && type != typeof(AbstractModel); type = type.BaseType)
            foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                if (method.IsVirtual && method.GetBaseDefinition().DeclaringType is { } declared && (declared == typeof(AbstractModel) || declared == typeof(PowerModel))
                    && Hook.IsMatch(method.Name) && !NotInATurn.IsMatch(method.Name))
                    return true;
        return false;
    }

    private static readonly Regex Hook = new("^(Before|After|Modify|TryModify|Should)", RegexOptions.Compiled);

    private static readonly Regex NotInATurn = new("CardPlay|Potion|Combat(Start|End|Victory)|Room|Reward|Map|Rest|Merchant|Shop|Act(Entered|Change)|Gold|Obtained|Deck|EnergyCost|StarCost", RegexOptions.Compiled);
}
