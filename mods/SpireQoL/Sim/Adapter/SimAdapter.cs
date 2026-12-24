using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using Sts2Mods.Core.Game;
using MegaCrit.Sts2.Core.Models.Cards;

namespace SpireQoL.Sim;

/// <summary>
/// Builds the simulator's plain state from the live game, and turns a card in hand into a
/// <see cref="SimPlay"/>. Only knowable information goes in (CLAUDE.md): what's on screen, counters
/// a player could track, and the game's rules. Random targets stay random (the simulator branches).
/// </summary>
public static partial class SimAdapter
{


    /// <summary>
    /// The stat a temporary power gives as it lands, read from its BeforeApplied (decision #620: TemporaryPowers; decisions #400, #496; Thorns, decision
    /// #560): Strength, Dexterity, Focus or Thorns (Cho Barbs' on beta, gone at the other side's turn end), null for any other. A card's or a move's lands
    /// as that stat, the power itself kept beside it so its own AfterSideTurnEnd, read from its code, takes the stat back.
    /// </summary>
    internal static PowerId? TemporaryStatOf(Type power) => TemporaryStatTypeOf(power) is { } stat ? new PowerId(stat.Name) : null;

    /// <summary>The stat's power class a temporary power gives as it lands (TemporaryStatOf), null for any other.</summary>
    internal static Type? TemporaryStatTypeOf(Type power) => TemporaryPowers.StatOf(power, SpireQoL.Procs.Programs.RuntimeCode.Read);

    // ------------------------------------------------------------------ state

    /// <summary>
    /// The state of the fight from the game (BuildFromGame). A member it couldn't read (Sts2State.ReadScope) makes it unknown, named
    /// by the member: its fallback is a guess, not the game's state. With <paramref name="pileAutoPlays"/>, each card in your piles has its play
    /// from your draw pile built (SimDrawCard.FromPile) whatever is in your hand, as when a card there auto-plays from it: a use that auto-plays the
    /// pile's top (Distilled Chaos, decision #338) gets its own start this way, never the forecast's (its profiles split by card, so every other
    /// simulation's draws would branch more). The ids are the build's own handle (BoardIds), carrying its piles' profiles for the plays translated on it.
    /// </summary>
    public static SimState Build(Player me, ICombatState combat, out Dictionary<Creature, int> ids, bool pileAutoPlays = false)
    {
        using var reads = Sts2State.TrackReads();
        using var answers = BoardReads.Open();
        var state = BuildFromGame(me, combat, out ids, pileAutoPlays);
        if (reads.Unread.Count > 0) state.Unmodelled ??= SimState.Unread(reads.Unread[0]);
        return state;
    }

    /// <summary>
    /// The fight's multiplayer scaling (MultiplayerScalingModel.GetMultiplayerScaling(encounter, act), what PowerModel's GetScaledAmountForMultiplayer
    /// multiplies by: decision #234), from the game's own math: Creature.ScaleHpForMultiplayer is hp × players × it. Null in a fight of one player
    /// (nothing is scaled) or where the game's math has no value (an act it doesn't scale).
    /// </summary>
    private static decimal? EncounterScaling(ICombatState combat)
    {
        var players = combat.Players.Count;
        if (players <= 1) return null;
        try { return Creature.ScaleHpForMultiplayer(1m, combat.Encounter, players, combat.RunState.CurrentActIndex) / players; }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>
    /// Whether a creature's death sets off Fatal (every power on it answers PowerModel.ShouldOwnerDeathTriggerFatal true: Book Repair Knife's count of
    /// the Doom kills), read from each power's class: one that doesn't override it answers true (PowerModel's own); one whose override returns a
    /// constant (Minion's false), that; any other (Reattach's: whether its other segments are dead, which can change before it dies) null, which the
    /// simulation asks of each power on it as its asker runs, from the power's code (SimEngine.DeathSetsOffFatal: decision #622).
    /// </summary>
    private static bool? DeathSetsOffFatal(Creature creature)
    {
        var answer = true;
        foreach (var power in creature.Powers)
        {
            var type = power.GetType();
            var fatal = FatalAnswers.GetOrAdd(type, ReadFatalAnswer);
            if (fatal == null) return null;
            answer &= fatal.Value;
        }
        return answer;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool?> FatalAnswers = new();

    /// <summary>A power class's answer to ShouldOwnerDeathTriggerFatal, read from its code: true without an override, a constant's, or null.</summary>
    private static bool? ReadFatalAnswer(Type type)
    {
        var method = type.GetMethod(nameof(PowerModel.ShouldOwnerDeathTriggerFatal), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public, Type.EmptyTypes);
        if (method == null || method.DeclaringType == typeof(PowerModel)) return true;
        try
        {
            var ways = SpireQoL.Procs.Programs.ProgramReader.ReadReturnedWays(method.DeclaringType!, method, SpireQoL.Procs.Programs.RuntimeCode.Read).Ways;
            return ways.Count > 0 && ways.All(way => way.Value is SpireQoL.Procs.Programs.ConstantValue) && ways.Select(way => ((SpireQoL.Procs.Programs.ConstantValue)way.Value).Value != 0).Distinct().Count() == 1
                ? ((SpireQoL.Procs.Programs.ConstantValue)ways[0].Value).Value != 0 : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// Any creature's simulator id (Who), as BuildFromGame gives them: an enemy's (its id in <paramref name="enemyIds"/>, read as each is asked), you,
    /// teammate k (<paramref name="mates"/>' order), or one of a player's pets the simulator keeps; null for any other.
    /// </summary>
    private static Func<Creature, int?> CreatureIds(Player me, List<Player> mates, IReadOnlyDictionary<Creature, int> enemyIds)
    {
        int? PlayerIdOf(Creature creature) => creature == me.Creature ? Who.You
            : mates.FindIndex(player => player.Creature == creature) is var teammateIndex and >= 0 ? Who.Teammate(teammateIndex) : null;
        return creature => enemyIds.TryGetValue(creature, out var enemyId) ? enemyId : PlayerIdOf(creature)
            ?? (creature.PetOwner is { } petOwner && PetKindOf(petOwner, creature) is { } kind && PlayerIdOf(petOwner.Creature) is { } ownerId ? Who.PetOf(ownerId, kind) : null);
    }

    /// <summary>
    /// A dead enemy the game keeps in the fight holds it open (SimState.HeldOpenByTheDead): Hook.ShouldStopCombatFromEnding asks every creature's
    /// powers and monster in the fight (IterateHookListeners), a dead one's too; here only the dead ones' are asked (a living Infested's or Stock's
    /// answer is about what its own death brings, which the simulator follows).
    /// </summary>
    internal static bool HeldOpenByTheDead(ICombatState combat)
    {
        try
        {
            return combat.Enemies.Any(enemy => enemy != null && !enemy.IsAlive
                && (enemy.Powers.Any(power => power.ShouldStopCombatFromEnding()) || enemy.Monster?.ShouldStopCombatFromEnding() == true));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The encounter's slots (EncounterModel.Slots: decision #411, what a free slot counts against); null with no encounter.</summary>
    private static int? EncounterSlotsOf(ICombatState combat)
    {
        try { return combat.Encounter?.Slots.Count; }
        catch (Exception exception) when (exception is InvalidOperationException or NullReferenceException) { return null; }
    }

    private static string? SafeString(Func<string?> read)
    {
        try { return read(); }
        catch (Exception exception) when (exception is InvalidOperationException or NullReferenceException) { return null; }
    }

    /// <summary>
    /// Whose turn the players' is (decision #927): the players taking the extra turn under way (CombatManager.PlayersTakingExtraTurn, asked of each by
    /// IsPartOfPlayerTurn; null where every one takes it, or none: the enemies' turn), and each teammate's own turn number where one isn't yours. Everyone
    /// sees both: the End Turn button lets only its players act and shows the others as ready, and the extra turn's source is on its player's belt or powers.
    /// </summary>
    internal static void FillTurnTakers(SimState state, Player me, IReadOnlyList<Player> mates)
    {
        if (mates.Count == 0) return;
        var taking = new List<int>();
        if (CombatManager.Instance.IsPartOfPlayerTurn(me)) taking.Add(Who.You);
        for (var i = 0; i < mates.Count; i++) if (CombatManager.Instance.IsPartOfPlayerTurn(mates[i])) taking.Add(Who.Teammate(i));
        if (taking.Count > 0 && taking.Count <= mates.Count) state.ExtraTurnPlayers = taking.ToArray();
        var numbers = mates.Select(mate => mate.PlayerCombatState?.TurnNumber ?? state.TurnNumber).ToArray();
        if (numbers.Any(number => number != state.TurnNumber)) state.TeammateTurnNumbers = numbers;
    }

    private static SimState BuildFromGame(Player me, ICombatState combat, out Dictionary<Creature, int> ids, bool pileAutoPlays)
    {
        var idMap = new BoardIds { You = me, Teammates = Teammates(me, combat) };
        ids = idMap;
        var state = new SimState { MainRules = BranchRules.MainRulesNow(), TurnNumber = me.PlayerCombatState?.TurnNumber ?? 0, RoundNumber = combat.RoundNumber, Dread = MoveBranches.DreadRun, EncounterScaling = EncounterScaling(combat),
            HeldOpenByTheDead = HeldOpenByTheDead(combat), EncounterSlots = EncounterSlotsOf(combat) };
        var mates = Teammates(me, combat);
        // Any creature's simulator id: the enemies' as they're given below (the map read as each is asked).
        var creatureIds = CreatureIds(me, mates, idMap);
        int? IdOf(Creature creature) => creatureIds(creature);
        var targets = combat.Players.Select(player => player.Creature).ToList();

        var nextEnemyId = 0;
        var moves = new List<(SimEnemy Enemy, MonsterModel Monster, List<int> HitsPerAttack)>();
        foreach (var creature in combat.Enemies)
        {
            var id = nextEnemyId++;
            idMap[creature] = id;
            var enemy = new SimEnemy
            {
                Id = id,
                Name = Combat.TurnEndModel.SafeTitle(creature.Monster!),
                Monster = creature.Monster?.GetType().Name ?? "",
                Hp = creature.CurrentHp,
                Block = creature.Block,
                Hittable = creature.IsAlive && BoardReads.Hittable(creature),
                HpShownInfinite = creature.HpDisplay.IsInfinite(),
                Stunned = creature.IsStunned,
                Poison = SafeInt(() => creature.GetPower<PoisonPower>()?.CalculateTotalDamageNextTurn() ?? 0),
                IntendsToAttack = creature.IsAlive && SafeBool(() => creature.Monster?.IntendsToAttack == true),
            };
            // Every power, with the numbers its model keeps (Curl Up, Sneaky, Skittish, Thorns, Burrowed, Asleep, Slumber, Flutter,
            // Plow, Shriek, The Gambit, Slippery, Hard to Kill, Intangible, Hardened Shell, Barricade, Strength, Weak...).
            enemy.Powers = SimReaders.Powers(creature, IdOf);
            enemy.Fields = SimReaders.Fields(creature.Powers, IdOf);
            enemy.DeathSetsOffFatal = DeathSetsOffFatal(creature);
            foreach (var power in creature.Powers) SimReaders.AddVars(state, id, power);
            enemy.StartedAlive = creature.IsAlive;
            // The creatures its death adds (Surprise's gremlins), read from its powers' AfterDeath code, with every HP each can start with.
            if (creature.IsAlive) enemy.Spawns = SpawnsOf(creature, combat);
            // Its move rules, where one of its powers' code stuns it naming the move after it (decisions #307, #930).
            if (creature.IsAlive && creature.Powers.Any(power => SimModels.Get(power.GetType().Name) is ReadModel { NeedsMoveRules: true })) enemy.Rules = MoveRulesOf(creature);
            if (!creature.IsAlive) enemy.Hp = 0;
            // What a teammate's move rules ask of it (decision #411): its next move, unless its intent hides it, and whether it stands in a slot.
            enemy.InSlot = creature.SlotName != null && combat.Encounter?.Slots.Contains(creature.SlotName) == true;
            enemy.MaxHp = creature.MaxHp; // what a heal is capped at (decision #417)
            if (creature.Monster is { } own)
            {
                if (creature.IsAlive) enemy.NextMoveId = SafeString(() => own.NextMove.Intents.Any(intent => intent is HiddenIntent or UnknownIntent) ? null : own.NextMove.Id);
                // The numbers of its own its rules ask, dead or not (the Test Subject waiting to revive asks its Respawns).
                enemy.Fields = MoveConditions.CounterFields(own, enemy.Fields);
                // Its own hooks read from its code, a listener of this enemy (decision #427): the state they store and ask, as the game has it now, and
                // whether its next move can transition away (what an unforced SetMoveImmediate asks: Queen's Enrage).
                if (SimModels.Monster(enemy.Monster) is { } hooks) enemy.Fields = MoveConditions.OwnStateFields(own, hooks.Spec, enemy.Fields);
                if (creature.IsAlive) enemy.CanTransitionAway = CanTransitionAway(own.NextMove);
            }
            // Dead and still in the fight (its powers' code kept it: a creature that isn't is removed as it dies), it takes its turn as every enemy in the
            // fight does (decision #431: Decimillipede's Reattach): its move read as a living one's is, one with no attack (a dead one's attack isn't
            // followed: none of the game's kept dead creatures has one).
            enemy.KeptDead = !creature.IsAlive && creature.Monster != null && SafeBool(() => !creature.Monster.NextMove.Intents.OfType<AttackIntent>().Any());
            if (creature.Monster != null && (creature.IsAlive || enemy.KeptDead))
            {
                try
                {
                    var intent = new List<IntentHit>();
                    var hitsPerAttack = new List<int>();
                    foreach (var attack in creature.Monster.NextMove.Intents.OfType<AttackIntent>())
                    {
                        var perHit = attack.GetSingleDamage(targets, creature);
                        hitsPerAttack.Add(Math.Max(1, attack.Repeats));
                        for (var i = 0; i < Math.Max(1, attack.Repeats); i++) enemy.Hits.Add(perHit);
                        // the hit's base and the captured terms on each player; the models (its Strength and Weak, your Vulnerable,
                        // Intangible...) apply as it lands, so what your cards change shows.
                        if (intent == null || attack.DamageCalc == null) { intent = null; continue; }
                        var damageCalc = attack.DamageCalc();
                        var terms = new Dictionary<int, CapturedTerms> { [Who.You] = SimReaders.Damage(me.RunState, combat, card: null, creature, me.Creature, damageCalc, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move) };
                        for (var teammateIndex = 0; teammateIndex < mates.Count; teammateIndex++)
                            terms[Who.Teammate(teammateIndex)] = SimReaders.Damage(me.RunState, combat, card: null, creature, mates[teammateIndex].Creature, damageCalc, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move);
                        for (var i = 0; i < Math.Max(1, attack.Repeats); i++) intent.Add(new IntentHit(damageCalc) { Captured = terms });
                    }
                    if (intent is { Count: > 0 }) enemy.Intent = intent;
                    moves.Add((enemy, creature.Monster, hitsPerAttack));
                }
                catch
                {
                    // intent unavailable: no attack
                }
            }
            state.Enemies.Add(enemy);
        }
        // Each enemy's move as its code runs it (decision #195): what it does before a later hit (Vulnerable on you, Strength to an ally),
        // read once every enemy has its id.
        foreach (var (enemy, monster, hitsPerAttack) in moves)
        {
            enemy.Move = MoveOf(monster, hitsPerAttack, IdOf, combat);
            // Stunned on the board, its move read is the stunned move its stun's wrapper holds (Bowlbug Rock's Dizzy): what it makes stunned.
            enemy.MoveIsStunned = enemy.Stunned && enemy.Move != null && SafeBool(() => !ReferenceEquals(Performer(monster.NextMove), Sts2State.Private(monster.NextMove, ReflectedMembers.OnPerform, fallback: null)));
            // The monster's own state its move asks (Bowlbug Rock's IsOffBalance: decision #271), as the game has it now.
            if (enemy.Move != null) enemy.Fields = MoveConditions.StateFields(monster, enemy.Move, enemy.Fields);
            // The moves its powers' code can set it to (Steam Eruption's AboutToBlowState as the Waterfall Giant dies: decision #276).
            enemy.SetMoves = SetMovesOf(monster.Creature, IdOf, combat, targets);
        }

        // The history ledger (decision #191): the questions this board's models ask of the fight's log, each player's counts seeded here, once.
        state.History = HistoryLedger.QueriesFor(combat);
        FillPlayer(state.You, me, combat, IdOf);
        state.You.Fight = HistoryLedger.Seed(state.History, me, combat, ref state.You.Turn);
        foreach (var power in me.Creature.Powers) SimReaders.AddVars(state, Who.You, power);
        foreach (var relic in me.Relics) SimReaders.AddVars(state, Who.You, relic);
        FillAutoPlays(state.You, me, combat, ids);
        state.CostsUnknown = CostPassesNotRun(combat);
        FillDrawPile(state.You, me, combat, idMap, state.History, pileAutoPlays);
        // I Am Invincible's name as the game shows it, for its block in Incoming Damage's breakdown as it plays itself at your turn's end (decision #657).
        if (PileType.Draw.GetPile(me).Cards.Concat(PileType.Discard.GetPile(me).Cards).Concat(PileType.Hand.GetPile(me).Cards).FirstOrDefault(ActsFromTopOfDrawPile) is { } actsFromTop)
            state.Titles["card:" + actsFromTop.GetType().Name] = SafeCardTitle(actsFromTop);
        FillSurvival(state.You, me);

        // Teammates (multiplayer): built like you (FillPlayer), in player order. Decision #25: their hand is
        // used too (their Ethereal exhausts can kill enemies); what's shown runs without it (SimState.WithoutTeammateHands).
        // Each enemy hit's amount on each teammate goes through the game's damage math for them.
        var players = combat.Players.ToList();
        var myIndex = players.IndexOf(me);
        var teamCreatures = new List<Creature>();
        for (var i = 0; i < players.Count; i++)
        {
            var other = players[i];
            if (!IsTeammate(other, me)) continue;
            var creature = other.Creature;
            var player = new SimPlayer();
            FillPlayer(player, other, combat, IdOf);
            player.Fight = HistoryLedger.Seed(state.History, other, combat, ref player.Turn);
            var mateId = Who.Teammate(state.Teammates.Count);
            foreach (var power in creature.Powers) SimReaders.AddVars(state, mateId, power);
            foreach (var relic in other.Relics) SimReaders.AddVars(state, mateId, relic);
            FillAutoPlays(player, other, combat, ids, mateId);
            player.Unseen = UnseenCardsOf(player, other, combat, ids, mateId);
            // Their draw and discard piles by count (decision #730: you can view both), for their draws in the simulation: their draw pile isn't followed by card.
            // Unreadable, neither: their draws counted alone, as before (never an empty pile that stops them).
            try
            {
                (player.DrawPileCount, player.DiscardPileCount) = (PileType.Draw.GetPile(other).Cards.Count, PileType.Discard.GetPile(other).Cards.Count);
            }
            catch
            {
                (player.DrawPileCount, player.DiscardPileCount) = (null, null);
            }
            FillSurvival(player, other); // their potions show in the game's expanded player view, their relics on screen
            state.Teammates.Add(player);
            teamCreatures.Add(creature);
            if (i < myIndex) state.TeammatesBeforeMe++;
        }
        FillTurnTakers(state, me, mates);
        // The pets the simulator keeps (each player's Osty, the Wuppy relic's): their powers' values under the pet's own id, as a player's are; one
        // that keeps numbers of its own makes the state unknown (TRACKER §22 "Pets, the rest": SimEngine.FieldsOf keeps none for a pet).
        foreach (var player in players)
            if (player == me || IsTeammate(player, me))
                foreach (var pet in player.Creature.Pets)
                    if (PetKindOf(player, pet) != null && IdOf(pet) is { } petId)
                        foreach (var power in pet.Powers)
                        {
                            SimReaders.AddVars(state, petId, power);
                            if (PetPowerUnread(power) is { } why) state.Unmodelled ??= why;
                        }
        // The powers on the players' side whose next duration tick is skipped (PowerModel.SkipNextDurationTick: a debuff that came during the
        // enemies' turn keeps its stack through that turn's end, PowerCmd.TickDownDuration).
        foreach (var player in players)
            foreach (var creature in player.Creature.Pets.Prepend(player.Creature))
                if (IdOf(creature) is { } creatureId)
                    foreach (var power in creature.Powers)
                        if (power.SkipNextDurationTick) state.TickSkips = state.TickSkips.With(SimKeys.Owned(power.GetType().Name, creatureId), amount: 1);
        if (teamCreatures.Count > 0)
        {
            foreach (var (creature, id) in ids)
            {
                if (!creature.IsAlive || creature.Monster == null || state.Enemy(id) is not { } enemy) continue;
                foreach (var teamCreature in teamCreatures) enemy.TeammateHits.Add(HitsOn(creature, teamCreature, me, combat) ?? enemy.Hits);
            }
        }
        return state;
    }

    /// <summary>
    /// A player's HP, and what keeps them alive at 0 (the Death Skull, Fairy in a Bottle), the same for every player (decision #93): the heal brings
    /// them from 0 to that much (CreatureCmd.Heal; the HP setter drops the fraction).
    /// </summary>
    private static void FillSurvival(SimPlayer simPlayer, Player player)
    {
        simPlayer.Hp = player.Creature.CurrentHp;
        simPlayer.MaxHp = player.Creature.MaxHp;
        // Dead on the board, out of the fight (CreatureCmd.Kill's Player.DeactivateHooks): their relics, powers and cards hear nothing (the game's
        // hook listeners leave out a player not IsActiveForHooks), as one who dies in a simulation (SimPlayer.HooksDeactivated), and dead: no hit lands
        // on them while another lives (decision #565). A death Lizard Tail or Fairy in a Bottle holds back keeps their hooks on at 0 HP: alive.
        simPlayer.ReadOnTheBoard(activeForHooks: SafeBool(() => player.IsActiveForHooks), alive: player.Creature.IsAlive);
        var maxHp = player.Creature.MaxHp;
        simPlayer.Fairies = SafeInt(() => player.Potions.Count(CountsAsFairy));
        // The potions in their belt (on screen): a potion's use takes one (decision #313), which Belt Buckle's code counts.
        simPlayer.Potions = SafeInt(() => player.Potions.Count());
        simPlayer.PotionSlots = SafeInt(() => player.MaxPotionCount);
        simPlayer.FairyHeal = Math.Max(1, (int)(maxHp * 0.3m));
        // Lizard Tail is a read model (decision #715): its ShouldDieLate and AfterPreventingDeath run as hooks, its use its own data.
    }

    /// <summary>
    /// A card's cost before global modifiers (CardEnergyCost.GetWithModifiers(CostModifiers.Local): SimHandCard.LocalCost, decision #334); null for
    /// an X cost.
    /// </summary>
    internal static int? LocalCostOf(CardModel card) => card.EnergyCost.CostsX ? null : card.EnergyCost.GetWithModifiers(CostModifiers.Local);

    /// <summary>
    /// Why a card in your hand costs what you couldn't know (SimHandCard.CostUnknown, decision #531): the game masks it as 0 (a free power, Brilliant
    /// Scarf's free card) and a roll could have changed it unseen (Procs/FreeCards.CostHidden); null where you know it, and for a teammate's card.
    /// </summary>
    internal static string? CostUnknownOf(CardModel card, Player me, int owner) =>
        owner == Who.You && !card.EnergyCost.CostsX && SpireQoL.Procs.FreeCards.Masked(card, me) && SpireQoL.Procs.FreeCards.CostHidden(card, me) ? HiddenCostReason : null;

    internal const string HiddenCostReason = "a cost in your hand you couldn't see (shown as 0 when it changed), which this turn reads once that's lifted";

    /// <summary>
    /// A card's star cost before the listeners' pass (CardModel.CurrentStarCost: SimHandCard.LocalStarCost, decision #386); null when it costs no stars
    /// (a negative star cost, none, or X stars: CostsEnergyOrStars counts neither).
    /// </summary>
    internal static int? LocalStarCostOf(CardModel card) => card.HasStarCostX || card.CurrentStarCost < 0 ? null : card.CurrentStarCost;

    /// <summary>
    /// A card's cost before any modifier (CardEnergyCost.GetWithModifiers(CostModifiers.None)) or its base star cost is above 0: Mummified Hand's first
    /// narrowing (SimHandCard.CostsBeforeModifiers, decision #389).
    /// </summary>
    internal static bool CostsBeforeModifiersOf(CardModel card) => card.EnergyCost.GetWithModifiers(CostModifiers.None) > 0 || card.BaseStarCost > 0;

    /// <summary>
    /// Why a hand card's live cost isn't known on this board (SimState.CostsUnknown, decision #334): the first of the game's hook listeners
    /// (CombatState.IterateHookListeners) whose class has a cost pass (TryModifyEnergyCostInCombat, its Late pass, TryModifyStarCost: decision #386)
    /// the simulator doesn't run: a class not read whole (Tangled's, whose AfterApplied loop doesn't read yet), a card's own hook (Cho Limbs, Coda).
    /// Null when every one runs.
    /// </summary>
    internal static string? CostPassesNotRun(ICombatState combat)
    {
        try
        {
            foreach (var model in BoardReads.Listeners(combat))
            {
                var type = model.GetType();
                foreach (var pass in CostPassesOf(type))
                    if (SimModels.Get(type.Name) is not { } simModel || !simModel.Overrides(pass))
                        return $"{type.Name}'s {pass} changes what cards cost, and the simulator doesn't run it";
            }
            return null;
        }
        catch (Exception exception)
        {
            return $"the cost passes on the board couldn't be read ({exception.GetType().Name})";
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, string[]> CostPasses = new();

    /// <summary>The cost passes a class overrides (its own or a base class's below AbstractModel).</summary>
    private static string[] CostPassesOf(Type type) => CostPasses.GetOrAdd(type, modelType =>
        new[] { nameof(SimModel.TryModifyEnergyCostInCombat), nameof(SimModel.TryModifyEnergyCostInCombatLate), nameof(SimModel.TryModifyStarCost) }
            .Where(pass => modelType.GetMethod(pass, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance) is { } method
                           && method.DeclaringType != typeof(AbstractModel))
            .ToArray());

    /// <summary>A potion SimPlayer.Fairies counts: one whose revive the simulator follows (Fairy in a Bottle).</summary>
    internal static bool CountsAsFairy(PotionModel potion) => potion.GetType().Name == "FairyInABottle";

    /// <summary>
    /// A player's end-of-turn auto-plays (the auto-play phase, before BeforeSideTurnEnd): Stampede and Simpleton pick from
    /// their hand, Howl from Beyond plays from their exhaust pile, and I Am Invincible from the top of their draw pile when
    /// that's certain (every card there is a copy of it). Auto-plays get no procs from the rules (Combat/CardPredictions).
    /// For a teammate (<paramref name="owner"/>) the same, with their hand's cards played as theirs (SimAdapter.Play with them as the
    /// owner): what the checks use (decision #25: everything that isn't a roll); what's shown leaves their hand out
    /// (SimState.WithoutTeammateHands) unless Count teammates' hands is on, and follows each card it could hold (UnseenCardsOf).
    /// </summary>
    private static void FillAutoPlays(SimPlayer player, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner = Who.You)
    {
        try
        {
            // Stampede and Simpleton are read models (decision #756): their amounts the powers' read in order with the rest (FillPlayer), their picks their
            // AfterAutoPostPlayPhaseEntered's from the hand followed here.
            // The cards in your hand that auto-play cards of your piles (decision #360): what the board reads for them.
            var sources = owner == Who.You ? PileAutoPlaySources(me) : new List<PileAutoPlaySource>();
            var fromHand = sources.Any(source => source.Read.Pile == SimPile.Hand);
            // A card of yours upgrading every card in your hand (decision #363): each hand card's upgraded play read too (SimHandCard.Upgraded).
            var handUpgraded = owner == Who.You && PilesYourCardsUpgrade(me).HasFlag(UpgradedPiles.Hand);
            if (sources.Count > 0) player.PileAutoPlays = new SimPileAutoPlays(sources.Where(source => source.Readable).Select(source => source.Key).ToList()) { FromHand = fromHand };
            // A card in the hand whose play gives Stampede or Simpleton (the Simpleton card): its play sets the auto-play off as this turn ends, from
            // the hand as it stands then, so the hand's cards are read for it as they would be with the power on.
            var given = GivenFromHand(me);
            var simpleton = player.Simpleton > 0 || given.Simpleton;
            if (player.Stampede > 0 || simpleton || given.Stampede || fromHand)
            {
                player.AutoHand = new List<SimHandCard>();
                foreach (var card in Sts2State.Hand(me))
                {
                    if (BoardReads.Keywords(card).Contains(CardKeyword.Unplayable))
                    {
                        // With Simpleton, Mummified Hand's free card can be one of these (it picks among your whole hand: decision #393): its costs, no plays.
                        if (simpleton)
                            (player.UnplayableHand ??= new()).Add(new SimHandCard
                            {
                                Id = HandId(card), Name = card.GetType().Name, IsAttack = card.Type == CardType.Attack,
                                Cost = card.EnergyCost.CostsX ? SimHandCard.XCost : card.EnergyCost.GetResolved(),
                                LocalCost = LocalCostOf(card), LocalStarCost = LocalStarCostOf(card), CostUnknown = CostUnknownOf(card, me, owner), CostsBeforeModifiers = CostsBeforeModifiersOf(card), Card = SimReaders.CostedFacts(card),
                            });
                        continue;
                    }
                    player.AutoHand.Add(new SimHandCard
                    {
                        Id = HandId(card),
                        Name = card.GetType().Name,
                        IsAttack = card.Type == CardType.Attack,
                        Cost = card.EnergyCost.CostsX ? SimHandCard.XCost : card.EnergyCost.GetResolved(),
                        LocalCost = LocalCostOf(card), LocalStarCost = LocalStarCostOf(card), CostUnknown = CostUnknownOf(card, me, owner), CostsBeforeModifiers = CostsBeforeModifiersOf(card), Card = SimReaders.CostedFacts(card),
                        Plays = AutoPlays(card, me, combat, ids, owner),
                        AutoPlayedBy = AutoPlayedBy(card, sources),
                        Upgraded = handUpgraded || owner == Who.You && UpgradesTakenOff(me, card) > 0 ? UpgradedHandCard(card, me, combat, ids, owner, sources) : null,
                    });
                }
            }
            // A teammate's copies of the classes whose own hooks act wherever a copy is (decision #553: Howl from Beyond playing itself from their exhaust pile);
            // yours are followed through your piles (FillDrawPile).
            if (owner != Who.You) player.HoldCopies(TeammateCopies(me, combat, ids, owner));
            var drawPile = PileType.Draw.GetPile(me).Cards;
            if (drawPile.Count > 0 && drawPile.All(ActsFromTopOfDrawPile))
            {
                // Its play of itself from there (decision #657: CardCmd.AutoPlay of it, a card play whose block goes through the block math as it lands, its
                // card what a listener's ShouldPlay asks: decision #476). Its play not built: unknown where it plays (SimEngine.PlayFromPile).
                var top = drawPile[0];
                SimDrawCard InvincibleProfile(CardModel card) => new($"{card.GetType().Name}+{card.CurrentUpgradeLevel}/{card.Enchantment?.GetType().Name}")
                    { ActsFromTop = true, FromPile = FromPile(card, top, me, combat, ids, owner) };
                player.InvincibleTop = InvincibleProfile(top);
                // One that can be upgraded, with its upgraded copy's profile (decision #734), for an upgrade of every card of that pile.
                if (Safe(() => top.IsUpgradable))
                {
                    SimDrawCard? upgradedTop;
                    try { upgradedTop = InvincibleProfile(SpireQoL.Cards.UpgradedCopy.Of(top)); }
                    catch { upgradedTop = null; }
                    player.InvincibleTop = player.InvincibleTop with { Upgradable = true, UpgradedTo = upgradedTop };
                }
                player.InvincibleDrawPile = drawPile.Count;
            }
        }
        catch
        {
            // unreadable: a pick Stampede or Simpleton makes from the hand is unknown (SimEngine.AutoPlayFromHand: no hand read for it), never none
            player.AutoHand = player.UnplayableHand = null;
            player.PileAutoPlays = null; // a card's auto-play of your piles' cards is unknown then (AutoPlayCardsAction: not read)
            if (owner != Who.You) player.Copies = null; // their copies in no pile followed then (SimEngine.PileCopies: each of their cards)
        }
    }

    /// <summary>
    /// A card whose own hook plays it (decision #553, ReadModel.PlaysItself, read from its code: Howl from Beyond's AfterAutoPostPlayPhaseEntered from its owner's
    /// exhaust pile as the turn ends): exhausted, it acts.
    /// </summary>
    internal static bool PlaysItself(CardModel card) => SimModels.Get(card.GetType().Name) is ReadModel { PlaysItself: true };

    /// <summary>
    /// A teammate's copies of the card classes whose own hooks act wherever a copy is (decision #553; SimPlayer.Copies): their draw and discard piles aren't
    /// followed by card (no draw pile is read for them) and their hand is theirs (decision #25), so the copies there are held as in one of those piles, which
    /// isn't followed (SimCopyPile.Unfollowed: never in their exhaust or play pile); the ones in their exhaust and play piles are held there. Each by its class,
    /// upgrade and enchantment, with its play of itself built as theirs where its own hook plays it (Howl from Beyond's: SimDrawCard.PlaysItself). Null: none.
    /// </summary>
    private static IReadOnlyList<SimFollowedCopy>? TeammateCopies(Player mate, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner)
    {
        List<SimFollowedCopy>? copies = null;
        foreach (var (pile, at) in new[] { (PileType.Hand, SimCopyPile.Unfollowed), (PileType.Draw, SimCopyPile.Unfollowed), (PileType.Discard, SimCopyPile.Unfollowed), (PileType.Exhaust, SimCopyPile.Exhaust), (PileType.Play, SimCopyPile.Play) })
            foreach (var card in pile.GetPile(mate).Cards)
            {
                var name = card.GetType().Name;
                if (!SimEngine.FollowsCopies(name)) continue;
                var itself = PlaysItself(card) ? PlaysItselfOf(card, mate, combat, ids, owner) : null;
                var profile = new SimDrawCard($"{name}+{card.CurrentUpgradeLevel}/{card.Enchantment?.GetType().Name}") { Listens = name, PlaysItself = itself, Upgradable = Safe(() => card.IsUpgradable) };
                (copies ??= new()).Add(new SimFollowedCopy(profile, at));
            }
        return copies;
    }

    /// <summary>
    /// How a card plays when its own hook plays it (decision #553: SimDrawCard.PlaysItself, Howl from Beyond's CardCmd.AutoPlay of itself), for its owner: as a
    /// pile's card plays (FromPile), from no hand, so its leaving the hand changes nothing (FromNoHand). Null where it can't be built.
    /// </summary>
    private static SimHandCard? PlaysItselfOf(CardModel card, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner = Who.You) =>
        FromPile(card, card, me, combat, ids, owner);

    /// <summary>The end-of-turn auto-plays a card in the hand gives as it plays (PowerCmd.Apply of StampedePower or SimpletonPower in its OnPlay).</summary>
    private static (bool Stampede, bool Simpleton) GivenFromHand(Player me)
    {
        bool stampede = false, simpleton = false;
        foreach (var card in Sts2State.Hand(me))
            foreach (var power in Diagnostics.CardCoverage.PowersApplied(card.GetType()))
            {
                stampede |= power.Name == PowerId.Stampede.Name;
                simpleton |= power.Name == PowerId.Simpleton.Name;
            }
        return (stampede, simpleton);
    }

    /// <summary>
    /// The powers a card in the hand gives as it plays (PowerCmd.Apply in its OnPlay), whose draw hooks may hear a draw of that same play (decision #943: Game
    /// Piece's as Hellraiser is played), so the draw pile's profiles hold what they ask of a card drawn as they do for a power already there.
    /// </summary>
    private static IEnumerable<AbstractModel> PowersGivenFromHand(Player me) =>
        Sts2State.Hand(me).SelectMany(card => Diagnostics.CardCoverage.PowersApplied(card.GetType())).Distinct()
            .Select(power => ModelDb.GetByIdOrNull<AbstractModel>(ModelDb.GetId(power))).OfType<AbstractModel>();

    /// <summary>
    /// A card in your hand whose play auto-plays cards of your piles (decision #360: CardAutoPlaysOf), with what it's read with: its own board and program,
    /// for its filters. Readable: the board can follow it; not when its filter lets an Unplayable card of your hand through (the hand's followed cards,
    /// AutoHand, are the playable ones), as Cho Chorus' tags alone would.
    /// </summary>
    internal sealed record PileAutoPlaySource(string Key, CardAutoPlayRead Read, CardModel Card, Procs.Programs.ProgramBoard Board, Procs.Programs.ModelProgram Program, bool Readable);

    /// <summary>
    /// A hand card as an auto-play picks it once upgraded (decision #363): its upgraded copy's cost, facts and plays, played as the card in your hand (its id);
    /// null when it can't be upgraded or its copy can't be read.
    /// </summary>
    private static SimHandCard? UpgradedHandCard(CardModel card, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner, IReadOnlyList<PileAutoPlaySource> sources)
    {
        if (!SafeBool(() => card.IsUpgradable)) return null;
        try
        {
            var copy = SpireQoL.Cards.UpgradedCopy.Of(card);
            var id = HandId(card);
            var plays = AutoPlays(copy, me, combat, ids, owner);
            foreach (var play in plays)
                if (play.HandCard == HandId(copy))
                {
                    play.HandCard = id;
                    if (play.Card != null) play.Card = play.Card with { Card = play.Card.Card with { HandId = id } };
                }
            return new SimHandCard
            {
                Id = id, Name = card.GetType().Name, IsAttack = copy.Type == CardType.Attack,
                Cost = copy.EnergyCost.CostsX ? 999999999 : copy.EnergyCost.GetResolved(),
                LocalCost = LocalCostOf(copy), LocalStarCost = LocalStarCostOf(copy), CostsBeforeModifiers = CostsBeforeModifiersOf(copy), Card = SimReaders.CostedFacts(copy), Plays = plays, AutoPlayedBy = AutoPlayedBy(copy, sources),
            };
        }
        catch { return null; }
    }

    /// <summary>The auto-plays of <paramref name="cards"/>' plays that upgrade each card first on the board (Knife Trap+: its upgrade step's condition holds), by key.</summary>
    private static HashSet<string> CardAutoPlaysUpgrading(IEnumerable<CardModel> cards) =>
        cards.SelectMany(card => CardAutoPlaysOf(card.GetType())
                .Where(entry => entry.Upgrade is { } upgrade && Procs.Programs.ProgramEvaluator.Holds(upgrade.Condition ?? Procs.Programs.ProgramCondition.Always,
                    Procs.Programs.ProgramBoard.For(card), Procs.Programs.CardPrograms.Of(card.GetType())) == true)
                .Select(entry => entry.Key))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Your hand's cards that auto-play cards of your piles, each auto-play once (by its key).</summary>
    internal static List<PileAutoPlaySource> PileAutoPlaySources(Player me)
    {
        var sources = new List<PileAutoPlaySource>();
        foreach (var card in Sts2State.Hand(me))
            foreach (var (key, read, _, _) in CardAutoPlaysOf(card.GetType()))
            {
                if (sources.Any(source => source.Key == key)) continue;
                var board = Procs.Programs.ProgramBoard.For(card);
                var program = Procs.Programs.CardPrograms.Of(card.GetType());
                var readable = read.Pile != SimPile.Hand || read.Filter == null
                    || Sts2State.Hand(me).Where(other => BoardReads.Keywords(other).Contains(CardKeyword.Unplayable)).All(other => Procs.Programs.ProgramEvaluator.Passes(read.Filter, other, board, program) == false);
                sources.Add(new PileAutoPlaySource(key, read, card, board, program, readable));
            }
        return sources;
    }

    /// <summary>
    /// The auto-plays of <paramref name="sources"/> whose filter lets <paramref name="card"/> through (its key; "/else" for a fallback's; with "?" when the
    /// filter can't be asked of it), sorted; null with none.
    /// </summary>
    internal static IReadOnlyList<string>? AutoPlayedBy(CardModel card, IReadOnlyList<PileAutoPlaySource> sources)
    {
        if (sources.Count == 0) return null;
        var keys = new List<string>();
        void Ask(string key, Procs.Programs.LambdaValue? filter, PileAutoPlaySource source)
        {
            switch (filter == null ? true : Procs.Programs.ProgramEvaluator.Passes(filter, card, source.Board, source.Program))
            {
                case true: keys.Add(key); break;
                case null: keys.Add(key + "?"); break;
            }
        }
        foreach (var source in sources)
        {
            Ask(source.Key, source.Read.Filter, source);
            if (source.Read.Fallback != null) Ask(source.Key + "/else", source.Read.Fallback, source);
        }
        return keys.Count == 0 ? null : keys.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The creatures' ids of one board read (Build's) and that read's own draw profiles (decision #338): each card in your piles and its profile
    /// (FillDrawPile), what a play translated on this board names as the cards a take from your piles can take (TakeToHandAction), and with
    /// Reboot in your hand, your hand's cards as they join your draw pile (ShuffleDrawPileAction). The build's own, so a second build in a frame
    /// (a potion's own start) can't change what the plays translated on the first one read. Until its piles are read (a play the build itself
    /// translates: a hand card's auto-play, a pile card's play) it has none (ProfilesRead false).
    /// </summary>
    public sealed class BoardIds : Dictionary<Creature, int>
    {
        /// <summary>Whose board it is ("you"): a teammate's card names the players from their side, and this is which of them is you (OthersOf).</summary>
        public Player? You { get; init; }
        /// <summary>Your teammates as the board numbered them (Who.Teammate): the living ones then, whoever dies after.</summary>
        public IReadOnlyList<Player> Teammates { get; init; } = Array.Empty<Player>();

        /// <summary>The simulator's id of the creature <paramref name="card"/> was played at: an enemy's, or for a card aimed at a teammate (AnyAlly) a player's; none for no target.</summary>
        public static int AimOf(IReadOnlyDictionary<Creature, int> ids, CardModel card, Creature? target)
        {
            if (target == null) return Who.None;
            if (ids.TryGetValue(target, out var id)) return id;
            if (card.TargetType != TargetType.AnyAlly || ids is not BoardIds board) return Who.None;
            if (ReferenceEquals(board.You?.Creature, target)) return Who.You;
            for (var i = 0; i < board.Teammates.Count; i++)
                if (ReferenceEquals(board.Teammates[i].Creature, target)) return Who.Teammate(i);
            return Who.None;
        }
        public IReadOnlyDictionary<CardModel, SimDrawCard> DrawProfiles { get; internal set; } = EmptyProfiles;
        public bool ProfilesRead { get; internal set; }
        /// <summary>Each card in your hand as it lands in your discard or draw pile once played (decision #392): its profile, or what it turns into after its play.</summary>
        public IReadOnlyDictionary<CardModel, SimDrawCard> PlayedProfiles { get; internal set; } = EmptyProfiles;
        /// <summary>Each card in your hand as it lands in your exhaust pile once played, where that pile's cards are followed one by one (Eidolon, Knife Trap).</summary>
        public IReadOnlyDictionary<CardModel, SimDrawCard> ExhaustedPlayedProfiles { get; internal set; } = EmptyProfiles;
        /// <summary>Each card in your exhaust pile as its profile there, where that pile's cards are followed one by one (Eidolon, Knife Trap).</summary>
        public IReadOnlyDictionary<CardModel, SimDrawCard> ExhaustProfiles { get; internal set; } = EmptyProfiles;
        /// <summary>
        /// Each card in your hand whose play makes a copy of itself into your discard or draw pile (decision #814: Anger, Undeath, Adaptive Strike, Outrage),
        /// as that copy: its clone (its keywords, upgrade and enchantment kept: CardModel.CreateClone) as it enters the fight.
        /// </summary>
        public IReadOnlyDictionary<CardModel, SimDrawCard> ClonedProfiles { get; internal set; } = EmptyProfiles;
    }

    /// <summary>
    /// The cards of yours the game shows auto-played inside a play (the play audit's: decision #738), as the simulation of the board <paramref name="ids"/>
    /// were read with names them: each card's id in your hand, every profile it had there (its pile's, and what it lands as once played), and the enemy it
    /// was aimed at. Null where that board's piles weren't read (no profile could name a pile's card).
    /// </summary>
    internal static IReadOnlyList<SimMadeAutoPlay>? MadeAutoPlaysOf(IEnumerable<(CardModel Card, Creature? Target)> played, IReadOnlyDictionary<Creature, int> ids)
    {
        if (ids is not BoardIds { ProfilesRead: true } board) return null;
        return played.Select(autoPlay =>
        {
            var profiles = new List<string>(capacity: 4);
            foreach (var read in new[] { board.DrawProfiles, board.PlayedProfiles, board.ExhaustedPlayedProfiles, board.ExhaustProfiles })
                if (read.TryGetValue(autoPlay.Card, out var profile) && !profiles.Contains(profile.Key)) profiles.Add(profile.Key);
            return new SimMadeAutoPlay(HandId(autoPlay.Card), profiles, BoardIds.AimOf(ids, autoPlay.Card, autoPlay.Target));
        }).ToList();
    }

    private static readonly IReadOnlyDictionary<CardModel, SimDrawCard> EmptyProfiles = new Dictionary<CardModel, SimDrawCard>();

    /// <summary>The draw profiles of the board <paramref name="ids"/> were read with, or null where they aren't read (yet, or ids made by hand).</summary>
    internal static IReadOnlyDictionary<CardModel, SimDrawCard>? DrawProfilesOf(IReadOnlyDictionary<Creature, int> ids) =>
        ids is BoardIds { ProfilesRead: true } board ? board.DrawProfiles : null;

    /// <summary>
    /// Whether a drawn card's being a Status changes what the board does (decision #195, round five): a question to the fight's log the board
    /// asks counts the Statuses drawn (the history ledger's, read from every card, power and relic: Iteration's), or a hook of a model of yours
    /// read from its code tests the drawn card's type. A rule from what's asked, never a power's name.
    /// </summary>
    internal static bool AsksDrawnStatus(IEnumerable<HistoryQuery> questions, IEnumerable<AbstractModel> models) =>
        questions.Any(question => question.Kind == HistoryKind.CardDrawn && question.CardType == SimCardType.Status)
        || models.Any(model => SimModels.Get(SimReaders.ModelName(model)) is ReadModel read && DrawAsksOf(read).Type);

    /// <summary>
    /// Whether a drawn card's being Ethereal changes what the board does: a hook of a model of yours read from its code tests the drawn card's
    /// Ethereal (Pagestorm's `card.Keywords.Contains(CardKeyword.Ethereal)`). A rule from what's asked, never a power's name.
    /// </summary>
    internal static bool AsksDrawnEthereal(IEnumerable<AbstractModel> models) =>
        models.Any(model => SimModels.Get(SimReaders.ModelName(model)) is ReadModel read && DrawAsksOf(read).Ethereal);

    /// <summary>What a read model's draw hooks ask of the card drawn (its type, its Ethereal, its tags), and whether one auto-plays or afflicts it.</summary>
    private sealed record DrawAsks(bool Type, bool Ethereal, IReadOnlyList<SimCardTag> Tags, bool AutoPlays, bool Afflicts);

    /// <summary>
    /// What a read model's draw hooks (Hook.AfterCardDrawn's two passes: AfterCardDrawnEarly, AfterCardDrawn) ask, read from its code once: each board read
    /// asks it of every power and relic of yours.
    /// </summary>
    private static DrawAsks DrawAsksOf(ReadModel read) => DrawAsksRead.GetOrAdd(read, static model =>
    {
        var hooks = new ModelSpec(model.Name, model.Spec.Kind, model.Spec.Hooks.Where(program => program.Hook is HookName.AfterCardDrawn or HookName.AfterCardDrawnEarly).ToList());
        var facts = hooks.Values().OfType<HookFactValue>().ToList();
        return new DrawAsks(facts.Any(fact => fact.Fact == HookFact.CardType), facts.Any(fact => fact.Fact == HookFact.CardEthereal),
            facts.Where(fact => fact.Fact == HookFact.CardTag).Select(fact => EnumNames.Parse<SimCardTag>(fact.Of!)).Distinct().ToList(), hooks.Steps().Any(step => step is AutoPlayDrawnStep),
            hooks.Steps().Any(step => step is AfflictDrawnCardStep));
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<ReadModel, DrawAsks> DrawAsksRead = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The tags of a drawn card a draw hook of a model of yours read from its code tests (decision #718: Hellraiser's `card.Tags.Contains(CardTag.Strike)`):
    /// what each draw profile keeps of its card's tags (SimDrawCard.Tags). A rule from what's asked, never a power's name.
    /// </summary>
    internal static List<SimCardTag> DrawnTagsAsked(IEnumerable<AbstractModel> models) =>
        models.Select(model => SimModels.Get(SimReaders.ModelName(model))).OfType<ReadModel>()
            .SelectMany(read => DrawAsksOf(read).Tags).Distinct().ToList();

    /// <summary>
    /// The cards a draw hook of a model of yours read from its code auto-plays as they're drawn (decision #718: AutoPlayDrawnStep, Hellraiser's), each such
    /// model by the tags its draw hooks test (empty: it tests none, so any card may be played): a card with one of them, or any card for an empty one, has
    /// its play from your hand built into its profile (SimDrawCard.Auto). Empty: none auto-plays drawn cards.
    /// </summary>
    internal static List<List<SimCardTag>> DrawnAutoPlays(IEnumerable<AbstractModel> models) =>
        models.Select(model => SimModels.Get(SimReaders.ModelName(model))).OfType<ReadModel>().Select(DrawAsksOf).Where(asks => asks.AutoPlays).Select(asks => asks.Tags.ToList()).ToList();

    /// <summary>
    /// A draw hook of a model of yours read from its code afflicts the cards drawn (decision #891: AfflictDrawnCardStep, Chains of Binding's), so each draw
    /// profile keeps whether its card has an affliction already (SimDrawCard.Afflicted: it refuses another).
    /// </summary>
    internal static bool AfflictsDrawnCards(IEnumerable<AbstractModel> models) =>
        models.Select(model => SimModels.Get(SimReaders.ModelName(model))).OfType<ReadModel>().Any(read => DrawAsksOf(read).Afflicts);

    /// <summary>The tags among <paramref name="asked"/> the card has (the game's CardTag by the simulator's name), null for none.</summary>
    private static List<SimCardTag>? TagsAmong(CardModel card, List<SimCardTag> asked)
    {
        List<SimCardTag>? tags = null;
        foreach (var tag in card.Tags)
            if (EnumNames.TryParse<SimCardTag>(tag.ToString(), out var simTag) && asked.Contains(simTag)) (tags ??= new List<SimCardTag>()).Add(simTag);
        return tags;
    }

    /// <summary>
    /// Whether the type of a card exhausted or discarded changes what the board does (decision #444): a hook of a model read from its code tests the type
    /// of the card its AfterCardExhausted or AfterCardDiscarded is told (Burning Sticks' first Skill exhausted). A rule from what's asked, never a relic's name.
    /// </summary>
    internal static bool AsksTakenType(IEnumerable<AbstractModel> models) => models.Any(model => AsksItsTakenType(SimReaders.ModelName(model)));

    /// <summary>
    /// The filtered takes of your hand's cards that would take <paramref name="card"/> (SimDrawCard.TakenBy, decision #189): each whose test lets it through,
    /// and beside one whose test can't be read on it its mark (SimDrawCard.TestUnread, decision #448); null for none.
    /// </summary>
    private static List<string>? TakenByOf(CardModel card, List<(string Key, Func<CardModel, bool, bool?> Takes)> takeFilters)
    {
        List<string>? keys = null;
        // One in no pile yet (what the board's models make, read as its class's profile) will be in a combat pile: a test of its pile isn't asked of it.
        var made = card.Pile == null;
        foreach (var (key, takes) in takeFilters)
            switch (takes(card, made))
            {
                case true: (keys ??= new List<string>()).Add(key); break;
                case null: (keys ??= new List<string>()).AddRange(new[] { key, SimDrawCard.TestUnread(key) }); break;
            }
        return keys;
    }

    /// <summary>Whether a model of the fight tests the type of a card exhausted or discarded (AsksTakenType): its powers' and its players' relics'.</summary>
    internal static bool TakenTypeAsked(ICombatState combat) =>
        AsksTakenType(combat.Creatures.SelectMany(creature => creature.Powers).Cast<AbstractModel>().Concat(combat.Players.SelectMany(fightPlayer => fightPlayer.Relics)));

    private static bool AsksItsTakenType(string name)
    {
        if (TakenTypeAskedBy.TryGetValue(name, out var asked)) return asked;
        if (SimModels.Get(name) is not { } model) return false;
        asked = model is ReadModel read && TakenHooks.Any(hook => read.Spec.Of(hook) is { } program
            && new ModelSpec(read.Name, read.Spec.Kind, new[] { program }).Values().Any(value => value is HookFactValue { Fact: HookFact.CardType }));
        TakenTypeAskedBy[name] = asked;
        return asked;
    }

    /// <summary>What each model's code asks (AsksItsTakenType), by its name once it has a model: its code is the same every fight.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> TakenTypeAskedBy = new(StringComparer.Ordinal);

    private static readonly HookName[] TakenHooks = { HookName.AfterCardExhausted, HookName.AfterCardDiscarded };

    /// <summary>The facts of a card a read hook can ask of the card it's given (a drawn card, in a draw hook).</summary>
    private static readonly HashSet<HookFact> CardFacts = new()
    {
        HookFact.CardType, HookFact.CardEthereal, HookFact.CardUpgradable, HookFact.CardAffliction, HookFact.CardTag, HookFact.CardEnergy, HookFact.CardIs,
        HookFact.CardGainsBlock, HookFact.CardEnchanted, HookFact.EnchantmentGainsBlock,
    };

    /// <summary>
    /// What a model read from its code asks of a drawn card in its draw hooks (AfterCardDrawn, AfterCardDrawnEarly) that the draw profile doesn't keep
    /// (decision #90), or null when the profile keeps all it asks: nothing (any card: a count), its being a Status (its type tested against Status, or a
    /// question to the fight's log counting the Statuses drawn: AsksDrawnStatus), its Ethereal (AsksDrawnEthereal), or a card's own hook's `card == this`
    /// (HookFact.EventIsThisCard: its class, SimDrawCard.Listens, decision #500: Void's). What a class's reading gives in
    /// place of a review by its name (DrawReactions, decision #281).
    /// </summary>
    internal static string? DrawnCardNotKept(ModelSpec spec)
    {
        var hooks = spec.Hooks.Where(program => program.Hook is HookName.AfterCardDrawn or HookName.AfterCardDrawnEarly).ToList();
        if (hooks.Count == 0) return null;
        var values = new ModelSpec(spec.Name, spec.Kind, hooks).Values().ToList();
        // Its type compared with Status (Iteration's card.Type == CardType.Status) is the profile's Status; any other use of its type isn't kept.
        static bool IsType(HookValue value) => value is HookFactValue { Fact: HookFact.CardType };
        static bool IsStatus(HookValue value) => value is HookConstant constant && constant.Value == (int)SimCardType.Status;
        var statusTests = values.OfType<HookMath>().Count(math => math.Operation is HookOperation.Equal or HookOperation.NotEqual
            && (IsType(math.Left) && IsStatus(math.Right) || IsStatus(math.Left) && IsType(math.Right)));
        var typesAsked = values.Count(IsType);
        if (typesAsked > statusTests) return "its type, other than whether it's a Status";
        var unkept = values.OfType<HookFactValue>().Where(fact => CardFacts.Contains(fact.Fact) && fact.Fact is not (HookFact.CardType or HookFact.CardEthereal or HookFact.CardTag)).Select(fact => fact.Fact.ToString()).Distinct().ToList();
        if (unkept.Count > 0) return string.Join(", ", unkept);
        var questions = values.OfType<HookHistory>().Where(history => history.Query.Kind == HistoryKind.CardDrawn && history.Query.CardType is not (SimCardType.None or SimCardType.Status)).ToList();
        return questions.Count > 0 ? "a question to the fight's log about the cards drawn of a type other than Status" : null;
    }

    /// <summary>
    /// Your draw and discard piles by profile (decision #90): what about each card matters if you draw it on this board, never
    /// their order (hidden; only the cards known to be on top would be: none yet). What matters: acting in hand at end of
    /// turn (always), exhausting as Ethereal (always), a Status or Ethereal when the board asks it (AsksDrawnStatus, AsksDrawnEthereal), the tags a draw hook
    /// of yours tests and the play of a card one auto-plays as it's drawn (DrawnTagsAsked, DrawnAutoPlays: Hellraiser's Strikes), and with Stampede or Simpleton the card itself (how it plays). Everything else is one plain profile.
    /// </summary>
    private static void FillDrawPile(SimPlayer player, Player me, ICombatState combat, BoardIds ids, IReadOnlyList<HistoryQuery> questions, bool pileAutoPlays)
    {
        try
        {
            // A drawn card's being a Status matters when something on the board asks it (Iteration's count of the Statuses drawn this turn).
            var drawListeners = me.Creature.Powers.Cast<AbstractModel>().Concat(me.Relics).Concat(PowersGivenFromHand(me)).ToList();
            var statusAsked = AsksDrawnStatus(questions, drawListeners);
            var etherealAsked = AsksDrawnEthereal(drawListeners);
            // The drawn card's tags a draw hook of yours tests, and the cards one auto-plays as they're drawn (decision #718: Hellraiser's Strikes).
            var tagsAsked = DrawnTagsAsked(drawListeners);
            var drawnAutoPlays = DrawnAutoPlays(drawListeners);
            var afflictsDrawn = AfflictsDrawnCards(drawListeners);
            var picks = player.AutoHand != null;
            // Simpleton on you, or given by a card in your hand (the Simpleton card, as the hand's read counts it: FillAutoPlays): its picks as this turn
            // ends take any playable card in your hand, one drawn after that card's play too (Simpleton+'s first pick playing a card that draws).
            var simpleton = picks && (player.Simpleton > 0 || GivenFromHand(me).Simpleton);
            // A card in your hand that acts on the cards it draws (decision #118): what it reads goes into the profile.
            var readers = PileType.Hand.GetPile(me).Cards.Select(card => DrawnCardReaderOf(card.GetType())).OfType<DrawnCardReader>().ToList();
            // A card in your hand that exhausts or discards others (decision #444), where a listener tests the type of the card it's told: a pick's ways
            // carry their cards' types (SimEngine.PickedCard), so each profile keeps its type.
            var takesOthers = PileType.Hand.GetPile(me).Cards.Any(card => Procs.Programs.CardEffects.ExhaustsOfOthers(card.GetType()).Count > 0 || Procs.Programs.CardEffects.Discards(card.GetType()).Count > 0);
            var takenTypeAsked = TakenTypeAsked(combat);
                        var readsType =readers.Any(drawnCardReader => drawnCardReader.What == DrawnCardReader.Reads.Type) || takesOthers && takenTypeAsked;
            var readsCost = readers.Any(drawnCardReader => drawnCardReader.What == DrawnCardReader.Reads.Cost);
            var autoByKey = new Dictionary<string, SimHandCard?>();
            // Something that auto-plays the top of your draw pile (Havoc, Cascade, The Devil in your hand; Lost Lute's power): how each
            // card plays from there goes into its profile, and which card it is.
            var handCards = PileType.Hand.GetPile(me).Cards;
            // A card in your hand that auto-plays cards of your piles (decision #360): each card where it takes from has its filters asked (AutoPlayedBy) and
            // its play from there built; one in your hand, its play from your hand.
            var sources = player.PileAutoPlays == null ? new List<PileAutoPlaySource>() : PileAutoPlaySources(me);
            var handSources = sources.Where(source => source.Read.Pile == SimPile.Hand).ToList();
            var topPlays = pileAutoPlays || handCards.Any(card => Procs.Programs.CardEffects.AutoPlaysFromDrawPile(card.GetType()) || card.GetType().Name == nameof(LostLute))
                           || me.Creature.Powers.Any(power => SimModels.Get(power.GetType().Name) is ReadModel { AutoPlaysFromDrawPile: true })
                           || sources.Any(source => source.Read.Pile is SimPile.Draw or SimPile.Discard);
            var upgradingSources = CardAutoPlaysUpgrading(handCards);
            var topUpgrades = handCards.Any(card => Procs.Programs.BoardCounts.AutoPlaysOf(card) is { Upgrade: true })
                              || sources.Any(source => source.Read.Pile is SimPile.Draw or SimPile.Discard && upgradingSources.Contains(source.Key));
            var exhaustPlays = sources.Any(source => source.Read.Pile == SimPile.Exhaust);
            var exhaustUpgrades = sources.Any(source => source.Read.Pile == SimPile.Exhaust && upgradingSources.Contains(source.Key));
            // A card of yours that upgrades every card of your hand, draw or discard pile (decision #363): each profile an upgrade could change gets its upgraded
            // one (SimDrawCard.UpgradedTo), read from the card's upgraded copy.
            var everyUpgraded = PilesYourCardsUpgrade(me);
            // A card of yours that upgrades random cards of your discard pile that can be upgraded (decision #683: Drain Power): the plain cards there that can
            // be are a profile of their own, and each one an upgrade could change gets its upgraded one, so the roll is followed as branches.
            var randomUpgraded = UpgradesRandomDiscardedCards(me);
            var fromPileByKey = new Dictionary<string, (SimHandCard? Plain, SimHandCard? Upgraded)>();
            var itselfByKey = new Dictionary<string, SimHandCard?>();
            // The filtered takes of the cards in your hand (decision #189): a card drawn or taken into your hand during a play counts for
            // the ones it would be taken by (Second Wind's non-Attacks, The Hermit's Curse).
            var takeFilters = handCards.SelectMany(TakeFiltersOf).ToList();
            // And of the ones that pick from a pile (Secret Weapon's Attacks): a card it can't take is never the same as one it can, so a replay's play finds none
            // left where the plays before it took them all.
            takeFilters.AddRange(handCards.DistinctBy(card => card.GetType()).Select(PileTakeFilterOf).OfType<(string, Func<CardModel, bool, bool?>)>());
            // And of the cards in your piles an auto-play may play from there, where they take every pile's cards (decision #889: Flak Cannon off the top of
            // your draw pile): the piles' cards are what it takes.
            if (topPlays || exhaustPlays)
                takeFilters.AddRange((topPlays ? PileType.Draw.GetPile(me).Cards.Concat(PileType.Discard.GetPile(me).Cards) : Enumerable.Empty<CardModel>())
                    .Concat(exhaustPlays ? PileType.Exhaust.GetPile(me).Cards : Enumerable.Empty<CardModel>())
                    .Where(card => Procs.Programs.CardEffects.TakesEveryPiles(card.GetType())).DistinctBy(card => card.GetType()).SelectMany(TakeFiltersOf));
            // A card in your hand that discards from it (Acrobatics, Survivor, Prepared): a Sly card's play as it's discarded matters (decision #441).
            var discardsFromHand = handCards.Any(card => Procs.Programs.CardEffects.Discards(card.GetType()).Count > 0);
            // A card in your hand that auto-plays cards of your exhaust pile (Eidolon, Knife Trap), that pile's cards followed one by one (decision #735): each
            // card carries what it is there once a take of your hand exhausts it (SimDrawCard.Exhausted), so the pile's list keeps up with its count.
            var exhaustSources = sources.Where(source => source.Read.Pile == SimPile.Exhaust).ToList();
            SimDrawCard Profile(CardModel card, bool exhausted = false, CardModel? original = null)
            {
                var profile = ProfileAsIs(card, exhausted, original);
                if (exhausted || exhaustSources.Count == 0) return profile;
                // One no auto-play of that pile lists is the one unlisted profile there, so cards that differ only in what they'd be there stay one profile,
                // and plain (no way of picking of their own); one that may be listed carries its exhausted profile, in its key too.
                if (AutoPlayedBy(card, exhaustSources) == null) return profile with { Exhausted = SimDrawCard.UnlistedExhausted };
                var once = ProfileAsIs(card, exhausted: true, original);
                return profile with { Key = profile.Key + "|exhausted " + once.Key, Exhausted = once };
            }
            SimDrawCard ProfileAsIs(CardModel card, bool exhausted, CardModel? original)
            {
                // Its keywords read once (CardModel.Keywords builds a new set each time: a profile asked it up to four times).
                var keywords = BoardReads.Keywords(card);
                var fading = IsFading(card, combat, keywords);
                var keywordFading = fading && EtherealOnlyFromKeywordPasses(card, combat) ? SimReaders.CostedFacts(card) with { Name = "" } : null;
                // Ethereal as it acts in hand (decision #508): it exhausts once it has acted, not with the hand's other Ethereal cards.
                var turnEnd = TurnEndOf(card) is { } inHand ? EtherealAsItActs(inHand, fading, keywordFading) : null;
                var status = statusAsked && card.Type == CardType.Status;
                var ethereal = etherealAsked && keywords.Contains(CardKeyword.Ethereal);
                var tags = tagsAsked.Count == 0 ? null : TagsAmong(card, tagsAsked);
                // A card a draw hook of yours auto-plays as it's drawn (decision #718): its play from your hand is built like a picked card's (decision #121).
                var autoPlayedWhenDrawn = drawnAutoPlays.Any(filter => filter.Count == 0 || filter.Any(tag => tags?.Contains(tag) == true));
                // What a card in your hand that auto-plays your piles' cards (decision #360) lets through: an Unplayable card a hand one lets through is followed
                // no further once drawn (its play isn't built: the hand's later auto-plays are unknown).
                var autoPlayedBy = AutoPlayedBy(card, sources);
                var unplayable = keywords.Contains(CardKeyword.Unplayable);
                var pickable = picks && (!unplayable && (simpleton || card.Type == CardType.Attack || handSources.Count > 0)
                                         || unplayable && handSources.Any(source => autoPlayedBy?.Contains(source.Key) == true || autoPlayedBy?.Contains(source.Key + "?") == true));
                // A Sly card plays itself as it's discarded from your hand (CardCmd.DiscardAndDraw): where a card in your hand discards from it, or discards
                // what it draws (Scrape: decision #700), it's Sly in its profile (even where costs aren't read) and its play from the discard pile is built, so
                // a pick that discards it, or the draw's discard, plays it (decision #441).
                var sly = (readsCost || discardsFromHand) && (Safe(() => BoardReads.Sly(card)));
                // I Am Invincible plays itself from the top of your draw pile as your turn ends (decision #657: CardCmd.AutoPlay of it, as a pile's card
                // plays): its play from there is built, its card what a listener's ShouldPlay asks (decision #476: Smoggy's Smog on its type).
                var actsFromTop = ActsFromTopOfDrawPile(card);
                var playsFromPile = topPlays || exhausted && exhaustPlays || sly || actsFromTop;
                // Its own hook plays it (decision #553: Howl from Beyond from your exhaust pile as your turn ends): its play of itself, wherever it is now.
                var playsItself = PlaysItself(card);
                // Its cost only where the card itself is kept (CardEnergyCost.GetResolved allocates).
                var cost = pickable || autoPlayedWhenDrawn || playsFromPile || playsItself ? card.EnergyCost.CostsX ? 999999999 : card.EnergyCost.GetResolved() : 0;
                // The card itself, with what its play from your hand keeps of its costs (decision #394: its cost before global modifiers, whether it costs
                // before any, and the facts the cost passes test), so copies that differ only there aren't one profile.
                var who = pickable || autoPlayedWhenDrawn || playsFromPile || playsItself
                    ? $"{card.GetType().Name}+{card.CurrentUpgradeLevel}/{card.Enchantment?.GetType().Name}/{cost}{(LocalStarCostOf(card) is { } stars ? "*" + stars : "")}"
                      + $"/{LocalCostOf(card)}/{CostsBeforeModifiersOf(card)}/{keywords.Contains(CardKeyword.Ethereal)}/{card.Affliction?.GetType().Name}"
                    : "";
                var perfectFit = SimReaders.OnTopWhenShuffled(card);
                // An Ethereal card's type where a listener tests the type of a card exhausted (decision #445): it exhausts as your turn ends once drawn.
                var type = readsType || fading && takenTypeAsked ? SimReaders.TypeOf(card) : SimCardType.None;
                bool? free = readsCost ? !card.EnergyCost.CostsX && card.EnergyCost.GetWithModifiers(CostModifiers.All) == 0 : null;
                // Its class where it has a model of its own (decision #500: a card read from its code), whose hooks ask whether the card drawn is theirs
                // (Void's energy as it's drawn, Cho Limbs' own cost), or whose hooks act for each copy wherever it is (decision #549: Make It So's return to
                // your hand, its copies followed through your piles); in its key 0 for none, the slot the energy a Void took had.
                var listens = SimModels.Get(card.GetType().Name) is { ListensAsACard: true } listener && (listener is not ReadModel read || read.AsksItsCard || read.FollowsCopies) ? card.GetType().Name : null;
                // What it costs once drawn, worked out in your hand as the state stands then (decision #381): its cost before global modifiers and the
                // facts the cost passes test (its type, Ethereal, affliction; its class only where it listens as it, a pass of its own asking card == this:
                // decision #540), so cards that cost alike stay one profile.
                var localCost = readsCost ? LocalCostOf(card) : null;
                var costed = localCost != null ? SimReaders.CostedFacts(card) with { Name = listens ?? "" } : null;
                // Its enchantment's class where it listens from its card's place (decision #725), as its hooks ask whether the card drawn is its own; one that only
                // rolls its card's cost as it's drawn (Slither's) only where its cost is read once drawn: Simpleton's pick reads its play's (Auto), Scrape its LocalCost.
                var enchantmentListens = SimReaders.EnchantmentListenerOf(card)?.Name is { } listening
                                         && (SimModels.Enchantment(listening) is not { OnlyRollsItsDrawnCost: true } || pickable && simpleton || localCost != null)
                    ? listening : null;
                // It acts when it's exhausted (Drum of Battle): its type goes with it, for an exhaust of a kind.
                var exhaustEnergy = CardEnergy.WhenExhausted(card);
                // A test that can't be read on it counts it for the take, marked (decision #448: a take of cards as they are doesn't know its cards then).
                var takenBy = takeFilters.Count == 0 ? null : TakenByOf(card, takeFilters);
                // Whether it keeps Retain through the hand's flush once in your hand (decision #709: SimPlayer.MayRetain; not read, it may), or would once
                // upgraded (SimPlayer.RetainIfUpgraded).
                bool retains;
                try { retains = BoardReads.Retains(card); }
                catch { retains = true; }
                var retainsUpgraded = !retains && RetainsOnceUpgraded(card);
                // A card Havoc exhausted unplayed still carries its ExhaustOnNextPlay there (decision #825): played from your exhaust pile, or not played, it's
                // exhausted again (its play's card ExhaustsSelf, SimReaders.Card), so it isn't one profile with a copy that doesn't.
                if (exhausted && playsFromPile && Safe(() => card.ExhaustOnNextPlay)) who += "/exhausts on its next play";
                var key =$"{who}|{turnEnd}|{fading}{(keywordFading == null ? "False" : "True~" + keywordFading.Type + "/" + keywordFading.Affliction)}{status}{ethereal}{(tags == null ? "" : string.Join(",", tags))}{autoPlayedWhenDrawn}|{(actsFromTop ? "acts from top" : "0")}|{perfectFit}|{type}|{free}{sly}{localCost}{(costed == null ? "" : "/" + costed.Type + "/" + costed.Ethereal + "/" + costed.Affliction)}|{exhaustEnergy}{(exhaustEnergy > 0 ? $"{SimReaders.TypeOf(card)}{CardEnergy.ExhaustTimesOf(card.GetType()).Times}{SimReaders.EnchantedReplays(card)}" : nameof(SimCardType.None))}|{listens ?? "0"}|{(takenBy == null ? "" : string.Join(",", takenBy))}{(autoPlayedBy == null ? "" : "|" + string.Join(",", autoPlayedBy))}{(enchantmentListens != null ? "|enchantment " + enchantmentListens : "")}{(retains ? "|retains" : "")}{(retainsUpgraded ? "|retains upgraded" : "")}";
                var afflicted = afflictsDrawn && card.Affliction != null;
                if (afflicted) key += "|afflicted";
                SimHandCard? auto = null;
                if ((pickable && !unplayable || autoPlayedWhenDrawn) && !autoByKey.TryGetValue(key, out auto))
                {
                    // How it plays once in your hand: as the adapter builds a hand card's auto-plays. A card in the draw pile counts as
                    // not in your hand there (its hand delta 0, no hand card): played once drawn, it's from your hand, so one less, and
                    // its plays are its own (each copy drawn takes them as its own: SimHandCard.CopyWithId).
                    var plays = AutoPlays(card, me, combat, ids);
                    var id = HandId(original ?? card);
                    // An upgraded copy plays as the card it stands for (its id in your hand).
                    if (original != null) foreach (var play in plays) if (play.HandCard == HandId(card)) play.HandCard = id;
                    // Nor does one in the discard or exhaust pile, a profile as good as any other of its key (decision #941).
                    if (card.Pile != null && card.Pile.Type != PileType.Hand) foreach (var play in plays) { play.HandDelta = -1; play.HandCard = id; }
                    // A card made into your hand (in no pile yet: decision #591) plays from there as itself, as a drawn one does (its hand delta already one).
                    else if (card.Pile == null && original?.Pile == null) foreach (var play in plays) play.HandCard = id;
                    auto = new SimHandCard { Id = id, Name = card.GetType().Name, IsAttack = card.Type == CardType.Attack, Cost = cost, LocalCost = LocalCostOf(card), LocalStarCost = LocalStarCostOf(card), CostsBeforeModifiers = CostsBeforeModifiersOf(card),
                        Card = SimReaders.CostedFacts(card), Plays = plays, AutoPlayedBy = autoPlayedBy };
                    autoByKey[key] = auto;
                }
                (SimHandCard? Plain, SimHandCard? Upgraded) fromPile = default;
                if (playsFromPile && !fromPileByKey.TryGetValue(key + (exhausted ? "|exhausted" : ""), out fromPile))
                {
                    fromPile = (FromPile(card, card, me, combat, ids), topUpgrades || exhausted && exhaustUpgrades ? UpgradedFromPile(card, me, combat, ids) : null);
                    fromPileByKey[key + (exhausted ? "|exhausted" : "")] = fromPile;
                }
                SimHandCard? itself = null;
                if (playsItself && !itselfByKey.TryGetValue(key, out itself))
                {
                    itself = PlaysItselfOf(card, me, combat, ids);
                    itselfByKey[key] = itself;
                }
                var drawCard = new SimDrawCard(key)
                {
                    FromPile = fromPile.Plain, FromPileUpgraded = fromPile.Upgraded, PlaysItself = itself,
                    Listens = listens,
                    Exhausting = exhaustEnergy > 0 ? new ExhaustingCard(HandCard: 0, exhaustEnergy, SimReaders.TypeOf(card), CardEnergy.ExhaustTimesOf(card.GetType()).Times, SimReaders.EnchantedReplays(card)) { Ethereal = fading && keywordFading == null, EtherealByPasses = keywordFading } : null,
                    TurnEnd = turnEnd, Fading = fading, KeywordFading = keywordFading, Status = status, Ethereal = ethereal, Tags = tags, Afflicted = afflicted,
                    Pickable = pickable, Auto = auto, ActsFromTop = actsFromTop, OnTopWhenShuffled = perfectFit, Type = type, Free = free, LocalCost = localCost, Costed = costed, Enchantment = enchantmentListens, Sly = sly, TakenBy = takenBy, AutoPlayedBy = autoPlayedBy,
                    Retains = retains, RetainsUpgraded = retainsUpgraded,
                };
                // One an upgrade could change (something about it is followed): an upgrade of its pile or its hand makes what it does unknown, unless its upgraded
                // profile is read (decision #363: a card of yours upgrades every card there).
                if (!Safe(() => card.IsUpgradable)) return drawCard;
                // Its Retain an upgrade of its pile follows on its own (SimDrawPile.WithUpgraded, decision #709): plain otherwise, it's still one no upgrade changes.
                if ((drawCard with { Retains = false, RetainsUpgraded = false }).Plain)
                {
                    if (!randomUpgraded || original != null) return drawCard;
                    // Plain, and it can be upgraded (decision #683): upgraded, it's its upgraded copy's profile (plain, where nothing about that is followed either).
                    try { return drawCard with { Key = key + "|plain upgradable", PlainUpgradable = true, UpgradedTo = Profile(SpireQoL.Cards.UpgradedCopy.Of(card), exhausted, original: card) }; }
                    catch { return drawCard with { Key = key + "|plain upgradable", PlainUpgradable = true }; }
                }
                drawCard = drawCard with { Key = key + "|upgradable", Upgradable = true };
                if (original != null || everyUpgraded == UpgradedPiles.None && !randomUpgraded) return drawCard;
                try
                {
                    var upgraded = Profile(SpireQoL.Cards.UpgradedCopy.Of(card), exhausted, original: card);
                    if (auto != null) auto.Upgraded = upgraded.Auto;
                    return drawCard with { UpgradedTo = upgraded, TurnEnd = drawCard.TurnEnd is { } acts ? acts with { Upgraded = upgraded.TurnEnd } : null };
                }
                catch { return drawCard; }
            }
            // Sized for every card of your piles and hand at once (a dictionary that grows copies itself each time).
            var profiles = new Dictionary<CardModel, SimDrawCard>(PileType.Draw.GetPile(me).Cards.Count + PileType.Discard.GetPile(me).Cards.Count + handCards.Count, ReferenceEqualityComparer.Instance);
            SimDrawCard Remembered(CardModel card)
            {
                var profile = Profile(card);
                profiles[card] = profile;
                return profile;
            }
            List<SimDrawGroup> Groups(IEnumerable<CardModel> cards) => cards.Select(Remembered).GroupBy(drawn => drawn.Key)
                .Select(sameProfile => new SimDrawGroup(sameProfile.First(), sameProfile.Count())).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
            // The cards known to be on top (placed there: decision #91), in order; the rest as a set.
            var known = SpireQoL.Combat.DrawPileMemory.KnownTop.Where(card => card.Pile?.Type == PileType.Draw && card.Owner == me).ToList();
            var discardPile = PileType.Discard.GetPile(me).Cards;
            var discard = Groups(discardPile);
            // The discard pile's copies followed through your piles in its order (decision #550: a pass over every copy tells them first to last), as you see it.
            var discardOrder = discardPile.Where(card => SimEngine.FollowsCopies(card.GetType().Name)).Select(card => profiles[card]).ToList();
            player.Draw = new SimDrawPile
            {
                Top = known.Select(Remembered).ToList(),
                Rest = Groups(PileType.Draw.GetPile(me).Cards.Where(card => !known.Contains(card))),
                Discard = discard,
                DiscardOrder = discardOrder.Count > 0 ? discardOrder : null,
            };
            // The cards in your hand too (decision #392): for a play that puts them into your draw pile (Reboot), and for where each goes once played from
            // your hand (OnPlayWrapper's result location): your discard pile, or the top of your draw pile where a listener sends it there (Rebound's,
            // Nostalgia's), so a shuffle or a draw later in the same simulation has it. A card that turns into another after its play (Mourning Blow's
            // Sadness: CardCmd.Transform before the move) lands as what it turns into. Each hand card's play, and its auto-plays, carry it.
            var played = new Dictionary<CardModel, SimDrawCard>(handCards.Count, ReferenceEqualityComparer.Instance);
            // And your exhaust pile's cards in its order, for a card in your hand that auto-plays cards from there (decision #360: Eidolon, Knife Trap),
            // with each hand card as it would land there once played (one that exhausts itself, Corruption's Skills).
            var exhaustListed = exhaustPlays && player.PileAutoPlays != null;
            var exhaustedPlayed = exhaustListed ? new Dictionary<CardModel, SimDrawCard>(handCards.Count, ReferenceEqualityComparer.Instance) : null;
            foreach (var card in handCards)
            {
                var landing = TurnsIntoAfterPlay(card) ?? card;
                var profile = Remembered(card);
                played[card] = ReferenceEquals(landing, card) ? profile : Profile(landing);
                if (exhaustedPlayed != null) exhaustedPlayed[card] = Profile(landing, exhausted: true);
            }
            if (player.AutoHand != null)
                foreach (var card in handCards)
                    if (player.AutoHand.Find(handCard => handCard.Id == HandId(card)) is { } picked)
                    {
                        var handProfile = played[card];
                        var exhaustProfile = exhaustedPlayed?.GetValueOrDefault(card);
                        foreach (var play in picked.Plays)
                            if (play.HandCard == picked.Id) { play.PileProfile = handProfile; play.ExhaustProfile = exhaustProfile; }
                        // Its upgraded plays as its upgraded profiles (decision #363), where they're read.
                        if (picked.Upgraded != null)
                            foreach (var play in picked.Upgraded.Plays)
                                if (play.HandCard == picked.Id) { play.PileProfile = handProfile.UpgradedTo; play.ExhaustProfile = exhaustProfile?.UpgradedTo; }
                    }
            var exhaustProfiles = EmptyProfiles;
            if (exhaustListed)
            {
                var exhaustCards = PileType.Exhaust.GetPile(me).Cards;
                var listedProfiles = new Dictionary<CardModel, SimDrawCard>(exhaustCards.Count, ReferenceEqualityComparer.Instance);
                // A card no auto-play of that pile lists is the one unlisted profile there, as one exhausted from your hand is (SimDrawCard.Exhausted), so a
                // copy held there (SimPlayer.Copies) is found in the list by what its own profile says it is there (TRACKER "kept twice").
                foreach (var card in exhaustCards)
                    listedProfiles[card] = AutoPlayedBy(card, exhaustSources) == null ? SimDrawCard.UnlistedExhausted : Profile(card, exhausted: true);
                // Each with its profile in your other piles where it's a followed copy or a card those plays may list (decision #746).
                player.ExhaustCards = new SimExhaustList(exhaustCards.Select(card => new SimExhaustedCard(listedProfiles[card])
                {
                    Pile = SimEngine.FollowsCopies(card.GetType().Name) || !ReferenceEquals(listedProfiles[card], SimDrawCard.UnlistedExhausted) ? profiles.GetValueOrDefault(card) ?? Profile(card) : null,
                }).ToList()) { Whole = true };
                exhaustProfiles = listedProfiles;
            }
            ids.DrawProfiles = profiles;
            ids.PlayedProfiles = played;
            ids.ExhaustedPlayedProfiles = exhaustedPlayed ?? EmptyProfiles;
            ids.ExhaustProfiles = exhaustProfiles;
            ids.ProfilesRead = true;
            // The copies of a card whose own hooks act wherever each copy is (decision #549: Make It So's return to your hand), followed through your piles:
            // the draw and discard piles hold them as their profiles; your hand's, exhaust pile's and play pile's are listed here, each as its profile.
            var followed = new List<SimFollowedCopy>();
            void Follow(IEnumerable<CardModel> cards, SimCopyPile pile)
            {
                foreach (var card in cards)
                    if (SimEngine.FollowsCopies(card.GetType().Name)) followed.Add(new SimFollowedCopy(profiles.GetValueOrDefault(card) ?? Profile(card), pile));
            }
            Follow(handCards, SimCopyPile.Hand);
            // Your exhaust pile's are cards of its list (decision #746), already there where it's read whole.
            if (!exhaustListed) Follow(PileType.Exhaust.GetPile(me).Cards, SimCopyPile.Exhaust);
            Follow(PileType.Play.GetPile(me).Cards, SimCopyPile.Play);
            player.HoldCopies(followed);
            // Cards something on this board makes into a draw pile (its code's MakeIntoDrawStep: Personal Hive's Dazed, Biiig Hug's Soot): their
            // profiles, from the game's own card, for a draw later in the same simulation.
            var made = new Dictionary<string, SimDrawCard>();
            // Each as it enters the fight (decision #739: a listener's AfterCardEnteredCombat afflicting it, Hex's Hexed), then as the board's monsters make
            // it on its generation where its creator's make runs that (decision #402).
            SimDrawCard Entered(CardModel card, bool generated = false, bool cloned = false)
            {
                var (entered, unread) = AsItEntersTheFight(card, me, combat, cloned);
                var profile = Profile(generated ? AsGenerated(entered, combat, me) : entered);
                return unread == null ? profile : profile with { Key = profile.Key + "|unread", Unread = unread };
            }
            void Made(string cardClass)
            {
                if (made.ContainsKey(cardClass)) return;
                try
                {
                    if (Procs.Programs.MadeCards.CanonicalOf(cardClass) is not { } card) return;
                    made[cardClass] = Entered(card);
                    // It listens from your piles once made (none of it there yet).
                    if (SimReaders.CardListenerOf(card) is { } listener) player.Cards = player.Cards.Add(listener, delta: 0);
                }
                catch { /* not built: a draw of it is unknown */ }
            }
            void MadeBy(AbstractModel model)
            {
                if (SimModels.Get(SimReaders.ModelName(model)) is ReadModel { CardsMadeIntoDraw: { Count: > 0 } cards }) foreach (var cardClass in cards) Made(cardClass);
                // And into your hand (decision #364: Withering Presence's Wither): what each does there as the turn ends.
                if (SimModels.Get(SimReaders.ModelName(model)) is { CardsMadeIntoHand: { Count: > 0 } intoHand })
                    foreach (var cardClass in intoHand)
                    {
                        // As the board's monsters make it on its generation (decision #402: Aeonglass gives a Wither the upgrades it has given).
                        if (made.ContainsKey(cardClass) || Procs.Programs.MadeCards.CanonicalOf(cardClass) is not { } canonical) continue;
                        try { made[cardClass] = Entered(canonical, generated: true); }
                        catch { Made(cardClass); }
                    }
            }
            // Your draw pile's: what an enemy's powers, your powers and your relics make into it.
            foreach (var creature in combat.Enemies.Append(me.Creature))
                foreach (var power in creature.Powers) MadeBy(power);
            foreach (var relic in me.Relics) MadeBy(relic);
            // The cards your hand's cards make into your hand: into a full one they go to your discard pile (CardEventAction.MadeCard), each class a play
            // makes (decision #727: Brighten Up's Sadness and Joy); and those they make into your discard or draw pile (decision #814: Overclock's Burn,
            // Severance's Souls), each class a make names.
            foreach (var maker in handCards)
                foreach (var cardClass in PileClassesOf(maker))
                {
                    if (made.ContainsKey(cardClass) || ModelDb.AllCards.FirstOrDefault(canonical => canonical.GetType().Name == cardClass) is not { } madeByPlay) continue;
                    try { made[cardClass] = Entered(madeByPlay); }
                    catch { /* not built: it isn't followed into the pile */ }
                }
            player.MadeCards = made.Count > 0 ? made : null;
            // The copy of itself each hand card's play makes into your discard or draw pile (decision #814: Anger's), as its clone enters the fight.
            Dictionary<CardModel, SimDrawCard>? cloned = null;
            foreach (var maker in handCards)
            {
                if (!Procs.Programs.MadeCards.Of(maker.GetType()).Any(make => make.Cloned && make.Pile is PileType.Discard or PileType.Draw)) continue;
                try { (cloned ??= new Dictionary<CardModel, SimDrawCard>(ReferenceEqualityComparer.Instance))[maker] = Entered((CardModel)maker.MutableClone(), cloned: true); }
                catch { /* not built: it goes there as a card not read */ }
            }
            ids.ClonedProfiles = cloned ?? EmptyProfiles;
        }
        catch
        {
            player.Draw = null; // unreadable: draws are only counted, as before
            player.Copies = null; // and the followed copies are each in no pile followed (SimEngine.PileCopies)
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, DrawnCardReader?> DrawnReaders = new();

    /// <summary>
    /// How a card acts on the cards its own draw gives (decision #118), read from its program (decision #182): a test of the result of
    /// its CardPileCmd.Draw on a later step. A loop going round while the drawn card is of a type, drawing again (Pillage: Attacks); its
    /// block only when the drawn card is of a type (Escape Plan: a Skill); a discard of the drawn cards its filter on their cost keeps
    /// (Scrape: those that cost energy). The draw profile carries what it reads while one is in your hand, and the play runs as a
    /// DrawnCardAction. Null for a card that doesn't act on what it draws. DrawScanTests (catalog tests) finds every card that uses what it
    /// draws, so a new one whose reaction isn't one of these is caught.
    /// </summary>
    internal static DrawnCardReader? DrawnCardReaderOf(Type cardType) => DrawnReaders.GetOrAdd(cardType, type =>
    {
        var program = Procs.Programs.CardPrograms.Of(type);
        static bool OnDrawn(Procs.Programs.ProgramValue value) => value.Parts().Any(part => part is Procs.Programs.ResultValue { Command: "CardPileCmd.Draw" });
        // A test that the drawn card is of a type (Type == T holding, or Type != T failing).
        static SimCardType? TypeTested(Procs.Programs.ProgramCondition? condition) => condition?.Literals
            .Where(literal => literal.Test is Procs.Programs.CompareValue { Left: Procs.Programs.QueryValue { Name: "Type" } tested, Right: Procs.Programs.ConstantValue } compare
                              && OnDrawn(tested) && (compare.Operator == Procs.Programs.Comparison.Equal) == literal.Holds
                              && compare.Operator is Procs.Programs.Comparison.Equal or Procs.Programs.Comparison.NotEqual)
            .Select(literal => (Procs.Programs.CompareValue)literal.Test).FirstOrDefault()
            is { Right: Procs.Programs.ConstantValue { Value: var cardType } } && EnumNames.TryParse<SimCardType>(((CardType)cardType).ToString(), out var simType) ? simType : null;
        foreach (var step in program.All())
        {
            switch (step)
            {
                case Procs.Programs.LoopStep loop when loop.While?.Literals.Any(literal => OnDrawn(literal.Test)) == true
                                                     && new Procs.Programs.ModelProgram("", loop.Body).Commands.Any(command => command.Command is { DeclaringType: "CardPileCmd", Name: "Draw" })
                                                     && TypeTested(loop.While) is { } again:
                    return new DrawnCardReader(DrawnCardReader.Reads.Type, $"draws again while the card it draws is a {again} and your hand has room", DrawsAgain: true, Counts: true)
                        { Type = again };
                case Procs.Programs.CommandStep { Command: { DeclaringType: "CreatureCmd", Name: "GainBlock" } } gain when TypeTested(gain.Condition) is { } blockIf:
                    return new DrawnCardReader(DrawnCardReader.Reads.Type, $"its block only when the card it draws is a {blockIf}") { Type = blockIf, BlockIf = true };
                case Procs.Programs.CommandStep { Command: { DeclaringType: "CardCmd", Name: "Discard" } } discard
                    when discard.Values.Count > 1 && Unstored(discard.Values[1]) is Procs.Programs.QueryValue { Name: "Where", Arguments: [var drawn, Procs.Programs.LambdaValue filter] } && OnDrawn(drawn)
                         && filter.Parts().Any(part => part is Procs.Programs.QueryValue { Name: "CostsX" or "GetWithModifiers" }):
                    return new DrawnCardReader(DrawnCardReader.Reads.Cost, "discards the cards it draws unless they cost 0 (an X cost counts as not 0)", Counts: true);
            }
        }
        return null;
    });

    private static Procs.Programs.ProgramValue Unstored(Procs.Programs.ProgramValue value) => value is Procs.Programs.StoredValue stored ? Unstored(stored.Value) : value;

    /// <summary>
    /// What a card reads about the cards it draws (DrawnCardReaderOf). DrawsAgain: how many it draws depends on them. Counts: its chance
    /// tab shows the most likely number (Attacks drawn, cards drawn that cost 0) with its chance, not just the chance its effect happens
    /// (decision #119).
    /// </summary>
    internal sealed record DrawnCardReader(DrawnCardReader.Reads What, string Note, bool DrawsAgain = false, bool Counts = false)
    {
        internal enum Reads { Type, Cost }

        /// <summary>The card type its reaction tests (Pillage: Attack; Escape Plan: Skill); None for a test of the cost.</summary>
        public SimCardType Type { get; init; }

        /// <summary>Its block only when the drawn card is of <see cref="Type"/> (Escape Plan).</summary>
        public bool BlockIf { get; init; }
    }

    /// <summary>
    /// Every game class that reacts to a card being drawn (AfterCardDrawn, AfterCardDrawnEarly) and isn't read from its code, reviewed for the
    /// draw profile (decision #90): what about the drawn card it reads, and how the simulator covers it. One read from its code is covered by what
    /// its reading asks of the drawn card (DrawnCardNotKept, decision #281). DrawScanTests (catalog tests) fails a class that's neither, so a new
    /// draw reaction can't merge cards the profile should keep apart.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> DrawReactions = new Dictionary<string, string>
    {
        ["MockRemoveDrawnCardsFromCombatPower"] = "the game's test mock: never in a real fight",
        ["MockAfterCardDrawnPower"] = "the game's test mock (v0.115.0): never in a real fight",
    };

    /// <summary>
    /// The piles a card of yours upgrades every card of when played or used (decision #363: CardCmd.Upgrade of each card of your hand, draw or discard pile,
    /// not random ones; the cards in your hand and the potions in your belt), read from their code: what the board reads each card's upgraded copy for.
    /// </summary>
    internal static UpgradedPiles PilesYourCardsUpgrade(Player me)
    {
        try
        {
            var models = Sts2State.Hand(me).Cast<AbstractModel>().Concat(me.Potions);
            return models.Aggregate(UpgradedPiles.None, (piles, model) => piles | PilesEveryCardUpgraded(model.GetType()));
        }
        catch { return UpgradedPiles.None; }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, UpgradedPiles> EveryCardUpgraded = new();

    /// <summary>
    /// Some card of yours in the fight (any pile, your hand included) or potion upgrades random cards of your discard pile among those that can be (decision
    /// #683: Drain Power's TakeRandom of the pile's IsUpgradable cards, UpgradeRollOf): the profiles split the pile's plain cards by whether they can be upgraded.
    /// </summary>
    internal static bool UpgradesRandomDiscardedCards(Player me)
    {
        try
        {
            var models = (me.PlayerCombatState?.AllCards ?? Enumerable.Empty<CardModel>()).Cast<AbstractModel>().Concat(me.Potions);
            return models.Select(model => model.GetType()).Distinct().Any(type => RandomDiscardUpgrades.GetOrAdd(type, modelType =>
            {
                var program = Procs.Programs.CardPrograms.Of(modelType);
                return program.All().OfType<Procs.Programs.CommandStep>().Any(command => command.Command.FullName == "CardCmd.Upgrade" && UpgradeRollOf(command, program) != null);
            }));
        }
        catch { return false; }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> RandomDiscardUpgrades = new();

    /// <summary>The piles a card's or potion's code upgrades every card of (UpgradeTargetOf's piles, not a roll's: UpgradesRandomCards).</summary>
    internal static UpgradedPiles PilesEveryCardUpgraded(Type type) => EveryCardUpgraded.GetOrAdd(type, modelType =>
    {
        var program = Procs.Programs.CardPrograms.Of(modelType);
        var piles = UpgradedPiles.None;
        foreach (var command in program.All().OfType<Procs.Programs.CommandStep>().Where(step => step.Command.FullName == "CardCmd.Upgrade"))
            if (UpgradeTargetOf(command, program) is { Target: UpgradeTarget.Piles, Piles: var upgraded } && !UpgradesRandomCards(command, program)) piles |= upgraded;
        return piles;
    });

    /// <summary>
    /// A card in your hand whose upgrade is read for what it does as the turn ends (decision #363): one acting in hand then whose upgraded copy does too
    /// (TurnEndCard.Upgraded), or an Ethereal one whose upgraded copy still is.
    /// </summary>
    private static bool UpgradeReadAtTurnEnd(CardModel card, ICombatState combat)
    {
        try
        {
            var copy = SpireQoL.Cards.UpgradedCopy.Of(card);
            if (TurnEndOf(card) != null && TurnEndOf(copy)?.Card != card.GetType().Name) return false;
            return !IsFading(card, combat) || BoardReads.Keywords(copy).Contains(CardKeyword.Ethereal);
        }
        catch { return false; }
    }

    /// <summary>The upgrades Dampen took off a card of its owner's, which its removal gives back (DampenPower.Data: decision #924); 0 for none, or no Dampen.</summary>
    private static int UpgradesTakenOff(Player me, CardModel card)
    {
        if (me.Creature.GetPower<DampenPower>() is not { } dampen || Sts2State.Private(dampen, ReflectedMembers.PowerData, fallback: null) is not { } data) return 0;
        return Sts2State.Private<object?>(data, SpireQoL.Sim.Models.DampenPower.Downgraded, fallback: null) is Dictionary<CardModel, int> levels ? levels.GetValueOrDefault(card) : 0;
    }

    /// <summary>
    /// The upgrade Dampen gives a hand card back changes nothing it does as the turn ends (SimPlayer.GiveBackRead, decision #924): it took none off it, or it doesn't act
    /// then, or it's Ethereal and still is upgraded once (not Apparition). One that acts in hand would do something else: none of the game's can be upgraded.
    /// </summary>
    private static bool GiveBackChangesNothing(CardModel card, Player me, ICombatState combat) =>
        UpgradesTakenOff(me, card) is var levels && (levels == 0 || TurnEndOf(card) == null && (!IsFading(card, combat) || levels == 1 && UpgradeReadAtTurnEnd(card, combat)));

    /// <summary>The card's turn-end action once upgraded (its upgraded copy's), or null where it can't be read or it can't be upgraded.</summary>
    private static TurnEndCard? UpgradedTurnEnd(CardModel card)
    {
        try { return SafeBool(() => card.IsUpgradable) ? TurnEndOf(SpireQoL.Cards.UpgradedCopy.Of(card)) : null; }
        catch { return null; }
    }

    /// <summary>
    /// A card as it comes out of its generation (CardPileCmd's add of a made card runs Hook.AfterCardGeneratedForCombat): each monster on the board
    /// whose hook changes nothing but the card (GenerationTouchesOnlyTheCard: Aeonglass.MatchWitherToUpgradeCount, a Wither's FakeUpgrade for each
    /// upgrade it gave) runs it on a copy of the canonical card. The canonical card itself when none does.
    /// </summary>
    private static CardModel AsGenerated(CardModel canonical, ICombatState combat, Player me)
    {
        CardModel? copy = null;
        foreach (var enemy in combat.Enemies)
        {
            if (enemy.Monster is not { } monster || !GenerationTouchesOnlyTheCard(monster.GetType())) continue;
            // A card already copied as it entered the fight (AsItEntersTheFight) is run on as it is.
            copy ??= canonical.IsCanonical ? canonical.ToMutable() : canonical;
            if (!monster.AfterCardGeneratedForCombat(copy, me).IsCompleted) return canonical; // it waits on something: not run here
        }
        return copy ?? canonical;
    }

    /// <summary>
    /// A made card as it enters the fight (decision #739): CardPileCmd.Add of a card in no pile into a combat pile runs Hook.AfterCardEnteredCombat
    /// before the make's AfterCardGeneratedForCombat, and a listener whose hook only afflicts the entering card (HookReader.EnteringAfflictionOf:
    /// Hex's Hexed, Galvanic's Galvanized, Vital Spark's Tainted) afflicts it where its tests of the card hold. Each such listener of the board, in the
    /// game's order, is asked of a copy of the card owned by <paramref name="me"/> and read as in the fight (CardUpgradePreviewType.Combat, the game's
    /// own way of reading a card in no pile with the fight's keyword passes): its tests read from its code, then CardCmd.Afflict's own (Hook.ShouldAfflict,
    /// the affliction's CanAfflict), and the copy afflicted (AfflictInternal at the affliction's own amount, so the player's card values aren't
    /// recalculated). The card's profile is then the copy's: Hex's keyword pass makes it Ethereal (Fading, KeywordFading), a Stampede pick of it plays
    /// it afflicted. The card itself where no listener afflicts it, so a board with none reads as before. <c>Unread</c>: a listener whose tests hold as
    /// far as they're read but asks something more (Smoggy's question to the fight's log), so what the card is isn't known.
    /// A listener whose hook changes nothing but the entering card another way (HookReader.ChangesTheEnteringCardOnly, decision #903: Ghost Seed's Ethereal on
    /// a Basic Strike or Defend, Sword Sage's replays on a Sovereign Blade) is run on the copy. A card's clone (<paramref name="cloned"/>) has what its
    /// original was given as it entered, and Sword Sage's own test passes a clone by: none runs on one.
    /// </summary>
    internal static (CardModel Card, string? Unread) AsItEntersTheFight(CardModel made, Player me, ICombatState combat, bool cloned = false)
    {
        CardModel? copy = null;
        string? unread = null;
        var changed = false;
        foreach (var listener in BoardReads.Listeners(combat))
        {
            var entering = HookReader.EnteringAfflictionOf(listener.GetType());
            var changesIt = !cloned && entering == null && HookReader.ChangesTheEnteringCardOnly(listener.GetType());
            if (entering == null && !changesIt) continue;
            if (copy == null)
            {
                copy = made.IsCanonical ? made.ToMutable() : (CardModel)made.MutableClone();
                copy.Owner = me;
                copy.UpgradePreviewType = CardUpgradePreviewType.Combat;
            }
            if (entering == null)
            {
                // Its own keywords, the set the hook changes: no listener asked, and the frame's kept answer (BoardReads.Keywords) isn't made before the change.
                var (keywords, replays) = (copy.GetKeywordsWithSources(KeywordSources.Local).Count, copy.BaseReplayCount);
                if (!listener.AfterCardEnteredCombat(copy).IsCompleted) unread ??= $"{listener.GetType().Name}'s change of a card made into the fight waits on something";
                changed |= copy.GetKeywordsWithSources(KeywordSources.Local).Count != keywords || copy.BaseReplayCount != replays;
                continue;
            }
            var holds = true;
            foreach (var test in entering.Tests)
            {
                bool? passes = test.Kind switch
                {
                    EnteringTestKind.NoAffliction => copy.Affliction == null,
                    EnteringTestKind.CardType => copy.Type.ToString() == test.CardType,
                    EnteringTestKind.OwnersCard => ListenersPlayer(listener) is { Known: true } owner ? owner.Player == me : null,
                    _ => null,
                };
                if (passes == null) { unread ??= $"{listener.GetType().Name}'s AfterCardEnteredCombat asks a card made into the fight about its owner, which isn't read"; holds = false; break; }
                if (passes != test.Holds) { holds = false; break; }
            }
            if (!holds) continue;
            if (entering.UnreadTests.Count > 0 || entering.Affliction.Length == 0)
            {
                unread ??= $"whether {listener.GetType().Name} afflicts a card made into the fight isn't read ({string.Join(", ", entering.UnreadTests)})";
                continue;
            }
            if (ModelDb.All.OfType<AfflictionModel>().FirstOrDefault(affliction => affliction.GetType().Name == entering.Affliction) is not { } canonical)
            {
                unread ??= $"{entering.Affliction}, which {listener.GetType().Name} afflicts a card made into the fight with, isn't found";
                continue;
            }
            // CardCmd.Afflict: a card already afflicted with a stackable one of its class only gains its amount, which nothing the simulation follows reads.
            var affliction = canonical.ToMutable();
            if (copy.Affliction != null || !Hook.ShouldAfflict(combat, copy, affliction) || !affliction.CanAfflict(copy)) continue;
            copy.AfflictInternal(affliction, affliction.Amount);
        }
        return (copy != null && (changed || copy.Affliction != null) ? copy : made, unread);
    }

    /// <summary>
    /// The affliction every card of <paramref name="me"/>'s made into the fight takes as it enters, whatever card it is (decision #740: SimPlayer.MadeAfflicted,
    /// for a made card whose profile isn't read): the first listener of the board, in the game's order, whose AfterCardEnteredCombat afflicts the entering card
    /// with tests that hold for any card of mine with none (its owner's, none yet: Hex's), its affliction one that limits no card (no CanAfflict,
    /// CanAfflictCardType or CanAfflictUnplayableCards of its own). None where none does, or where which card it is decides it (a type test, a test not read,
    /// an affliction that limits its cards), as before.
    /// </summary>
    internal static SimAffliction MadeAfflictionOf(Player me, ICombatState combat)
    {
        try
        {
            foreach (var listener in BoardReads.Listeners(combat))
            {
                if (HookReader.EnteringAfflictionOf(listener.GetType()) is not { } entering) continue;
                if (entering.UnreadTests.Count > 0 || entering.Affliction.Length == 0) return SimAffliction.None;
                var afflictsMine = true;
                foreach (var test in entering.Tests)
                    switch (test.Kind)
                    {
                        case EnteringTestKind.OwnersCard when ListenersPlayer(listener) is { Known: true } owner:
                            if ((owner.Player == me) != test.Holds) afflictsMine = false;
                            break;
                        // A made card has none as it enters, before this first listener that afflicts it.
                        case EnteringTestKind.NoAffliction:
                            if (!test.Holds) afflictsMine = false;
                            break;
                        default:
                            return SimAffliction.None;
                    }
                if (!afflictsMine) continue;
                const System.Reflection.BindingFlags declared = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
                if (ModelDb.All.OfType<AfflictionModel>().FirstOrDefault(affliction => affliction.GetType().Name == entering.Affliction)?.GetType() is not { } afflictionType
                    || afflictionType.GetMethods(declared).Any(method => method.Name is "CanAfflict" or "CanAfflictCardType" or "get_CanAfflictUnplayableCards")
                    || !EnumNames.TryParse<SimAffliction>(entering.Affliction, out var affliction) || affliction == SimAffliction.Other)
                    return SimAffliction.None;
                return affliction;
            }
        }
        catch { /* not read: as before */ }
        return SimAffliction.None;
    }

    /// <summary>
    /// The player a listener's base.Owner.Player is: a power's creature's (none for an enemy's), a relic's own. Not known for any other listener.
    /// </summary>
    private static (bool Known, Player? Player) ListenersPlayer(AbstractModel listener) => listener switch
    {
        PowerModel power => (true, power.Owner?.Player),
        RelicModel relic => (true, relic.Owner),
        _ => (false, null),
    };

    /// <summary>Read once a monster class, at load for every one (ReadFightCode, decision #635): the board read only looks the answer up.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> GenerationHooks = new();

    /// <summary>The monster class's answer is read (the tests: what the load read).</summary>
    internal static bool GenerationRead(Type monster) => GenerationHooks.ContainsKey(monster);

    /// <summary>
    /// The monster class overrides AfterCardGeneratedForCombat with code that calls no game command and stores nothing of its own (its own methods it
    /// calls too): it only changes the card it's given, which can then be run on a copy.
    /// </summary>
    internal static bool GenerationTouchesOnlyTheCard(Type monster) => GenerationHooks.GetOrAdd(monster, type =>
    {
        const System.Reflection.BindingFlags declared = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        if (type.GetMethod(nameof(AbstractModel.AfterCardGeneratedForCombat), declared) is not { } hook) return false;
        bool OnlyTheCard(System.Reflection.MethodInfo method, int depth)
        {
            if (depth > 2) return false;
            List<HarmonyLib.CodeInstruction> code;
            try { code = Diagnostics.GameCode.Instructions(method); }
            catch { return false; }
            foreach (var instruction in code)
            {
                if (instruction.opcode == System.Reflection.Emit.OpCodes.Stfld || instruction.opcode == System.Reflection.Emit.OpCodes.Stsfld) return false;
                if (instruction.operand is not System.Reflection.MethodInfo called) continue;
                if (called.DeclaringType?.Namespace == "MegaCrit.Sts2.Core.Commands") return false;
                if (called.DeclaringType == type && !OnlyTheCard(called, depth + 1)) return false;
            }
            return true;
        }
        return OnlyTheCard(hook, depth: 0);
    });

    /// <summary>
    /// A card that acts in hand at the end of your turn (SimEngine.ActsInHandAtTurnEnd: its OnTurnEndInHand read from its code), with its amount, this copy's
    /// own value its OnTurnEndInHand deals (decision #505: ReadModel.InHandValue, Bad Luck's HpLoss, Burn's Damage, a Wither's as Aeonglass made it, decision
    /// #506), 0 where it deals none (Regret's count, decision #503: its copy's own field, 0 at a decision); null otherwise.
    /// </summary>
    private static TurnEndCard? TurnEndOf(CardModel card)
    {
        if (!SimEngine.ActsInHandAtTurnEnd(card.GetType().Name)) return null;
        var amount = SimModels.Get(card.GetType().Name) is ReadModel { InHandValue: { } value } ? Sts2State.Var(card, value) : 0;
        return new TurnEndCard(card.GetType().Name, SafeCardTitle(card), amount) { Source = SimReaders.Card(card, energy: 0) };
    }

    /// <summary>
    /// A card acting in hand, Ethereal as it acts (decision #508: TurnEndCard.Ethereal, or EtherealByPasses for one Ethereal only through a keyword pass the
    /// simulator runs, by its facts), where it's fading (IsFading: an Ethereal card that acts in hand always exhausts once it has).
    /// </summary>
    private static TurnEndCard EtherealAsItActs(TurnEndCard turnEnd, bool fading, SimCard? byPasses) =>
        !fading ? turnEnd : byPasses != null ? turnEnd with { EtherealByPasses = byPasses } : turnEnd with { Ethereal = true };

    /// <summary>Which card in your hand a play is (SimPlay.HandCard, SimHandCard.Id): its object identity.</summary>
    public static int HandId(CardModel card) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(card) | 1;


    /// <summary>
    /// How <paramref name="played"/> plays when a card auto-plays it from one of your piles (SimDrawCard.FromPile): as an auto-play of a
    /// card that isn't in your hand (FromNoHand). <paramref name="pileCard"/> is the card in your pile (the same, or the one an upgraded
    /// copy stands for). No plays for an Unplayable card (it goes to the discard pile unplayed). Null when it can't be built. Where it goes
    /// after is its play's result location, worked out in the simulation (SimEngine.PlayFromPile).
    /// </summary>
    /// <remarks>
    /// A profile is shared by every card of its key, and the first card read with it may be in your hand (a card of yours only there, which a play sends
    /// to a pile, or a Sly card a discard plays): its play from the pile is still from no hand.
    /// </remarks>
    private static SimHandCard? FromPile(CardModel played, CardModel pileCard, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner = Who.You)
    {
        try
        {
            var plays = BoardReads.Keywords(played).Contains(CardKeyword.Unplayable) ? new List<SimPlay>() : AutoPlays(played, me, combat, ids, owner);
            foreach (var play in plays) FromNoHand(play);
            var cost = played.EnergyCost.CostsX ? 999999999 : played.EnergyCost.GetResolved();
            return new SimHandCard { Id = 0, Name = pileCard.GetType().Name, IsAttack = played.Type == CardType.Attack, Cost = cost, Plays = plays };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// A play of a card that isn't in your hand (decision #658): no hand card (SimPlay.HandCard, its card's SimCard.HandId: it takes no card out of your hand,
    /// grows no hand card's numbers, and leaves every card there to a pick), no hand delta, no Ethereal card leaving your hand, nothing it does in hand as
    /// your turn ends, and no pile it lands in as a hand card's play (SimEngine.PlayFromPile puts it where its play sends it). Built in your hand, the play
    /// had all of those as the card's own there.
    /// </summary>
    private static void FromNoHand(SimPlay play)
    {
        play.HandCard = 0;
        play.HandDelta = 0;
        play.TurnEndLeaving = null;
        play.FadingDelta = 0;
        play.KeywordFadingLeaves = null;
        play.PileProfile = null;
        play.ExhaustProfile = null;
        if (play.Card is { Card.HandId: not 0 } cardPlay) play.Card = cardPlay with { Card = cardPlay.Card with { HandId = 0 } };
        if (play.Upgraded is { Card.HandId: not 0 } upgraded) play.Upgraded = upgraded with { Card = upgraded.Card with { HandId = 0 } };
    }

    /// <summary>
    /// FromPile for the card upgraded first (The Devil+: CardCmd.Upgrade before each auto-play), from an upgraded copy made the way the
    /// game makes its upgrade previews (MutableClone, UpgradeInternal); the card itself when it can't be upgraded further (the game's
    /// upgrade does nothing then). Null when the copy can't be made or played.
    /// </summary>
    private static SimHandCard? UpgradedFromPile(CardModel card, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        if (!card.IsUpgradable) return FromPile(card, card, me, combat, ids);
        try
        {
            var copy = SpireQoL.Cards.UpgradedCopy.Of(card);
            return FromPile(copy, card, me, combat, ids);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// A hand card's auto-plays: one per hittable enemy for a card aimed at one (CardCmd.AutoPlay picks one at random),
    /// else one. A card that draws or makes cards plays too (its hits land; the simulator stops predicting later auto-plays,
    /// whose hand it changed). None when it aims at a teammate: a play not built.
    /// </summary>
    /// <remarks>
    /// With no enemy hittable as the board is read (Test Subject between its lives), the plays at the ones there: a card with no play at all is one that isn't
    /// built, unknown where it's picked, and the simulator finds no hittable enemy itself, so the card leaves the hand unplayed as the game's does
    /// (SimEngine.AtAnyTarget; decision #893).
    /// </remarks>
    private static List<SimPlay> AutoPlays(CardModel card, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner = Who.You)
    {
        // Aimed at a teammate of its owner's (decision #926): the game picks one at random (CardCmd.AutoPlay: a living player beside its owner), each its own play. None
        // built where teammates aren't simulated: unknown.
        if (card.TargetType == TargetType.AnyAlly) return OthersOf(me, owner, combat, ids).ConvertAll(other => AutoPlay(card, me, combat, ids, other.Id, owner));
        if (card.TargetType != TargetType.AnyEnemy) return new List<SimPlay> { AutoPlay(card, me, combat, ids, target: Who.None, owner) };
        var targets = ids.Where(entry => entry.Key.IsAlive && BoardReads.Hittable(entry.Key)).ToList();
        if (targets.Count == 0) targets = ids.ToList();
        return targets.Select(entry => AutoPlay(card, me, combat, ids, entry.Value, owner)).ToList();
    }

    private static SimPlay AutoPlay(CardModel card, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int target, int owner = Who.You)
    {
        var play = Play(card, me, combat, ids, target, owner);
        play.AutoPlay = true;
        if (play.Card != null) play.Card = play.Card with { AutoPlay = true };
        // It costs nothing (CardCmd.AutoPlay: no SpendResources, its ResourceInfo's EnergySpent and StarsSpent 0; decision #361): none of its energy or
        // stars is spent, and nothing that reacts to a spend hears of one.
        play.Before.RemoveAll(action => action is CardEventAction { Event: CardEvent.EnergySpent });
        play.Body.RemoveAll(action => action is CardEventAction { Event: CardEvent.StarsSpent, FirstPlayOnly: true });
        return play;
    }


    /// <summary>
    /// A card that plays itself from your draw pile's top as your turn ends (I Am Invincible's AfterAutoPostPlayPhaseEntered: AutoPlayFromDrawPile when it's
    /// the pile's first card, CardCmd.AutoPlay of it), read from its code (CardEffects.ActsFromTopOfDrawPile: decision #660): the simulator plays it as a
    /// pile's card plays (SimDrawCard.ActsFromTop, its FromPile: decision #657).
    /// </summary>
    internal static bool ActsFromTopOfDrawPile(CardModel card) => Procs.Programs.CardEffects.ActsFromTopOfDrawPile(card.GetType());

    /// <summary>The creature's Simpleton (it auto-plays your cheapest cards): beta only (decision #163); main has no Simpleton.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int SimpletonAmount(Creature creature) => creature.GetPower<SimpletonPower>()?.Amount ?? 0;

    internal static readonly Func<Creature, int>? SimpletonOf = BetaOnly.Gate<Func<Creature, int>>(SimpletonAmount);

    /// <summary>
    /// Teammates are simulated (the "Multiplayer predictions (experimental)" setting, read each frame).
    /// Off: none are, so every prediction is for you alone.
    /// </summary>
    internal static bool IncludeTeammates = true;

    /// <summary>Another living player in the fight: a simulated teammate (SimState.Teammates, in this order).</summary>
    internal static bool IsTeammate(Player player, Player me) => IncludeTeammates && player != me && player.Creature is { IsAlive: true } && player.PlayerCombatState != null;

    /// <summary>The simulated teammates, in player order (SimState.Teammates[k] is the k-th).</summary>
    public static List<Player> Teammates(Player me, ICombatState combat) => combat.Players.Where(player => IsTeammate(player, me)).ToList();

    /// <summary>
    /// The creature's place among <see cref="Teammates"/>, or -1: none of them. Read from the fight's allies by index, in the same order (the game's
    /// Players is its player creatures, which are its allies that are players, each read making two lists), so asking makes nothing.
    /// </summary>
    internal static int TeammateIndex(Creature creature, Player me, ICombatState combat)
    {
        var allies = combat.Allies;
        var index = 0;
        for (var i = 0; i < allies.Count; i++)
        {
            if (allies[i].Player is not { } player || !IsTeammate(player, me)) continue;
            if (ReferenceEquals(player.Creature, creature)) return index;
            index++;
        }
        return -1;
    }

    /// <summary>
    /// A player's state for the simulator: block, powers, relics, hand, orbs, Osty. The same for you and
    /// for each teammate (multiplayer), so a teammate is modelled exactly like you.
    /// </summary>
    private static void FillPlayer(SimPlayer player, Player me, ICombatState combat, Func<Creature, int?> idOf)
    {
        var creature = me.Creature;
        var pcs = me.PlayerCombatState!;
        var hand = Sts2State.Hand(me);
        player.Character = CharacterNameOf(me);
        player.Block = creature.Block;
        // every power and relic with the numbers its model keeps, and the turn's card plays (docs/SIMULATOR.md).
        player.Powers = SimReaders.Powers(creature, idOf);
        player.Relics = SimReaders.Relics(me);
        player.Fields = SimReaders.Fields(creature.Powers.Cast<AbstractModel>().Concat(me.Relics.Where(relic => !relic.IsMelted)), idOf);
        player.Cards = SimReaders.Cards(me);
        player.Turn = SimReaders.Turn(me, combat);

        player.HandCount = hand.Count;
        // The cards that keep Retain through the turn's end flush as the board stands (decision #707: CardModel.ShouldRetainThisTurn, Retain or a single
        // turn's, on beta and main), the most the flush leaves of the hand before the simulation adds any.
        player.MayRetain = hand.Count(card => BoardReads.Retains(card));
        // And the cards whose upgrade gives them Retain (decision #709: Dredge, Scrawl), which an upgrade of the hand makes ones that may.
        player.RetainIfUpgraded = hand.Count(RetainsOnceUpgraded);
        player.ExhaustPile = SafeInt(() => PileType.Exhaust.GetPile(me).Cards.Count);
        player.Energy = pcs.Energy;
        player.Arrows = SpireQoL.Procs.Fool.ArrowsAvailable(me);
        player.Fading = hand.Count(card => IsFading(card, combat));
        // Their types, where a listener tests the type of a card exhausted (decision #445: Burning Sticks copies an Ethereal Skill as your turn ends).
        if (TakenTypeAsked(combat)) player.FadingTypes = hand.Where(card => IsFading(card, combat)).Select(SimReaders.TypeOf).ToList();
        // A card of yours that upgrades every card in your hand (decision #363: Armaments+, Apotheosis): each card's upgraded copy is read here, so what an
        // upgrade changes of one acting as the turn ends is followed (its TurnEndCard.Upgraded); one an upgrade leaves Ethereal changes nothing then.
        var handUpgraded = PilesYourCardsUpgrade(me).HasFlag(UpgradedPiles.Hand);
        player.UpgradableAtTurnEnd = hand.Count(card => !SafeBool(() => !card.IsUpgradable) && (IsFading(card, combat) || TurnEndOf(card) != null)
            && !(handUpgraded && UpgradeReadAtTurnEnd(card, combat)));
        // Dampen's cards (decision #924): what the upgrades it gives back change of them as the turn ends.
        player.GiveBackRead = !me.Creature.HasPower<DampenPower>() ? 0 : hand.All(card => GiveBackChangesNothing(card, me, combat)) ? player.UpgradableAtTurnEnd : -1;
        player.ExhaustingInHand = hand.Where(card => CardEnergy.WhenExhausted(card) > 0)
            .Select(card => new ExhaustingCard(HandId(card), CardEnergy.WhenExhausted(card), SimReaders.TypeOf(card), CardEnergy.ExhaustTimesOf(card.GetType()).Times, SimReaders.EnchantedReplays(card))
            {
                Ethereal = IsFading(card, combat) && !EtherealOnlyFromKeywordPasses(card, combat),
                EtherealByPasses = IsFading(card, combat) && EtherealOnlyFromKeywordPasses(card, combat) ? SimReaders.CostedFacts(card) with { Name = "" } : null,
            }).ToList();
        // The cards Ethereal only through a keyword pass the simulator runs (decision #481: Hex's on its owner's Hexed cards), by their facts: the pass is
        // asked again as the turn ends, so their Ethereal goes with Hex as its caster dies (HexPower.AfterDeath).
        var keywordFading = hand.Where(card => IsFading(card, combat) && EtherealOnlyFromKeywordPasses(card, combat)).Select(card => SimReaders.CostedFacts(card) with { Name = "" }).ToList();
        if (keywordFading.Count > 0) player.KeywordFading = keywordFading;
        // What a card made into the fight takes as it enters whatever card it is (decision #740: Hex's Hexed), for a made card whose profile isn't read.
        player.MadeAfflicted = MadeAfflictionOf(me, combat);
        // Cards that act in hand at the end of the turn (the simulator's list): their Damage or HpLoss as the card shows it.
        foreach (var card in hand)
            if (TurnEndOf(card) is { } turnEnd)
            {
                // Ethereal as it acts (decision #508): it exhausts once it has acted, not with the hand's other Ethereal cards.
                var fading = IsFading(card, combat);
                var byPasses = fading && EtherealOnlyFromKeywordPasses(card, combat) ? SimReaders.CostedFacts(card) with { Name = "" } : null;
                turnEnd = EtherealAsItActs(turnEnd, fading, byPasses);
                player.TurnEndCards.Add(handUpgraded && UpgradedTurnEnd(card) is { } upgraded ? turnEnd with { Upgraded = EtherealAsItActs(upgraded, fading, byPasses) } : turnEnd);
            }

        // Focus and Thunder are in their powers (read from their code: ModifyOrbValue, AfterOrbEvoked); Gold-Plated Cables in its relic.
        player.OrbCapacity = pcs.OrbQueue.Capacity;
        player.SlotOnFirstChannel = SafeInt(() => me.Character.BaseOrbSlotCount) == 0;
        foreach (var orb in pcs.OrbQueue.Orbs) player.Orbs.Add(ToSim(orb));

        // Their pets, each a creature with its own powers (Die For You, Wuppy's Loyalty: read from their code), listening at its place.
        var osty = me.Osty;
        player.OstyHp = osty != null && osty.IsAlive ? osty.CurrentHp : 0;
        if (osty != null) player.OstyMaxHp = osty.MaxHp;
        player.OstyShields = osty != null;
        if (osty != null) player.OstyPowers = SimReaders.Powers(osty, idOf);
        if (me.Creature.Pets.FirstOrDefault(pet => PetKindOf(me, pet) == PetKind.Wuppy) is { } wuppy)
        {
            player.WuppyHp = wuppy.IsAlive ? wuppy.CurrentHp : 0;
            player.WuppyPowers = SimReaders.Powers(wuppy, idOf);
        }
    }

    /// <summary>
    /// Why the simulator can't follow a power on a pet it keeps (TRACKER §22 "Pets, the rest"), or null: one that keeps numbers of its own (a read
    /// model's own fields or its copies, a hand-written one's own data), which SimEngine.FieldsOf keeps for players and enemies but not pets. Neither
    /// pet power the game gives (Die For You, Wuppy's Loyalty) keeps any.
    /// </summary>
    internal static string? PetPowerUnread(PowerModel power)
    {
        var name = SimReaders.ModelName(power);
        var keeps = SimModels.Get(name) switch
        {
            ReadModel read => read.HasCopies || read.OwnFields.Count > 0,
            { OwnData.Count: > 0 } => true,
            _ => false,
        };
        return keeps ? $"{name} on a pet keeps numbers of its own, which the simulator doesn't keep for a pet" : null;
    }

    /// <summary>
    /// Which of the pets the simulator keeps a player's pet is (null: none of them): their Osty (Player.Osty), or the Wuppy relic's (its monster,
    /// MegaCrit.Sts2.Core.Models.Monsters.Wuppy, v0.113.0).
    /// </summary>
    internal static PetKind? PetKindOf(Player owner, Creature pet) =>
        pet == owner.Osty ? PetKind.Osty : pet.Monster?.GetType().Name == nameof(MegaCrit.Sts2.Core.Models.Monsters.Wuppy) ? PetKind.Wuppy : null;

    /// <summary>
    /// An enemy's attack hits on a player, through the game's damage math with that player as the target
    /// (their Vulnerable, Intangible, Tank...), as AttackIntent.GetSingleDamage does for you. Null if the
    /// intent can't be read.
    /// </summary>
    private static List<int>? HitsOn(Creature creature, Creature target, Player me, ICombatState combat)
    {
        try
        {
            var hits = new List<int>();
            foreach (var attack in creature.Monster!.NextMove.Intents.OfType<AttackIntent>())
            {
                if (attack.DamageCalc == null) return null;
                var damage = Hook.ModifyDamage(me.RunState, combat, target, creature, attack.DamageCalc(), MegaCrit.Sts2.Core.ValueProps.ValueProp.Move, null, null,
                    ModifyDamageHookType.All, CardPreviewMode.None, out _);
                var perHit = Math.Max(0, (int)damage);
                for (var i = 0; i < Math.Max(1, attack.Repeats); i++) hits.Add(perHit);
            }
            return hits;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// A card Ethereal (CardModel.Keywords) only through a keyword pass the simulator runs (decision #481): not Ethereal of its own (its own or Music Box's,
    /// KeywordSources.Local), and no hook listener whose TryModifyKeywordsInCombat the simulator doesn't run makes it Ethereal (asked of that listener's own
    /// pass, as Hook.ModifyKeywordsInCombat asks it). Such a card's Ethereal is the simulation's to ask again (SimEngine.KeywordAdded: Hex's Hexed cards).
    /// </summary>
    internal static bool EtherealOnlyFromKeywordPasses(CardModel card, ICombatState combat)
    {
        try
        {
            var local = card.GetKeywordsWithSources(KeywordSources.Local);
            if (local.Contains(CardKeyword.Ethereal)) return false;
            foreach (var model in BoardReads.Listeners(combat))
            {
                var type = model.GetType();
                if (!KeywordPassOf(type) || SimModels.Get(type.Name) is { } simModel && simModel.Overrides(nameof(SimModel.TryModifyKeywordsInCombat))) continue;
                var keywords = new HashSet<CardKeyword>(local);
                model.TryModifyKeywordsInCombat(card, keywords);
                if (keywords.Contains(CardKeyword.Ethereal)) return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> KeywordPasses = new();

    /// <summary>
    /// The card doesn't keep Retain and its upgrade gives it Retain (decision #709): its class's OnUpgrade adds the keyword (Dredge's, Scrawl's
    /// AddKeyword(CardKeyword.Retain)), read by upgrading a copy of the card (UpgradedCopy: the game's own UpgradeInternal) once per class, the first time a
    /// card of it without Retain is asked.
    /// </summary>
    internal static bool RetainsOnceUpgraded(CardModel card)
    {
        try
        {
            // Its class's answer first, where it's known to be no: most cards', which asks nothing of the card.
            var known = UpgradeRetains.TryGetValue(card.GetType(), out var retains);
            if (known && !retains || !card.IsUpgradable || BoardReads.Retains(card)) return false;
            return known ? retains : UpgradeRetains[card.GetType()] = BoardReads.Keywords(SpireQoL.Cards.UpgradedCopy.Of(card)).Contains(CardKeyword.Retain);
        }
        // Not read: an upgrade of the hand may give it Retain, as far as the simulation knows.
        catch { return true; }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> UpgradeRetains = new();

    /// <summary>A class overrides TryModifyKeywordsInCombat (its own or a base class's below AbstractModel).</summary>
    internal static bool KeywordPassOf(Type type) => KeywordPasses.GetOrAdd(type, modelType =>
        modelType.GetMethod(nameof(AbstractModel.TryModifyKeywordsInCombat), System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance) is { } method
        && method.DeclaringType != typeof(AbstractModel));

    private static bool IsFading(CardModel card, ICombatState combat)
    {
        try
        {
            return IsFading(card, combat, BoardReads.Keywords(card));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>As IsFading, with the card's keywords read already.</summary>
    private static bool IsFading(CardModel card, ICombatState combat, IReadOnlySet<CardKeyword> keywords)
    {
        try
        {
            return keywords.Contains(CardKeyword.Ethereal) && (card.HasTurnEndInHandEffect || Hook.ShouldEtherealTrigger(combat, card));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>An orb's kind to the simulator: the game's orb class's (HookReader.OrbKindOf, as its code is read); another mod's is Unknown.</summary>
    internal static OrbKind KindOf(OrbModel orb) =>
        orb.GetType() is { Namespace: "MegaCrit.Sts2.Core.Models.Orbs" } type && HookReader.OrbKindOf(type.Name) is { } kind ? kind : OrbKind.Unknown;

    /// <summary>
    /// An orb as the simulator keeps it (decision #214): its values as the game shows them (PassiveVal, EvokeVal through the game's pipeline) and
    /// the fields its code reads and stores (Glass's _passiveVal), each named by its class's code (ModelSpec.Starts, but a value's own).
    /// </summary>
    private static SimOrb ToSim(OrbModel orb)
    {
        var kind = KindOf(orb);
        var sim = new SimOrb { Kind = kind, Passive = (int)orb.PassiveVal, Evoke = (int)orb.EvokeVal };
        if (SimModels.Orb(kind)?.Spec is { Starts: { } starts } spec)
            foreach (var (field, start) in starts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                if (spec.OrbAliases?.ContainsKey(field) != true) sim.Fields = sim.Fields.With(field, (int)Sts2State.Private(orb, field, fallback: start));
        return sim;
    }

    // ------------------------------------------------------------------ card plays

    /// <summary>
    /// The card's block through the game's block math. gainer: who gets it (you by default; a targeted teammate for
    /// Lift); calcTarget: the target a calculated value is worked out on (Mimic, Demonic Shield aimed at a teammate).
    /// </summary>
    public static int CardBlock(CardModel card, ICombatState combat, Player me, Creature? gainer = null, Creature? calcTarget = null)
    {
        try
        {
            decimal raw;
            if (card.DynamicVars.TryGetValue(ValueKeys.CalculatedBlock, out var dynamicVar) && dynamicVar is CalculatedVar calc) raw = calc.Calculate(calcTarget);
            else if (card.DynamicVars.TryGetValue(ValueKeys.Block, out var otherDynamicVar)) raw = otherDynamicVar.BaseValue;
            else return 0;
            if (raw <= 0) return 0;
            return Math.Max(0, (int)Hook.ModifyBlock(combat, gainer ?? me.Creature, raw, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move, card, null, out _));
        }
        catch
        {
            return 0;
        }
    }

    private static int SafeInt(Func<int> read)
    {
        try { return read(); } catch { return 0; }
    }

    private static int SafeInt(Func<int> read, int fallback)
    {
        try { return read(); } catch { return fallback; }
    }

    /// <summary>Each monster's move rules as last read, by the move on screen and its moves so far (read again only when either changes).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MegaCrit.Sts2.Core.Models.MonsterModel, Tuple<string, int, SimMoveRules?>> MoveRulesRead = new();

    /// <summary>An enemy's move rules (decision #307: IntentReader.Rules), or null where they can't be read.</summary>
    private static SimMoveRules? MoveRulesOf(Creature creature)
    {
        try
        {
            if (creature.Monster is not { MoveStateMachine: { } machine } monster) return null;
            var (current, moves) = (monster.NextMove.Id, machine.StateLog.Count);
            if (MoveRulesRead.TryGetValue(monster, out var kept) && kept.Item1 == current && kept.Item2 == moves) return kept.Item3;
            var rules = IntentReader.Rules(creature);
            MoveRulesRead.AddOrUpdate(monster, Tuple.Create(current, moves, rules));
            return rules;
        }
        catch { return null; }
    }

    private static bool SafeBool(Func<bool> read)
    {
        try { return read(); } catch { return false; }
    }

    private static string SafeCardTitle(CardModel card)
    {
        try { return card.Title; } catch { return card.GetType().Name; }
    }
}
