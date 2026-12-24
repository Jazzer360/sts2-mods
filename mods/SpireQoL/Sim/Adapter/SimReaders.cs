using System.Reflection;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// Reads the game into the simulator's inputs (docs/SIMULATOR.md "The adapter"): creatures' powers and players' relics
/// with the numbers each model keeps, players' turn counters, cards, and the captured terms of every damage or block source
/// the simulator doesn't model. State only: the rules are the models'.
/// </summary>
public static class SimReaders
{
    // ------------------------------------------------------------------ creatures

    /// <summary>
    /// A creature's powers, in order, each with the Data its model keeps. Every power goes in (a model reads others by name:
    /// Vulnerable reads Debilitate); unmodelled ones are only names and amounts.
    /// </summary>
    public static PowerSet Powers(Creature creature, Func<Creature, int?> idOf)
    {
        var set = PowerSet.Empty;
        foreach (var power in creature.Powers)
        {
            // A temporary power (Cho Barbs' Thorns, Flex's Strength) is itself, beside the stat it gave (already in the owner's Thorns or Strength):
            // its own AfterSideTurnEnd takes that back (decisions #400, #560).
            var name = power.GetType().Name;
            // Sic 'Em is one instance per applier (InstancedPerApplier): only yours summons for your Osty's hits. A teammate's reacts to their
            // Osty, whose hits aren't part of your turn's simulation, and would otherwise be read as yours.
            if (name == nameof(SicEmPower) && (power.Applier is not { } sicEmApplier || idOf(sicEmApplier) != Who.You)) continue;
            var (readName, amount, data) = Read(power, name, idOf);
            var id = new PowerId(readName);
            // A read model's copies (Tag Team's, decision #461; Impaled's, one per applier: decision #477) are each its own (Fields: "Name@id"); the
            // power's entry holds their amounts together.
            set = set.Has(id) ? set.With(id, set[id] + amount, data) : set.With(id, amount, data);
        }
        return set;
    }

    /// <summary>
    /// One power as the simulator reads it: its name, its amount and the Data its model keeps (a flag, a count, a creature). The board probe hashes the
    /// same read (decision #130), so a change in what's read here is a change it sees. A read model's own state (Impaled's arrows and hit counter, each
    /// copy's: decision #477) is its fields' (Fields).
    /// </summary>
    internal static (string Name, int Amount, int Data) Read(PowerModel power, string name, Func<Creature, int?> idOf)
    {
        int amount = power.Amount, data = 0;
        // A power read from its code that asks who applied it (base.Applier: Constrict's AfterDeath) keeps its applier as its Data (decision #195).
        if (SimModels.Get(name) is ReadModel { UsesApplier: true }) data = DataCreature.Of(power.Applier is { } applier ? idOf(applier) : null);
        return (name, amount, data);
    }

    /// <summary>
    /// The values of every relic and power of these creatures and players (their DynamicVars) for SimState.Vars: "id:Name:Var",
    /// and its name as the game shows it (SimState.Titles),
    /// with a BlockVar's or DamageVar's props as "id:Name:Var.Props". An instanced power's copies (each Monologue played) each
    /// have their own values: "id:Name:Var" is the last copy's, "id:Name:Var.Total" the sum over them (SimEngine.VarTotal).
    /// Called once for each of a creature's powers, so the totals count each copy once.
    /// </summary>
    public static void AddVars(SimState state, int id, AbstractModel model)
    {
        var vars = state.Vars;
        var name = ModelName(model);
        try { state.Titles[$"{id}:{name}"] = Combat.TurnEndModel.SafeTitle(model); } catch { /* no title: its class name */ }
        try
        {
            var dv0 = model switch { RelicModel relic => relic.DynamicVars, PowerModel power => power.DynamicVars, _ => null };
            if (dv0 == null) return;
            var instanced = model is PowerModel { InstanceType: MegaCrit.Sts2.Core.Entities.Powers.PowerInstanceType.Instanced };
            foreach (var (key, dynamicVar) in dv0)
            {
                vars[$"{id}:{name}:{key}"] = dynamicVar.IntValue;
                if (dynamicVar.BaseValue != dynamicVar.IntValue) state.Fractions[$"{id}:{name}:{key}"] = dynamicVar.BaseValue;
                if (instanced)
                {
                    var totalKey = $"{id}:{name}:{key}{SimEngine.TotalSuffix}";
                    vars[totalKey] = vars.GetValueOrDefault(totalKey) + dynamicVar.IntValue;
                }
                if (dynamicVar is MegaCrit.Sts2.Core.Localization.DynamicVars.BlockVar blockVar) vars[$"{id}:{name}:{key}.Props"] = (int)blockVar.Props;
                else if (dynamicVar is MegaCrit.Sts2.Core.Localization.DynamicVars.DamageVar damageVar) vars[$"{id}:{name}:{key}.Props"] = (int)damageVar.Props;
            }
        }
        catch
        {
            // no values readable: the models' fallbacks
        }
    }

    /// <summary>A player's relics in relic order (melted ones don't listen), each with the numbers its model keeps.</summary>
    public static RelicSet Relics(Player player)
    {
        var set = RelicSet.Empty;
        foreach (var relic in player.Relics)
        {
            if (relic.IsMelted) continue;
            var name = relic.GetType().Name;
            var amount = Math.Max(0, relic.DisplayAmount);
            var data = Features.RelicCountersFeature.IsArmed(relic) ? (int)RelicUse.Armed : 0;
            set = set.With(new RelicId(name), amount, data);
        }
        return set;
    }

    /// <summary>
    /// The cards in a player's piles that listen for a hook the simulator models (SimPlayer.Cards), in the game's listener order
    /// (every pile, hand first: PlayerCombatState.AllCards), with how many copies.
    /// </summary>
    public static CardSet Cards(Player player)
    {
        var set = CardSet.Empty;
        foreach (var card in player.PlayerCombatState?.AllCards ?? Enumerable.Empty<CardModel>())
        {
            if (CardListenerOf(card) is { } listener) set = set.Add(listener, delta: 1);
            // Its enchantment right after it (CombatState.IterateHookListeners: the card, its affliction, its enchantment), where it listens (decision #725).
            if (EnchantmentListenerOf(card) is { } enchantment) set = set.Add(enchantment, delta: 1);
        }
        return set;
    }

    /// <summary>
    /// The name a card's enchantment listens by from its card's place (decision #725: Slither's AfterCardDrawn, ReadModel.ListensAsAnEnchantment), among its
    /// owner's piles' listeners (SimPlayer.Cards); null for none. One whose class read whole at the reviewed builds and doesn't now, and overrides a hook the
    /// engine runs an enchantment's program on as a listener (HookReader.EnchantmentListens), listens too: a simulation with it is unknown (SimModels.UnreadReason).
    /// </summary>
    public static CardId? EnchantmentListenerOf(CardModel card)
    {
        if (card.Enchantment is not { } enchantment) return null;
        var name = enchantment.GetType().Name;
        if (SimModels.Enchantment(name) is { ListensAsAnEnchantment: true }) return new CardId(name);
        return SimModels.UnreadReason(name) != null && HookReader.EnchantmentListens.Any(hook =>
            enchantment.GetType().GetMethod(hook, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly) != null) ? new CardId(name) : null;
    }

    /// <summary>
    /// The card model a card listens as: its class's (a CardListener named after it, or its class read from its code: decision #500, Void's); null for a
    /// card with none. A card class read whole at the reviewed builds that isn't now listens too: a simulation with it is unknown (SimModels.UnreadReason).
    /// </summary>
    public static CardId? CardListenerOf(CardModel card)
    {
        var name = card.GetType().Name;
        return SimModels.Get(name) is { ListensAsACard: true } || SimModels.UnreadReason(name) != null ? new CardId(name) : null;
    }

    /// <summary>
    /// A player's turn counters (SimPlayer.Turn) from the combat history: card plays started and finished this turn (all, by
    /// type, by tag).
    /// </summary>
    public static NamedCounts Turn(Player player, ICombatState combat)
    {
        var counts = NamedCounts.Empty;
        try
        {
            var history = CombatManager.Instance.History;
            foreach (var cardPlayStartedEntry in history.CardPlaysStarted)
            {
                if (!cardPlayStartedEntry.HappenedThisTurn(combat) || cardPlayStartedEntry.CardPlay.Player != player) continue;
                counts = SimKeys.CountPlay(counts, PlayStage.Started, TypeOf(cardPlayStartedEntry.CardPlay.Card), TagsOf(cardPlayStartedEntry.CardPlay.Card));
            }
            foreach (var cardPlayFinishedEntry in history.CardPlaysFinished)
            {
                if (!cardPlayFinishedEntry.HappenedThisTurn(combat) || cardPlayFinishedEntry.CardPlay.Player != player) continue;
                counts = SimKeys.CountPlay(counts, PlayStage.Finished, TypeOf(cardPlayFinishedEntry.CardPlay.Card), TagsOf(cardPlayFinishedEntry.CardPlay.Card));
            }
            // Where they last lost all their melodies this turn (beta, v0.115.0: decision #759); main has no melodies to lose.
            if (MelodiesLostOf != null) counts = MelodiesLostOf(player, combat, counts);
        }
        catch
        {
            // history unavailable: no counters
        }
        return counts;
    }

    /// <summary>
    /// A player's turn counts with where they last lost all their melodies this turn (MelodyCmd.LoseAll's MelodiesLostEntry, as MelodyCmd.Walk reads the
    /// fight's log: decision #759): each melody's plays started before that entry, in the log's order, and how many times they lost them this turn
    /// (SimKeys.MelodiesLost: what names a completion of all three, decision #763). Unchanged where they lost none.
    /// </summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static NamedCounts MelodiesLostAt(Player player, ICombatState combat, NamedCounts counts)
    {
        var started = NamedCounts.Empty;
        var lostAt = NamedCounts.Empty;
        var lost = 0;
        foreach (var entry in CombatManager.Instance.History.Entries)
        {
            if (!entry.HappenedThisTurn(combat)) continue;
            if (entry is MegaCrit.Sts2.Core.Combat.History.Entries.MelodiesLostEntry && entry.Actor == player.Creature)
            {
                lostAt = started;
                lost++;
            }
            else if (entry is MegaCrit.Sts2.Core.Combat.History.Entries.CardPlayStartedEntry cardPlayStartedEntry && cardPlayStartedEntry.CardPlay.Player == player)
                started = SimKeys.CountPlay(started, PlayStage.Started, TypeOf(cardPlayStartedEntry.CardPlay.Card), TagsOf(cardPlayStartedEntry.CardPlay.Card));
        }
        if (lost == 0) return counts;
        foreach (var melody in SimKeys.Melodies)
            counts = counts.Add(SimKeys.MelodyLostAt(melody), delta: lostAt[SimKeys.Plays(PlayStage.Started, melody)] - counts[SimKeys.MelodyLostAt(melody)]);
        // How many times they lost them, which names a completion of all three (MelodyCmd.AllMelodiesCompletion's resets: decision #763).
        return counts.Add(SimKeys.MelodiesLost, delta: lost - counts[SimKeys.MelodiesLost]);
    }

    private static readonly Func<Player, ICombatState, NamedCounts, NamedCounts>? MelodiesLostOf = BetaOnly.Gate<Func<Player, ICombatState, NamedCounts, NamedCounts>>(MelodiesLostAt);

    // ------------------------------------------------------------------ cards

    /// <summary>
    /// A shuffle puts the card on top: its enchantment's code moves it there (ModelSpec.OnTopWhenShuffled: Perfect Fit's ModifyShuffleOrder). False
    /// before the models are read (a moment after loading): not known, never assumed.
    /// </summary>
    public static bool OnTopWhenShuffled(CardModel card) =>
        card.Enchantment is { } enchantment && SimModels.Loaded && SimModels.Enchantment(enchantment.GetType().Name) is { Spec.OnTopWhenShuffled: true };

    /// <summary>
    /// The plays its enchantment adds (CardModel.GetEnchantedReplayCount: Glam's, Spiral's), read live: where a card's GeneratePlayCount starts as
    /// it's exhausted (decision #534: Drum of Battle's energy, given as many times as that count).
    /// </summary>
    public static int EnchantedReplays(CardModel card)
    {
        try { return Math.Max(0, card.GetEnchantedReplayCount()); }
        catch { return 0; }
    }

    public static SimCardType TypeOf(CardModel card) => card.Type switch
    {
        CardType.Attack => SimCardType.Attack,
        CardType.Skill => SimCardType.Skill,
        CardType.Power => SimCardType.Power,
        CardType.Status => SimCardType.Status,
        CardType.Curse => SimCardType.Curse,
        _ => SimCardType.None,
    };

    /// <summary>The card as models see it, with what its play does that models ask about (stars, exhaust, a shot with an arrow, the rest of your hand).</summary>
    public static SimCard Card(CardModel card, Player me) => BoardReads.Once("Card", card, me, number: 0, static (asked, player, _) => CardAsPlayed(asked, player));

    private static SimCard CardAsPlayed(CardModel card, Player me)
    {
        var simCard = Card(card, SpireQoL.Procs.CardPlays.EnergyOf(card));
        bool Safe(Func<bool> read) { try { return read(); } catch { return false; } }
        return simCard with
        {
            Stars = SpireQoL.Procs.CardPlays.StarsOf(card),
            StarCostX = Safe(() => card.HasStarCostX),
            // Its own exhaust (the Exhaust keyword, added ones included; not a Power or a copy): a model that sends it there (Corruption) is
            // the simulator's (decision #192).
            ExhaustsSelf = Safe(() => card.Type != CardType.Power && !card.IsDupe && (BoardReads.Keywords(card).Contains(CardKeyword.Exhaust) || card.ExhaustOnNextPlay)),
            // A Power's: an auto-play that doesn't play it exhausts it (CardModel.MoveToResultPileWithoutPlaying asks the keyword and the flag alone: decision #822).
            ExhaustsUnplayedOnly = Safe(() => card.Type == CardType.Power && !card.IsDupe && (BoardReads.Keywords(card).Contains(CardKeyword.Exhaust) || card.ExhaustOnNextPlay)),
            ExhaustEnergy = CardEnergy.WhenExhausted(card),
            ExhaustTimes = CardEnergy.WhenExhausted(card) > 0 ? CardEnergy.ExhaustTimesOf(card.GetType()).Times : SimExhaustTimes.Unread,
            ExhaustReplays = CardEnergy.WhenExhausted(card) > 0 ? EnchantedReplays(card) : 0,
            Targets = card.TargetType switch
            {
                TargetType.AnyEnemy => SimPlay.Target.Single,
                TargetType.AllEnemies => SimPlay.Target.All,
                TargetType.RandomEnemy => SimPlay.Target.Random,
                _ => SimPlay.Target.None,
            },
            Dupe = Safe(() => card.IsDupe),
            Upgradable = Safe(() => card.IsUpgradable),
            OthersInHandCost = Safe(() => Sts2State.Hand(me).Any(nextCard => nextCard != card && BoardReads.CostsEnergyOrStars(nextCard))),
        };
    }

    /// <summary>A card's tags as the simulator's enum, matched by name (the game's CardTag numbers differ between its branches).</summary>
    public static IEnumerable<SimCardTag> TagsOf(CardModel card)
    {
        var tags = new List<SimCardTag>();
        try
        {
            foreach (var cardTag in card.Tags)
                if (EnumNames.TryParse<SimCardTag>(cardTag.ToString(), out var tag)) tags.Add(tag);
        }
        catch
        {
            // none
        }
        return tags;
    }

    /// <summary>
    /// What the cost passes test of a card (SimCostedCard, decision #334): its class name, type, tags (decision #491: Phantom Blades' keyword pass on
    /// Shivs), Ethereal and affliction; and whether it's upgraded and can be (decision #615: what an upgrade in hand picks among, and the hand check's
    /// upgrade); nothing else, so copies that cost alike stay one hand card.
    /// </summary>
    public static SimCard CostedFacts(CardModel card) => BoardReads.Once("CostedFacts", card, static asked => CostedFactsOf(asked));

    private static SimCard CostedFactsOf(CardModel card) => new(card.GetType().Name, TypeOf(card))
    {
        Upgraded = ReadOrFalse(() => card.IsUpgraded),
        Upgradable = ReadOrFalse(() => card.IsUpgradable),
        Tags = TagsOf(card).ToHashSet(),
        Ethereal = BoardReads.Keywords(card).Contains(CardKeyword.Ethereal),
        Affliction = card.Affliction == null ? SimAffliction.None
            : EnumNames.TryParse<SimAffliction>(card.Affliction.GetType().Name, out var simAffliction) ? simAffliction : SimAffliction.Other,
    };

    /// <summary>A flag of a card read, false where the read throws.</summary>
    private static bool ReadOrFalse(Func<bool> read) { try { return read(); } catch { return false; } }

    /// <summary>The card as models see it: its class name, type, tags, values, and flags.</summary>
    public static SimCard Card(CardModel card, int energy)
    {
        var vars = new Dictionary<string, decimal>();
        try { foreach (var (key, dynamicVar) in card.DynamicVars) vars[key] = dynamicVar.BaseValue; } catch { /* none */ }
        var tags = TagsOf(card).ToHashSet();
        var affliction = card.Affliction == null ? SimAffliction.None
            : EnumNames.TryParse<SimAffliction>(card.Affliction.GetType().Name, out var simAffliction) ? simAffliction : SimAffliction.Other;
        bool enchantmentGainsBlock;
        // Read through its gate (Fool.EnchantmentGainsBlock): EnchantmentModel.GainsBlock is beta-only (v0.113.1), and naming it here made this
        // whole method fail to compile on main (MissingMethodException: no card simulated at all).
        try { enchantmentGainsBlock = SpireQoL.Procs.Fool.EnchantmentGainsBlock(card); } catch { enchantmentGainsBlock = false; }
        var grows = SpireQoL.Procs.PlayGrowth.OwnOf(card);
        return new SimCard(card.GetType().Name, TypeOf(card))
        {
            Tags = tags,
            Affliction = affliction,
            Grows = grows.Damage + grows.Block,
            GrowsEveryCopy = grows.EveryCopy,
            GrowthUnread = grows.Unreadable,
            Upgraded = card.IsUpgraded,
            Enchanted = card.Enchantment != null,
            Ethereal = BoardReads.Keywords(card).Contains(CardKeyword.Ethereal),
            Energy = energy,
            CostsX = card.EnergyCost.CostsX,
            HandId = card.Pile?.Type == PileType.Hand ? SimAdapter.HandId(card) : 0,
            Vars = vars,
            GainsBlock = card.GainsBlock,
            EnchantmentGainsBlock = enchantmentGainsBlock,
            Enchantment = EnchantmentOf(card),
        };
    }

    /// <summary>A card with only its enchantment as the engine runs it (EnchantmentOf), for a read enchantment's values asked outside a simulation.</summary>
    internal static SimCard? EnchantedCard(CardModel card) =>
        EnchantmentOf(card) is { } enchantment ? new SimCard(card.GetType().Name, TypeOf(card)) { Enchantment = enchantment } : null;

    /// <summary>
    /// A card's enchantment as the engine runs it (decision #217): its class, its amount and its own state its read programs read or store (its
    /// Status), read from the game's object. Null: none.
    /// </summary>
    private static SimEnchantment? EnchantmentOf(CardModel card)
    {
        if (card.Enchantment is not { } enchantment) return null;
        var name = enchantment.GetType().Name;
        var fields = NamedCounts.Empty;
        if (SimModels.Enchantment(name) is { } read)
            foreach (var (field, _) in read.OwnFields)
                fields = fields.With(field, FieldOf(enchantment, field) switch
                {
                    int number => number,
                    bool flag => flag ? 1 : 0,
                    decimal number => (int)number,
                    Enum value => Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture),
                    _ => 0,
                });
        return new SimEnchantment(name, enchantment.Amount) { Fields = fields };
    }

    // ------------------------------------------------------------------ captured terms

    /// <summary>A model's late damage multiplier (AbstractModel.ModifyDamageMultiplicativeLate): beta only (decision #163); main has no such hook.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static decimal LateTerm(AbstractModel model, Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? card) =>
        model.ModifyDamageMultiplicativeLate(target, amount, props, dealer, card, null);

    internal static readonly Func<AbstractModel, Creature?, decimal, ValueProp, Creature?, CardModel?, decimal>? LateMultiplier =
        BetaOnly.Gate<Func<AbstractModel, Creature?, decimal, ValueProp, Creature?, CardModel?, decimal>>(LateTerm);

    /// <summary>
    /// The terms of one damage calculation that the simulator doesn't model (docs/SIMULATOR.md "Pipelines"): the card's
    /// enchantment, and every hook listener whose class isn't modelled, each asked for its own term the way Hook.ModifyDamage
    /// asks it (with this card, dealer and target).
    /// </summary>
    public static CapturedTerms Damage(IRunState runState, ICombatState combat, CardModel? card, Creature? dealer, Creature? target, decimal baseDamage, ValueProp props)
    {
        decimal enchantAdd = 0m, enchantMul = 1m, add = 0m, mul = 1m, late = 1m, cap = decimal.MaxValue;
        try
        {
            if (card?.Enchantment is { } ench)
            {
                enchantAdd = ench.EnchantDamageAdditive(baseDamage, props);
                enchantMul = ench.EnchantDamageMultiplicative(baseDamage + enchantAdd, props);
            }
            var listeners = BoardReads.UnmodelledDamage(runState, combat);
            foreach (var model in listeners) add += model.ModifyDamageAdditive(target, baseDamage, props, dealer, card, null);
            foreach (var model in listeners) mul *= model.ModifyDamageMultiplicative(target, baseDamage, props, dealer, card, null);
            if (LateMultiplier is { } lateMultiplier) foreach (var model in listeners) late *= lateMultiplier(model, target, baseDamage, props, dealer, card);
            foreach (var model in listeners) cap = Math.Min(cap, model.ModifyDamageCap(target, props, dealer, card, null));
        }
        catch
        {
            // a listener that can't answer outside a real calculation: nothing captured from it
        }
        return new CapturedTerms { EnchantAdd = enchantAdd, EnchantMul = enchantMul, Add = add, Mul = mul, Late = late, Cap = cap };
    }

    /// <summary>The same for block (Hook.ModifyBlock): the enchantment's, and every unmodelled listener's.</summary>
    public static CapturedTerms Block(ICombatState combat, CardModel? card, Creature gainer, decimal baseBlock, ValueProp props)
    {
        decimal enchantAdd = 0m, enchantMul = 1m, add = 0m, mul = 1m;
        try
        {
            if (card?.Enchantment is { } ench)
            {
                enchantAdd = ench.EnchantBlockAdditive(baseBlock);
                enchantMul = ench.EnchantBlockMultiplicative(baseBlock + enchantAdd);
            }
            var listeners = BoardReads.UnmodelledBlock(combat);
            foreach (var model in listeners) add += model.ModifyBlockAdditive(gainer, baseBlock, props, card, null);
            foreach (var model in listeners) mul *= model.ModifyBlockMultiplicative(gainer, baseBlock, props, card, null);
        }
        catch
        {
            // nothing captured
        }
        return new CapturedTerms { EnchantAdd = enchantAdd, EnchantMul = enchantMul, Add = add, Mul = mul };
    }

    /// <summary>
    /// What the models read from their code keep of their own (SimPlayer.Fields, SimEnemy.Fields, decision #195): each field or property a read
    /// model's programs read or store, read from the game's object (a count or a flag a player could keep: Kunai's attacks this turn).
    /// </summary>
    public static NamedCounts Fields(IEnumerable<AbstractModel> models, Func<Creature, int?>? idOf = null)
    {
        var fields = NamedCounts.Empty;
        var copies = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var model in models)
        {
            // A copy of a power aimed at a player (decision #321): its amount under that player, beside every copy's together in the power's entry.
            if (model is PowerModel aimed && AimOf(aimed) is { } aim && idOf?.Invoke(aim) is { } aimId && Who.IsPlayer(aimId))
            {
                var aimedKey = SimKeys.Aimed(ModelName(model), aimId);
                fields = fields.With(aimedKey, fields[aimedKey] + aimed.Amount);
            }
            // A hand-written model's own data (decisions #326, #328): a collection keyed by creature, each entry under its creature (Possess Strength's
            // stolenStrength: its amount; Dampen's casters: 1); one keyed by card by its count, each card of it in your hand under its hand id too
            // (decision #723: Dampen's downgraded cards, the card being played asked by its SimCard.HandId); any other collection by its count.
            if (SimModels.Get(ModelName(model)) is { OwnData.Count: > 0 } keyed
                && Sts2State.Private(model, ReflectedMembers.PowerData, fallback: null) is { } ownData)
                foreach (var data in keyed.OwnData)
                    switch (Sts2State.Private<object?>(ownData, data, fallback: null))
                    {
                        case System.Collections.IDictionary entries when entries.Keys.Cast<object>().All(key => key is Creature):
                            foreach (System.Collections.DictionaryEntry entry in entries)
                                if (idOf?.Invoke((Creature)entry.Key) is { } keyId && entry.Value is decimal or int)
                                    fields = fields.With(SimKeys.PerCreature(keyed.Name, data, keyId), Convert.ToInt32(entry.Value, System.Globalization.CultureInfo.InvariantCulture));
                            break;
                        case System.Collections.IDictionary cards when cards.Count > 0 && cards.Keys.Cast<object>().All(key => key is CardModel):
                            fields = fields.With(SimKeys.OwnDataCount(keyed.Name, data), cards.Count);
                            foreach (System.Collections.DictionaryEntry entry in cards)
                                if (entry.Key is CardModel { Pile.Type: PileType.Hand } inHand && entry.Value is decimal or int)
                                    fields = fields.With(SimKeys.PerHandCard(keyed.Name, data, SimAdapter.HandId(inHand)),
                                        Convert.ToInt32(entry.Value, System.Globalization.CultureInfo.InvariantCulture));
                            break;
                        case IEnumerable<Creature> creatures:
                            foreach (var listed in creatures)
                                if (idOf?.Invoke(listed) is { } listedId) fields = fields.With(SimKeys.PerCreature(keyed.Name, data, listedId), 1);
                            break;
                        case System.Collections.ICollection collection:
                            fields = fields.With(SimKeys.OwnDataCount(keyed.Name, data), collection.Count);
                            break;
                    }
            if (SimModels.Get(ModelName(model)) is not ReadModel read) continue;
            // A power kept in copies: each instance on the creature, in the game's order, is a copy of its own (its amount, its applier, its state).
            var copy = 0;
            if (read.HasCopies && model is PowerModel power)
            {
                copy = copies[read.Name] = copies.GetValueOrDefault(read.Name) + 1;
                var applier = power.Applier is { } applierCreature && idOf?.Invoke(applierCreature) is { } applierId ? applierId : Who.None;
                fields = fields.With(read.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture), power.Amount, DataCreature.Of(applier));
            }
            foreach (var (field, fieldKey) in read.OwnFields)
                fields = fields.With(copy > 0 ? read.CopyFieldKey(copy, field) : fieldKey, field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal) ? BoardTestOf(model, read.Name, field) : FieldOf(model, field) switch
                {
                    int number => number,
                    bool flag => flag ? 1 : 0,
                    decimal number => (int)number,
                    // One of its class's own enums (Surrounded's Facing: Direction.Right 0, Left 1), by its number, as its code stores and compares it.
                    Enum named => Convert.ToInt32(named, System.Globalization.CultureInfo.InvariantCulture),
                    // A set of whole numbers it keeps (decision #763: the melody completions Lullaby and Conductor's Baton paid), a bit per number (HookKeptAdd).
                    HashSet<int> numbers => KeptNumbers(numbers),
                    // What an attack it keeps names (decision #228): its card by its identity (the HandId the simulator's cards carry), its attacker by id.
                    CardModel card when field.EndsWith(".ModelSource", StringComparison.Ordinal) => SimAdapter.HandId(card),
                    // A card it keeps (Pen Nib's AttackToDouble, Vambrace's TriggeringCard: decision #272), the identity of the card play it was kept from:
                    // one kept as the state was read is there, and no simulated card play's.
                    CardModel => KeptOutside,
                    Creature creature => idOf?.Invoke(creature) ?? Who.None,
                    // A card play's player it keeps (Stretch's cardPlay.Player), by its creature's id.
                    MegaCrit.Sts2.Core.Entities.Players.Player keptPlayer => idOf?.Invoke(keptPlayer.Creature) ?? Who.None,
                    // An attack it keeps (Vigor's commandToModify), one under way as the state was read: there, and no simulated attack's id.
                    AttackCommand => KeptOutside,
                    // A card play it keeps (Stretch's cardPlay, Pael's Legion's AffectedCardPlay: decision #268), one under way as the state was read: there,
                    // and no simulated card play's identity.
                    MegaCrit.Sts2.Core.Entities.Cards.CardPlay => KeptOutside,
                    // None kept: its player is no one.
                    null when field.EndsWith(".Player", StringComparison.Ordinal) => Who.None,
                    _ => 0,
                });
            // A list of creatures of its own data whose count it keeps (Intercept's coveredCreatures, decision #451): how many times it holds each, which
            // another power's own method on it tests and changes (PowerListStep, HookFact.ListHolds). By index: no enumerator.
            if (copy == 0)
                foreach (var (field, _) in read.OwnFields)
                    if (field.StartsWith(Procs.Programs.ProgramReader.OwnDataPrefix, StringComparison.Ordinal) && field.EndsWith(CountSuffix, StringComparison.Ordinal)
                        && FieldOf(model, field[..^CountSuffix.Length]) is List<Creature> listed)
                        for (var i = 0; i < listed.Count; i++)
                            if (idOf?.Invoke(listed[i]) is { } listedId && SimKeys.PerCreature(read.Name, field[..^CountSuffix.Length], listedId) is var listedKey)
                                fields = fields.With(listedKey, fields[listedKey] + 1);
        }
        return fields;
    }

    private const string CountSuffix = ".Count";

    /// <summary>
    /// A set of whole numbers as the simulator keeps it in a field (HookKeptAdd): a bit per number; HookField.Undecided for one holding a number past the
    /// bits (what reads it is then unknown, never a guess).
    /// </summary>
    internal static int KeptNumbers(HashSet<int> numbers)
    {
        var bits = 0;
        foreach (var number in numbers)
        {
            if (number < 0 || number >= HookKeptAdd.Capacity) return HookField.Undecided;
            bits |= 1 << number;
        }
        return bits;
    }

    /// <summary>
    /// A board of <paramref name="target"/>'s copies of Impaled alone (decision #479: Ki Hop's later plays, SimEngine.PlaysStartingImpaled), read as the
    /// adapter reads them (Powers, Fields: each copy's applier, arrows and hit counter): the creature enemy 0, with HP no hit of 1 takes, <paramref name="you"/>
    /// Who.You and every other applier a teammate. Null where Impaled isn't read (none on main).
    /// </summary>
    internal static SimState? ImpaledBoard(Creature target, Creature you)
    {
        if (SimEngine.ImpaledRead() is not { } impaled) return null;
        int? IdOf(Creature creature) => creature == target ? 0 : creature == you ? Who.You : creature.IsPlayer ? Who.Teammate(teammateIndex: 0) : null;
        var copies = target.Powers.Where(power => ModelName(power) == impaled.Model.Name).ToList();
        var powers = Powers(target, IdOf);
        var held = powers.Has(SimEngine.Impaled) ? PowerSet.Empty.With(SimEngine.Impaled, powers[SimEngine.Impaled], powers.DataOf(SimEngine.Impaled)) : PowerSet.Empty;
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = target.Monster?.GetType().Name ?? "target", Hp = int.MaxValue / 2, Powers = held, Fields = Fields(copies, IdOf) } } };
        state.You.Hp = 1;
        return state;
    }

    /// <summary>
    /// A read model's own field (OwnFields: "Data.hasGainedBlockThisTurn", a plain field or property of its own) as a number read with no allocation,
    /// for the board probe's hash each frame (decision #421: a read model's state a change of which the probe must see, as it saw a hand-written model's
    /// Data): a number or a flag as itself, anything else by its identity. Compiled once per class and field; null for a field it can't follow (a
    /// path through another object, a member it doesn't find).
    /// </summary>
    internal static Func<AbstractModel, int>? FieldHasher(Type modelType, string field) => FieldHashers.GetOrAdd((modelType, field), key =>
    {
        try
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var model = System.Linq.Expressions.Expression.Parameter(typeof(AbstractModel), "model");
            System.Linq.Expressions.Expression owner = System.Linq.Expressions.Expression.Convert(model, key.Model);
            var name = key.Field;
            if (name.StartsWith(Procs.Programs.ProgramReader.OwnDataPrefix, StringComparison.Ordinal))
            {
                name = name[Procs.Programs.ProgramReader.OwnDataPrefix.Length..];
                // A collection of its data by its count (decision #477: Impaled's arrowSources.Count).
                var counted = name.EndsWith(CountSuffix, StringComparison.Ordinal);
                if (counted) name = name[..^CountSuffix.Length];
                if (name.Contains('.', StringComparison.Ordinal) || typeof(PowerModel).GetField(ReflectedMembers.PowerData.Name, members) is not { } dataField || !typeof(PowerModel).IsAssignableFrom(key.Model)) return null;
                var dataType = Procs.CardCode.NestedTypes(key.Model).FirstOrDefault(nested => nested.GetField(name, members) != null);
                if (dataType == null) return null;
                var data = System.Linq.Expressions.Expression.Field(System.Linq.Expressions.Expression.Convert(model, typeof(PowerModel)), dataField);
                var typed = System.Linq.Expressions.Expression.TypeAs(data, dataType);
                var member = System.Linq.Expressions.Expression.PropertyOrField(typed, name);
                if (counted && member.Type.GetProperty(nameof(System.Collections.ICollection.Count), BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(int)) return null;
                var read = counted
                    ? System.Linq.Expressions.Expression.Condition(System.Linq.Expressions.Expression.Equal(member, System.Linq.Expressions.Expression.Constant(null, member.Type)),
                        System.Linq.Expressions.Expression.Constant(0), System.Linq.Expressions.Expression.Property(member, nameof(System.Collections.ICollection.Count)))
                    : Number(member);
                var body = System.Linq.Expressions.Expression.Condition(System.Linq.Expressions.Expression.Equal(typed, System.Linq.Expressions.Expression.Constant(null, dataType)),
                    System.Linq.Expressions.Expression.Constant(0), read);
                return System.Linq.Expressions.Expression.Lambda<Func<AbstractModel, int>>(body, model).Compile();
            }
            if (name.Contains('.', StringComparison.Ordinal) || name.StartsWith(HookReader.VarFieldPrefix, StringComparison.Ordinal)) return null;
            if (key.Model.GetProperty(name, members) == null && key.Model.GetField(name, members) == null) return null;
            return System.Linq.Expressions.Expression.Lambda<Func<AbstractModel, int>>(Number(System.Linq.Expressions.Expression.PropertyOrField(owner, name)), model).Compile();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }

        // A number or a flag as an int, an enum by its value, anything else by its identity (null: 0).
        static System.Linq.Expressions.Expression Number(System.Linq.Expressions.Expression value)
        {
            var type = value.Type;
            if (type == typeof(bool)) return System.Linq.Expressions.Expression.Condition(value, System.Linq.Expressions.Expression.Constant(1), System.Linq.Expressions.Expression.Constant(0));
            if (type == typeof(int)) return value;
            if (type.IsEnum || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(decimal)) return System.Linq.Expressions.Expression.Convert(value, typeof(int));
            // A set of whole numbers by what it holds (decision #763), as the board reads it: its own identity doesn't change as numbers join it.
            if (type == typeof(HashSet<int>))
                return System.Linq.Expressions.Expression.Condition(System.Linq.Expressions.Expression.Equal(value, System.Linq.Expressions.Expression.Constant(null, type)),
                    System.Linq.Expressions.Expression.Constant(0), System.Linq.Expressions.Expression.Call(typeof(SimReaders).GetMethod(nameof(KeptNumbers), BindingFlags.Static | BindingFlags.NonPublic)!, value));
            if (!type.IsValueType)
                return System.Linq.Expressions.Expression.Call(typeof(System.Runtime.CompilerServices.RuntimeHelpers).GetMethod(nameof(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode), new[] { typeof(object) })!,
                    System.Linq.Expressions.Expression.Convert(value, typeof(object)));
            throw new InvalidOperationException($"a field of type {type.Name}");
        }
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Model, string Field), Func<AbstractModel, int>?> FieldHashers = new();

    /// <summary>
    /// A read model's test of the run and its own state (decision #594: HookField.BoardPrefix, Fur Coat's marked room), decided on the game's object as the
    /// board is read: 1 when it holds (true, or a value that's there), 0 when it doesn't (null), HookField.Undecided where the evaluator can't tell it.
    /// </summary>
    private static int BoardTestOf(AbstractModel model, string modelName, string field)
    {
        if (HookReader.BoardTest(modelName, field) is not { } test) return HookField.Undecided;
        try
        {
            var asked = Procs.Programs.ProgramCondition.Of(new Procs.Programs.ConditionLiteral("board", test, Holds: true));
            return Procs.Programs.ProgramEvaluator.Holds(asked, Procs.Programs.ProgramBoard.Of(model), Procs.Programs.ModelProgram.Empty) switch
            {
                true => 1,
                false => 0,
                null => HookField.Undecided,
            };
        }
        catch
        {
            return HookField.Undecided;
        }
    }

    /// <summary>
    /// A fight's own listener's board field (decision #701: a test or a number of the room the fight is in, Waterfall Giant's dominion's is CombatRoom and
    /// its Explosive's amount by the encounter), worked out on the game's objects with the fight read as the creatures' combat state: a test 1 or 0, a
    /// number itself; null where the evaluator can't tell it.
    /// </summary>
    internal static decimal? FightBoardValue(AbstractModel model, string field, MegaCrit.Sts2.Core.Combat.ICombatState combat)
    {
        var modelName = model.GetType().Name;
        if (HookReader.BoardTest(modelName, field) is not { } test) return null;
        try
        {
            var parameters = new Dictionary<string, object?> { [Procs.Programs.ProgramEvaluator.TheFight] = combat };
            var board = Procs.Programs.ProgramBoard.Of(model);
            if (HookReader.IsBoardNumber(modelName, field))
                return Procs.Programs.ProgramEvaluator.Value(test, board, Procs.Programs.ModelProgram.Empty, parameters) switch
                {
                    decimal number => number,
                    int whole => whole,
                    _ => null,
                };
            var asked = Procs.Programs.ProgramCondition.Of(new Procs.Programs.ConditionLiteral("board", test, Holds: true));
            return Procs.Programs.ProgramEvaluator.Holds(asked, board, Procs.Programs.ModelProgram.Empty, parameters) switch
            {
                true => 1m,
                false => 0m,
                null => null,
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// A read model's field on the game's object: its own, a plain field of its own data ("Data.etherealCount": its _internalData's), or one of
    /// its own values its code stores ("Var.CardsLeft": DynamicVars["CardsLeft"]).
    /// </summary>
    private static object? FieldOf(AbstractModel model, string field) =>
        // How many powers of a class a list of its own holds (decision #494: "DoubledPowers#PiercingWailPower", KeepPowerStep's count).
        field.IndexOf('#', StringComparison.Ordinal) is var mark and > 0 ? (object?)KeptOfClass(Sts2State.Private<object?>(model, field[..mark], fallback: null) as IList<PowerModel>, field.AsSpan(mark + 1))
        : field.StartsWith(Procs.Programs.ProgramReader.OwnDataPrefix, StringComparison.Ordinal)
            ? Sts2State.Private(model, ReflectedMembers.PowerData, fallback: null) is { } data ? DataPath(data, field[Procs.Programs.ProgramReader.OwnDataPrefix.Length..]) : null
            : field.StartsWith(HookReader.VarFieldPrefix, StringComparison.Ordinal) ? Sts2State.Var(model, field[HookReader.VarFieldPrefix.Length..])
            // What a member of its own names ("AffectedCardPlay.Player": the player of the card play it keeps), read in turn.
            : field.Contains('.', StringComparison.Ordinal) ? DataPath(model, field)
            : Sts2State.Private<object?>(model, field, fallback: null);

    /// <summary>The powers of a class a list holds (by index: no enumerator), 0 for no list.</summary>
    private static int KeptOfClass(IList<PowerModel>? kept, ReadOnlySpan<char> powerClass)
    {
        var count = 0;
        if (kept == null) return count;
        for (var i = 0; i < kept.Count; i++)
            if (powerClass.SequenceEqual(kept[i].GetType().Name)) count++;
        return count;
    }

    /// <summary>
    /// What a kept attack's field names in the simulator when the game's attack is under way as the state is read (Data.commandToModify set): there,
    /// and never the id of an attack a simulation makes (they count from 1), so no simulated attack is it.
    /// </summary>
    public const int KeptOutside = int.MaxValue;

    /// <summary>
    /// A field of a model's own data, or what a member of it names ("commandToModify.ModelSource": the card of the attack it keeps, its properties
    /// read in turn); null where one along the way is null.
    /// </summary>
    private static object? DataPath(object data, string path)
    {
        object? value = data;
        foreach (var member in path.Split('.'))
        {
            if (value == null) return null;
            var type = value.GetType();
            value = type.GetProperty(member, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } property ? property.GetValue(value)
                : type.GetField(member, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
        }
        return value;
    }

    /// <summary>The name a game model has in the simulator: its class's (a temporary Thorns is itself since decision #560).</summary>
    public static string ModelName(AbstractModel model) => model.GetType().Name;

    /// <summary>
    /// The player's creature a power's instance is aimed at (decision #321): its Target (PowerModel.Target: The Insatiable's Sandpit, one per player)
    /// when that's a player, else the Player its class keeps (a property of its own of the game's Player type: Imitation Learning's PlayerTarget, which
    /// the game keeps apart from Target); null for one aimed at no player, or one whose player isn't set.
    /// </summary>
    internal static Creature? AimOf(PowerModel power)
    {
        if (power.Target is { IsPlayer: true } target) return target;
        if (AimProperty.GetOrAdd(power.GetType(), type => type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .FirstOrDefault(property => property.PropertyType == typeof(Player) && property.CanRead)) is not { } property) return null;
        try { return (property.GetValue(power) as Player)?.Creature; }
        catch (TargetInvocationException) { return null; } // its player not set yet (ImitationLearningPower.PlayerTarget throws)
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo?> AimProperty = new();

    public static SimProps Props(ValueProp valueProp) => (SimProps)(int)valueProp;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> DebuffCache = new();

    /// <summary>
    /// The power is a debuff by type (PowerModel.Type), temporary ones included (Dark Shackles):
    /// what Artifact blocks (ArtifactPower.TryModifyPowerAmountReceived).
    /// </summary>
    public static bool IsDebuffType(Type powerType)
    {
        if (DebuffCache.TryGetValue(powerType, out var isDebuff)) return isDebuff;
        isDebuff = false;
        try
        {
            var canonical = typeof(ModelDb).GetMethod(nameof(ModelDb.Power))!.MakeGenericMethod(powerType).Invoke(null, null) as PowerModel;
            isDebuff = canonical?.Type == PowerType.Debuff;
        }
        catch
        {
            // unknown: not a debuff
        }
        DebuffCache[powerType] = isDebuff;
        return isDebuff;
    }
}
