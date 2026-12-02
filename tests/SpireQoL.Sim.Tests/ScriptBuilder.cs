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
