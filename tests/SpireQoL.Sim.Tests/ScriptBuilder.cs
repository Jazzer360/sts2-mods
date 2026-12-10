using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>Builds simulator scripts for tests (docs/SIMULATOR.md): a card play with its body actions, and the states they leave.</summary>
internal static class ScriptBuilder
{
    public static SimCard Card(string name, SimCardType type = SimCardType.Attack, params SimCardTag[] tags) =>
        new(name, type) { Tags = tags.ToHashSet() };

    public static SimScript Play(SimCard card, int target, int plays, params SimAction[] body) => new()
    {
        Name = card.Name,
        Actions = { new CardPlayAction(new SimCardPlay(card, Who.You, target, PlayIndex: 0, plays, AutoPlay: false), body) },
    };

    public static AttackAction Attack(decimal baseDamage, int hits = 1, SimPlay.Target mode = SimPlay.Target.Single, SimProps props = SimProps.Move,
        CapturedTerms? terms = null) =>
        new(hits, mode, new DamageSpec(baseDamage, props) { Captured = terms == null ? null : new AllTargets(terms) });

    public static GainBlockAction Block(decimal baseBlock, int times = 1) => new(times, baseBlock, SimProps.Move);

    public static SimEnemy Enemy(int id, int hp, int block = 0) => new() { Id = id, Name = $"E{id}", Hp = hp, Block = block };

    /// <summary>
    /// An enemy out of the way (100 HP, no block, no hits, no powers): on a board that means the fight goes on, it stays alive so the others'
    /// deaths don't end the fight (decision #301: no primary enemy alive ends it, and every command with a guard at its start does nothing after that, decision #469). It can't be hit
    /// (SimEnemy.Hittable false, as the game's IsHittable is for an Illusion: not among CombatState.HittableEnemies), so no random hit, hit to every
    /// enemy or power on every hittable enemy reaches it: it's in no branch and no outcome of the play.
    /// </summary>
    public static SimEnemy Bystander(int id) => new() { Id = id, Name = $"E{id}", Hp = 100, Hittable = false };

    /// <summary>
    /// Howl from Beyond's play of itself (decision #553: SimDrawCard.PlaysItself, as the adapter builds it): an Attack of <paramref name="damage"/> on every
    /// enemy of the board, free, from no hand (its hand delta 0).
    /// </summary>
    public static SimHandCard HowlPlay(SimState state, int owner, int damage, bool upgradable = false)
    {
        var play = new SimPlay { Name = CardId.HowlFromBeyond.Name, IsAttack = true, AutoPlay = true, HitTarget = SimPlay.Target.All, Hits = 1, HandDelta = 0, TargetId = Who.None };
        foreach (var enemy in state.Enemies) play.HitDamage[enemy.Id] = damage;
        play.Card = new SimCardPlay(new SimCard(CardId.HowlFromBeyond.Name, SimCardType.Attack) { Upgradable = upgradable }, owner, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true);
        return new SimHandCard { Name = CardId.HowlFromBeyond.Name, IsAttack = true, Cost = 3, Plays = { play } };
    }

    /// <summary>A copy of Howl from Beyond as the adapter profiles it (decision #553): listening as its class, with its play of itself.</summary>
    public static SimDrawCard HowlCopy(SimState state, int owner, int damage, bool upgradable = false) =>
        new($"HowlFromBeyond/{damage}{(upgradable ? "|upgradable" : "")}") { Listens = CardId.HowlFromBeyond.Name, PlaysItself = HowlPlay(state, owner, damage, upgradable), Upgradable = upgradable };

    /// <summary>
    /// I Am Invincible as the adapter profiles it (decision #657: SimDrawCard.ActsFromTop): it plays itself off the top of its owner's draw pile as their turn
    /// ends, its play from there (FromPile) a free Skill gaining <paramref name="block"/> through the block math as it lands, from no hand (its hand delta 0),
    /// its card what a listener's ShouldPlay asks (its affliction: Smoggy's Smog).
    /// </summary>
    public static SimDrawCard Invincible(int block, int owner = Who.You, SimAffliction affliction = SimAffliction.None, string key = "invincible") => new(key)
    {
        ActsFromTop = true,
        FromPile = new SimHandCard
        {
            Name = CardId.IAmInvincible.Name, Cost = 1,
            Plays =
            {
                new SimPlay
                {
                    Name = CardId.IAmInvincible.Name, AutoPlay = true, HandDelta = 0, TargetId = Who.None, Body = { Block(block) with { To = owner } },
                    Card = new SimCardPlay(new SimCard(CardId.IAmInvincible.Name, SimCardType.Skill) { Affliction = affliction }, owner, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                },
            },
        },
    };

    /// <summary>An exhaust pile read card by card at the board (SimPlayer.ExhaustCards, SimExhaustList.Whole), each card as it is there.</summary>
    public static SimExhaustList ExhaustList(params SimDrawCard[] cards) => new(cards.Select(card => new SimExhaustedCard(card)).ToList()) { Whole = true };

    /// <summary>What each card of a player's exhaust pile list is there (SimExhaustedCard.Listed), in the pile's order.</summary>
    public static IReadOnlyList<SimDrawCard> ListedCards(SimPlayer player) => player.ExhaustCards!.Cards.Select(card => card.Listed).ToList();

    /// <summary>
    /// A copy of Howl from Beyond held in a pile of <paramref name="owner"/>'s (decision #553: its own AfterAutoPostPlayPhaseEntered, read from its code, plays
    /// each copy in its owner's exhaust pile as their turn ends): in SimPlayer.Copies, listening as its class (SimPlayer.Cards), counted in the exhaust pile
    /// when it's there.
    /// </summary>
    public static void GiveHowl(SimState state, int owner, int damage, SimCopyPile pile = SimCopyPile.Exhaust, bool upgradable = false)
    {
        var player = state.MutablePlayer(owner);
        player.HoldCopies((player.Copies ?? Array.Empty<SimFollowedCopy>()).Append(new SimFollowedCopy(HowlCopy(state, owner, damage, upgradable), pile)).OrderBy(copy => copy.Pile).ToList());
        player.Cards = player.Cards.Add(CardId.HowlFromBeyond, delta: 1);
        if (pile == SimCopyPile.Exhaust) player.ExhaustPile++;
    }

    /// <summary>
    /// Every followed copy a player holds changed by <paramref name="map"/>: in SimPlayer.Copies, and in their exhaust pile's list (decision #746), where one
    /// held as its own profile there stays that.
    /// </summary>
    public static void MapCopies(SimPlayer player, Func<SimDrawCard, SimDrawCard> map)
    {
        player.Copies = player.Copies?.Select(copy => copy with { Card = map(copy.Card) }).ToList();
        if (player.ExhaustCards is { } list)
            player.ExhaustCards = list.With(list.Cards.Select(card => card.IsCopy
                ? card with { Pile = map(card.Pile!), Listed = ReferenceEquals(card.Listed, card.Pile) ? map(card.Pile!) : card.Listed }
                : card).ToList());
    }

    /// <summary>
    /// A copy of Withering Presence on an enemy (an Aeonglass gives one for each player: Aeonglass.AfterAddedToRoom), aimed at a player and with its cards
    /// left, as the adapter reads a read model's copy: its own fields ("WitheringPresencePower@copy", its Target's player, its CardsLeft value).
    /// </summary>
    public static void GiveWitheringPresence(SimState state, int enemyId, int aimedAt, int cardsLeft)
    {
        var powers = SimEngine.PowersOf(state, enemyId);
        if (!powers.Has(PowerId.WitheringPresence)) SimEngine.SetPowers(state, enemyId, powers.With(PowerId.WitheringPresence, amount: 6));
        var fields = SimEngine.FieldsOf(state, enemyId);
        var copy = 1;
        while (fields.Has(PowerId.WitheringPresence.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture))) copy++;
        var key = PowerId.WitheringPresence.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture);
        SimEngine.SetFields(state, enemyId, fields.With(key, amount: 6, DataCreature.Of(enemyId))
            .With(key + "." + HookField.VarPrefix + "CardsLeft", cardsLeft).With(key + ".Target.Player", aimedAt));
    }

    /// <summary>The count of the arrows in a copy of Impaled, its own data's (ImpaledPower's arrowSources: decision #477).</summary>
    public const string ImpaledArrows = "Data.arrowSources.Count";

    /// <summary>A copy of Impaled's hit counter, its own value (ImpaledPower.HitCounter: DynamicVars["HitCounter"]).</summary>
    public const string ImpaledHitCounter = HookField.VarPrefix + "HitCounter";

    /// <summary>
    /// A player's Impaled on an enemy (ImpaledPower, one instance per applier, read from its code: decision #477), as the adapter reads the board: a copy
    /// of its own ("ImpaledPower@copy", its amount 1 as PowerCmd.Apply gives it, its applier) with its hit counter and its arrows as its own fields.
    /// </summary>
    public static void Impale(SimState state, int enemyId, int applier, int arrows, int hitCounter)
    {
        var read = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Impaled.Name));
        var powers = SimEngine.PowersOf(state, enemyId);
        SimEngine.SetPowers(state, enemyId, powers.With(PowerId.Impaled, powers[PowerId.Impaled] + 1, DataCreature.Of(applier)));
        var fields = SimEngine.FieldsOf(state, enemyId);
        var copy = 1;
        while (fields.Has(PowerId.Impaled.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture))) copy++;
        SimEngine.SetFields(state, enemyId, fields.With(PowerId.Impaled.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture), amount: 1, DataCreature.Of(applier))
            .With(read.CopyFieldKey(copy, ImpaledHitCounter), hitCounter).With(read.CopyFieldKey(copy, ImpaledArrows), arrows));
    }

    /// <summary>A player's arrows in an enemy (their copy of Impaled's, as <see cref="Impale"/> keeps them); 0 with none.</summary>
    public static int ArrowsIn(SimState state, int enemyId, int applier) => ImpaledField(state, enemyId, applier, ImpaledArrows) ?? 0;

    /// <summary>A player's copy of Impaled on an enemy: its arrows and its hit counter; null with none.</summary>
    public static (int Arrows, int HitCounter)? ImpaledBy(SimState state, int enemyId, int applier) =>
        ImpaledField(state, enemyId, applier, ImpaledArrows) is { } arrows ? (arrows, ImpaledField(state, enemyId, applier, ImpaledHitCounter)!.Value) : null;

    private static int? ImpaledField(SimState state, int enemyId, int applier, string field)
    {
        var read = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Impaled.Name));
        if (read.CopiesAppliedBy(state, enemyId, applier) is not [var copy, ..]) return null;
        var fields = SimEngine.FieldsOf(state, enemyId);
        var key = read.CopyFieldKey(copy, field);
        return fields.Has(key) ? fields[key] : field == ImpaledHitCounter ? 3 : 0;
    }

    /// <summary>
    /// Surrounded on you (the Kaiser Crab's), facing left or right, as the adapter reads it: the power, and the way you face (SurroundedPower.Facing: Left
    /// 1, Right 0) as its own field, or as its Data while a hand-written model keeps it there.
    /// </summary>
    public static void GiveSurrounded(SimState state, bool facingLeft)
    {
        var facing = facingLeft ? 1 : 0;
        if (SimModels.Get(PowerId.Surrounded.Name) is ReadModel read)
        {
            state.You.Powers = state.You.Powers.With(PowerId.Surrounded, amount: 1);
            SimEngine.SetField(state, Who.You, read.FieldKey(FacingMember), facing);
        }
        else state.You.Powers = state.You.Powers.With(PowerId.Surrounded, amount: 1, data: facing);
    }

    /// <summary>The way you face (true: left), as <see cref="GiveSurrounded"/> keeps it; null without Surrounded.</summary>
    public static bool? SurroundedFacing(SimState state)
    {
        if (!state.You.Powers.Has(PowerId.Surrounded)) return null;
        return SimModels.Get(PowerId.Surrounded.Name) is ReadModel read
            ? SimEngine.FieldsOf(state, Who.You)[read.FieldKey(FacingMember)] == 1
            : state.You.Powers.DataOf(PowerId.Surrounded) == 1;
    }

    /// <summary>SurroundedPower's own member for the way you face (its Facing property: Direction.Right 0, Left 1).</summary>
    private const string FacingMember = "Facing";

    /// <summary>The board with a <see cref="Bystander"/> added after its enemies (the next id): the fight goes on past their deaths.</summary>
    public static SimState WithBystander(SimState state)
    {
        state.Enemies.Add(Bystander(id: state.Enemies.Count == 0 ? 0 : state.Enemies.Max(enemy => enemy.Id) + 1));
        return state;
    }

    /// <summary>The state after running a script (one branch expected).</summary>
    public static List<SimState> After(SimState state, SimScript script)
    {
        SimEngine.RunScriptTo(state, script, out var branches, out _);
        return branches;
    }

    /// <summary>
    /// Pael's Eye on a player, read from its code (decision #486), as the adapter reads its fields from the game: unused this combat
    /// (UsedThisCombat 0) and its owner part of the last players' turn (WasOwnerPartOfLastPlayerTurn 1), or used (<paramref name="unused"/> false).
    /// With no card of theirs played this turn that isn't an auto-play (the fight's log), it gives its owner an extra turn and exhausts their hand.
    /// </summary>
    public static void GivePaelsEye(SimState state, int player = Who.You, bool unused = true)
    {
        SimEngine.SetRelics(state, player, SimEngine.RelicsOf(state, player).With(RelicId.PaelsEye, amount: 0));
        SimEngine.SetField(state, player, RelicId.PaelsEye.Name + ".UsedThisCombat", unused ? 0 : 1);
        SimEngine.SetField(state, player, RelicId.PaelsEye.Name + ".WasOwnerPartOfLastPlayerTurn", 1);
        // Its question to the fight's log, seeded as the adapter seeds a model's (HistoryLedger.QueriesFor): none played this turn yet.
        if (!state.History.Contains(PaelsEyesPlays)) state.History = state.History.Append(PaelsEyesPlays).ToList();
    }

    /// <summary>Pael's Eye's question to the fight's log (AnyCardsPlayedThisTurn): its owner's card plays finished this turn that aren't auto-plays.</summary>
    public static readonly HistoryQuery PaelsEyesPlays = new(HistoryKind.CardPlayFinished, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.NotAutoPlay };

    /// <summary>Captured terms that are the same for every target.</summary>
    private sealed class AllTargets : IReadOnlyDictionary<int, CapturedTerms>
    {
        private readonly CapturedTerms _terms;
        public AllTargets(CapturedTerms terms) => _terms = terms;
        public CapturedTerms this[int key] => _terms;
        public IEnumerable<int> Keys => Enumerable.Range(0, 16);
        public IEnumerable<CapturedTerms> Values => Keys.Select(_ => _terms);
        public int Count => 16;
        public bool ContainsKey(int key) => true;
        public bool TryGetValue(int key, out CapturedTerms value) { value = _terms; return true; }
        public IEnumerator<KeyValuePair<int, CapturedTerms>> GetEnumerator() => Keys.Select(key => new KeyValuePair<int, CapturedTerms>(key, _terms)).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
