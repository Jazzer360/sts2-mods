using System.Collections.Concurrent;

namespace SpireQoL.Sim;

/// <summary>When a play is counted in a player's turn counts (SimPlayer.Turn): as it starts (CardPlaysStarted), or once it's finished.</summary>
public enum PlayStage { Started, Finished }

/// <summary>
/// The names entries go under in the state's named counts (PowerSet): the play log (SimState.Fired), what models bound to a play
/// (SimState.Bound) and each player's turn counts (SimPlayer.Turn). Each name's shape is written here once, and the writers and
/// readers all ask for it here. Every name is made once (reading a count allocates nothing) and stays what replay cases and
/// reports already hold.
/// </summary>
public static class SimKeys
{
    private static readonly ConcurrentDictionary<(string Name, int Owner), string> OwnedNames = new();
    private static readonly ConcurrentDictionary<string, string> IndirectNames = new();

    private static readonly string[][] TypeNames = Enum.GetValues<PlayStage>()
        .Select(stage => Enum.GetValues<SimCardType>().Select(type => $"{stage}:{type}").ToArray()).ToArray();

    /// <summary>A source's entry under its owner: "Name@id" (an enemy's or a teammate's power, a model bound to its owner's play).</summary>
    public static string Owned(string name, int owner) => OwnedNames.GetOrAdd((name, owner), nameOwner => nameOwner.Name + "@" + nameOwner.Owner);

    /// <summary>What a model (its owned key) binds to one card play (SimCardPlay.Serial): "Name@id#serial" (decision #267).</summary>
    public static string Bound(string owned, int cardPlay) => BoundNames.GetOrAdd((owned, cardPlay), ownedPlay => ownedPlay.Owned + "#" + ownedPlay.CardPlay);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Owned, int CardPlay), string> BoundNames = new();

    /// <summary>The play log's entry for a firing set off by a card event (the Indirect procs setting): "~" before its name.</summary>
    public static string Indirect(string key) => IndirectNames.GetOrAdd(key, plain => "~" + plain);

    private static readonly ConcurrentDictionary<string, string> UnknownFlashNames = new();

    /// <summary>
    /// The flash log's entry for a flash its code calls on a condition the reader doesn't read (FlashStep.Unknown): "?" before the source's
    /// entry. It may have flashed or not; only the play check asks, and treats it as not known.
    /// </summary>
    public static string UnknownFlash(string key) => UnknownFlashNames.GetOrAdd(key, plain => "?" + plain);

    /// <summary>The play log's entry for a source: "Name" for yours, "Name@id" for anyone else's (an enemy's is also under "Name").</summary>
    public static string Logged(string name, int? owner) => owner is { } id && id != Who.You ? Owned(name, id) : name;

    /// <summary>
    /// A branch's payouts' entry (SimState.Payouts) for a player no turn's end comes to (decision #487: the fight over as the players' turn would end, or
    /// that player out of it): "!turn end" for you, "!turn end@id" for a teammate. A payout of the turn's end is neither given up nor set up there.
    /// </summary>
    public static string NoTurnEnd(int player) => Logged(NoTurnEndName, player);

    private const string NoTurnEndName = "!turn end";

    private static readonly ConcurrentDictionary<string, string> NotAtStakeNames = new();

    /// <summary>
    /// A branch's payouts' entry (SimState.Payouts) for a payout of the turn's end whose hook was asked once the fight was over (decision #487: Hailstorm's
    /// damage took the last enemy's last HP before Orichalcum's block, a CreatureCmd.GainBlock that returns at its start then): "!" before its key. It's
    /// neither given up nor set up there.
    /// </summary>
    public static string NotAtStake(string key) => NotAtStakeNames.GetOrAdd(key, plain => "!" + plain);

    private static readonly ConcurrentDictionary<string, string> GrownClassNames = new();
    private static readonly ConcurrentDictionary<int, string> GrownCardNames = new();

    /// <summary>
    /// What the plays of a simulation added to a card's own numbers (decision #609: SimCard.Grows), in its owner's fields: "Grown:Name" for every card
    /// of its class (Claw), "Grown#id" for the one card in your hand (Rampage); null for one that's neither (a card from a pile growing only itself).
    /// </summary>
    public static string? Grown(SimCard card) =>
        card.GrowsEveryCopy ? GrownClassNames.GetOrAdd(card.Name, name => "Grown:" + name)
        : card.HandId != 0 ? GrownCardNames.GetOrAdd(card.HandId, id => "Grown#" + id)
        : null;

    private static readonly ConcurrentDictionary<(string Power, int Player), string> AimedNames = new();

    /// <summary>
    /// A holder's copy of a power aimed at a player (decision #321: SimEngine.AimedAmount), in the holder's fields: "Aim:Name>id", its amount the copy's.
    /// </summary>
    public static string Aimed(string power, int player) => AimedNames.GetOrAdd((power, player), powerPlayer => AimedPrefix + powerPlayer.Power + ">" + powerPlayer.Player);

    /// <summary>What every aimed copy's name (Aimed) starts with.</summary>
    public const string AimedPrefix = "Aim:";

    private static readonly ConcurrentDictionary<(string Model, string Data, int Creature), string> PerCreatureNames = new();

    /// <summary>
    /// An entry of a hand-written model's own data kept by creature (SimModel.OwnData, decision #326: Possess Strength's stolen Strength
    /// from each player), in its holder's fields: "Name.data>id", its amount the entry's.
    /// </summary>
    public static string PerCreature(string model, string data, int creature) =>
        PerCreatureNames.GetOrAdd((model, data, creature), key => key.Model + "." + key.Data + ">" + key.Creature);

    /// <summary>
    /// The card types a loop of a model's code can afflict its owner's cards of (decision #475: SimEngine.AfflictCards), each a mark of its own: every
    /// one, None among them, which a loop over every card marks alone (decision #478: a card of a type the simulator doesn't name, a Quest).
    /// </summary>
    public static readonly IReadOnlyList<SimCardType> AfflictableTypes = Enum.GetValues<SimCardType>();

    private static readonly string[] AfflictedNames = Enum.GetValues<SimCardType>().Select(type => "Afflicted:" + type).ToArray();

    /// <summary>
    /// The affliction a loop of a model's code gave every card of a type a player had with none (decision #475: SimEngine.AfflictCards), in the player's
    /// fields: "Afflicted:Skill", its amount the SimAffliction.
    /// </summary>
    public static string CardsAfflicted(SimCardType type) => AfflictedNames[(int)type];

    private static readonly string[] ClearedNames = Enum.GetValues<SimAffliction>().Select(affliction => "Cleared:" + affliction).ToArray();

    /// <summary>An affliction a loop of a model's code took off every card of a player's (SimEngine.ClearAfflictions), in the player's fields: "Cleared:Smog", 1.</summary>
    public static string AfflictionCleared(SimAffliction affliction) => ClearedNames[(int)affliction];

    /// <summary>The count of a collection of a hand-written model's own data (SimModel.OwnData, decision #328: Dampen's downgraded cards): "Name.data.Count".</summary>
    public static string OwnDataCount(string model, string data) => model + "." + data + ".Count";

    /// <summary>
    /// An entry of a hand-written model's own data kept by card, for a card in its holder's hand (SimModel.OwnData, decision #723: Dampen's downgraded
    /// cards, each by its hand id, SimCard.HandId): "Name.data#id", its amount the entry's. Not cached: hand ids change with every card object.
    /// </summary>
    public static string PerHandCard(string model, string data, int handId) =>
        model + "." + data + "#" + handId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every play of the turn at this stage: "Started", "Finished".</summary>
    public static string Plays(PlayStage stage) => stage == PlayStage.Started ? "Started" : "Finished";

    /// <summary>The turn's plays of one card type: "Started:Attack", "Finished:Skill".</summary>
    public static string Plays(PlayStage stage, SimCardType type) => TypeNames[(int)stage][(int)type];

    private static readonly string[][] TagNames = Enum.GetValues<PlayStage>()
        .Select(stage => Enum.GetValues<SimCardTag>().Select(tag => $"{stage}#{tag}").ToArray()).ToArray();

    /// <summary>The turn's plays of cards with this tag: "Finished#Shiv", "Started#Wah".</summary>
    public static string Plays(PlayStage stage, SimCardTag tag) => TagNames[(int)stage][(int)tag];

    /// <summary>Block a play gave its player from evoking orbs (Frost's: the log's amount), for the play audit's block check.</summary>
    public const string OrbEvokeBlock = "OrbEvokeBlock";

    /// <summary>Damage a play's orb evokes dealt the enemies (block and HP: the log's amount), for the play audit's damage with no card.</summary>
    public const string OrbEvokeDamage = "OrbEvokeDamage";

    /// <summary>Orbs channeled during a play (OrbChanneledEntry, every player's), for the play audit's channel count.</summary>
    public const string PlayOrbChanneled = "OrbChanneled";

    /// <summary>
    /// A card given to a hand (made into it, or moved there from a pile: not drawn) that a full hand turned away to its owner's discard pile instead
    /// (CardPileCmd.Add's isFullHandAdd, CardPile.MaxCardsInHand: decision #584), once per card, under the hand's owner (SimKeys.Logged): the crossed
    /// potion tag's count (PotionTabs.HandFull).
    /// </summary>
    public const string TurnedAwayFromHand = "hand:turned-away";

    /// <summary>
    /// Of the cards TurnedAwayFromHand counts, one a pick you may skip made (decision #408: Colorless Potion's card, CardSelectCmd.FromChooseACardScreen
    /// with canSkip), once per card, under the hand's owner: skipped, the game makes no card, so none is turned away (the potion check's outcome where you
    /// skip: PotionTabs.HandFull, HandFullOutcome.AllowsSkipped).
    /// </summary>
    public const string TurnedAwayIfTaken = "hand:turned-away-if-taken";

    /// <summary>
    /// Some card given to a hand joined it (made into it, or moved there from a pile: not drawn), once in a log whatever the number (a flag: decision #584),
    /// under the hand's owner: with TurnedAwayFromHand, whether some of the cards fit and some didn't.
    /// </summary>
    public const string JoinedHand = "hand:joined";

    /// <summary>Each event's key by its number (CardEvent's numbers have gaps: a number no event has is null).</summary>
    private static readonly string?[] EventNames = Enumerable.Range(0, CardEventCounts.Size)
        .Select(number => Enum.IsDefined(typeof(CardEvent), number) ? "event:" + (CardEvent)number : null).ToArray();

    /// <summary>
    /// A card event of the play's own player, in the play log (decision #189): over every play of a replay and what follows it, the least and
    /// the most over its outcomes (SimOutcome.PlayFiredEvery, PlayFiredAny), for the play check's counts: "event:Exhausted".
    /// </summary>
    public static string PlayEvent(CardEvent cardEvent) => EventNames[(int)cardEvent]!;

    /// <summary>
    /// What a play about to start is the first of this turn among its player's plays, from their turn counts before it (SimCardPlay.FirstThisTurn):
    /// the first play at all (bit 0), the first of its type (bit 1 + its SimCardType), the first with each of its tags (bit 8 + its SimCardTag), and
    /// each melody it gains (FirstOfMelody, decision #759). The game's log answers it by the play itself (MelodyCmd.IsFirstPlayOfMelody, and
    /// IsFirstPlayThisTurn until v0.115.0: the first such entry is this play), so a play started inside
    /// this one (Lost Lute's auto-play in its AfterCardPlayed) doesn't change it, as a count after it would.
    /// </summary>
    public static int FirstThisTurn(NamedCounts turnBefore, SimCard card)
    {
        var bits = turnBefore[Plays(PlayStage.Started)] == 0 ? 1 : 0;
        if (card.Type != SimCardType.None && turnBefore[Plays(PlayStage.Started, card.Type)] == 0) bits |= FirstOfType(card.Type);
        foreach (var tag in card.Tags)
        {
            if (turnBefore[Plays(PlayStage.Started, tag)] == 0) bits |= FirstWithTag(tag);
            if (IsMelody(tag) && !HoldsMelody(turnBefore, tag)) bits |= FirstOfMelody(tag);
        }
        return bits;
    }

    /// <summary>
    /// The bit of FirstThisTurn for a play that gains its player a melody (MelodyCmd.IsFirstPlayOfMelody, v0.115.0: a play with the tag and no play of
    /// theirs with it since their last Lose All Melodies this turn, decision #759).
    /// </summary>
    public static int FirstOfMelody(SimCardTag tag) => 1 << (17 + (int)tag);

    /// <summary>The melody tags (MelodyCmd.IsMelodyTag: Wah, Cho, Ki).</summary>
    public static bool IsMelody(SimCardTag tag) => tag is SimCardTag.Wah or SimCardTag.Cho or SimCardTag.Ki;

    /// <summary>
    /// A player's plays started this turn with a melody's tag as they last lost all their melodies (their turn count of those plays then), in their turn
    /// counts: the melody is held while more have started since (decision #759).
    /// </summary>
    public static string MelodyLostAt(SimCardTag tag) => MelodyLostAtKeys[(int)tag];

    private static readonly string[] MelodyLostAtKeys = Enum.GetValues<SimCardTag>().Select(tag => "melody:lost-at:" + tag).ToArray();

    /// <summary>
    /// The player holds the melody (MelodyCmd.HasMelody, v0.115.0: a play of theirs with its tag started this turn since they last lost all their melodies).
    /// </summary>
    public static bool HoldsMelody(NamedCounts turn, SimCardTag tag) => turn[Plays(PlayStage.Started, tag)] > turn[MelodyLostAt(tag)];

    /// <summary>The melodies the player holds (MelodyCmd.MelodyCount: Wah, Cho and Ki, each once).</summary>
    public static int MelodyCount(NamedCounts turn) =>
        (HoldsMelody(turn, SimCardTag.Wah) ? 1 : 0) + (HoldsMelody(turn, SimCardTag.Cho) ? 1 : 0) + (HoldsMelody(turn, SimCardTag.Ki) ? 1 : 0);

    /// <summary>
    /// A player's turn counts once they lose all their melodies (MelodyCmd.LoseAll: Steady Cadence's, a MelodiesLostEntry in the fight's log): each
    /// melody's plays so far set as where it was lost, and one more time they lost them (MelodiesLost).
    /// </summary>
    public static NamedCounts LoseMelodies(NamedCounts turn)
    {
        foreach (var tag in Melodies)
            turn = turn.Add(MelodyLostAt(tag), delta: turn[Plays(PlayStage.Started, tag)] - turn[MelodyLostAt(tag)]);
        return turn.Add(MelodiesLost, delta: 1);
    }

    /// <summary>
    /// The times a player lost all their melodies this turn (their MelodiesLostEntry entries this turn), in their turn counts: what names a completion of
    /// the three melodies (MelodyCmd.AllMelodiesCompletion, v0.115.0: decision #763).
    /// </summary>
    public const string MelodiesLost = "melody:lost";

    /// <summary>
    /// Which completion of the three melodies a player is in now (MelodyCmd.AllMelodiesCompletion(player), v0.115.0: decision #763): the times they lost all
    /// their melodies this turn, while they hold all three; null while they don't. Melodies only build up between two losses, so they complete at most once
    /// in each stretch, and that number names the completion.
    /// </summary>
    public static int? MelodyCompletion(NamedCounts turn) => MelodyCount(turn) == Melodies.Count ? turn[MelodiesLost] : null;

    /// <summary>
    /// Which completion of the three melodies a play about to start is in (MelodyCmd.AllMelodiesCompletion(cardPlay), v0.115.0: decision #763), from its
    /// player's turn counts before it: the melodies they hold and the card's own melody tags make all three, its number the times they lost all their
    /// melodies this turn before it; null otherwise. Read as of the play's start, as the game walks its log up to the play's own entry, so a play started
    /// inside it (Lost Lute's) or a Lose All Melodies after it doesn't change the answer for it.
    /// </summary>
    public static int? MelodyCompletion(NamedCounts turnBefore, SimCard card)
    {
        foreach (var tag in Melodies)
            if (!HoldsMelody(turnBefore, tag) && !card.Is(tag)) return null;
        return turnBefore[MelodiesLost];
    }

    /// <summary>The melody tags, in the game's order.</summary>
    public static readonly IReadOnlyList<SimCardTag> Melodies = new[] { SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki };

    /// <summary>The bit of FirstThisTurn for the first play of a type.</summary>
    public static int FirstOfType(SimCardType type) => 1 << (1 + (int)type);

    /// <summary>The bit of FirstThisTurn for the first play with a tag.</summary>
    public static int FirstWithTag(SimCardTag tag) => 1 << (8 + (int)tag);

    /// <summary>A player's turn counts with one more play at this stage: in all, of its type, and of each of its tags.</summary>
    public static NamedCounts CountPlay(NamedCounts turn, PlayStage stage, SimCardType type, IEnumerable<SimCardTag> tags)
    {
        var counts = turn.Add(Plays(stage), delta: 1).Add(Plays(stage, type), delta: 1);
        foreach (var tag in tags) counts = counts.Add(Plays(stage, tag), delta: 1);
        return counts;
    }

    private static readonly ConcurrentDictionary<string, string> ReturnedNames = new();

    /// <summary>What the play log has for a copy of a card that came back to its owner's hand by its own hook (SimEngine.CopyToHand): "return:Name", its return tab's key.</summary>
    public static string Returned(string card) => ReturnedNames.GetOrAdd(card, name => ReturnedPrefix + name);

    /// <summary>What every return's entry in the play log (Returned) starts with.</summary>
    public const string ReturnedPrefix = "return:";

    private static readonly string[][] ReturnPassNames = Enum.GetValues<HookName>()
        .Select(hook => Enum.GetValues<SimCopyPile>().Select(pile => $"returned:{hook}:{pile}").ToArray()).ToArray();

    /// <summary>
    /// Where a hook's pass keeps the copies it brought back to their owner's hand from one pile whose order isn't known (SimState.PlayTests: the copy's
    /// key's hash, -1 for copies that differ), for which of them a full hand left out (decision #550: SimEngine.CopyToHand); gone as the pass ends
    /// (decision #552: SimEngine.ReturnPassOver), so the hook's next pass in the play starts with none.
    /// </summary>
    public static string ReturnPass(HookName hook, SimCopyPile pile) => ReturnPassNames[(int)hook][(int)pile];
}

/// <summary>
/// Something raised where hooks can't branch (inside a hit or a death), waiting for that to be over (SimState.Pending): told in the order raised,
/// each with what it sets off before the next (SimEngine.DrainPending, decision #835), as the game tells each as it's raised.
/// </summary>
public abstract record PendingRaised;

/// <summary>A card event raised inside a hit or a death, run once it's over (SimEngine.Raise, DrainPending).</summary>
/// <param name="Source">The model that raised it, when its tab counts what it gives (a draw or energy tab: decision #132).</param>
public sealed record PendingEvent(CardEvent Event, int Player, string? Source, int Count) : PendingRaised
{
    /// <summary>The amount each event carries for the game's log (a stars gain's stars: CardEventAction.Amount, decision #673); null: none, or not known.</summary>
    public int? Amount { get; init; }
}

/// <summary>A power that landed where hooks can't branch (inside a hit or a death), its AfterPowerApplied listeners told once that's over.</summary>
public sealed record PendingPower(PowerId Power, int Amount, int Applier, int Target, bool Debuff) : PendingRaised;

/// <summary>
/// A card made into a player's draw pile (CardPileCmd.AddGeneratedCardToCombat, CardPilePosition.Random): whose pile, the card's class, its creator
/// (Who.None: none, a null in the game's code) and the card Hook.AfterCardGeneratedForCombat hears (null: no hook told, as before a read model made it).
/// </summary>
public sealed record PendingMade(int Player, string Card, int Creator, SimCard? Made) : PendingRaised;

/// <summary>
/// A creature an enemy's death adds, waiting for the hit to be over (SimEngine.Spawn): the enemy that died, the class whose AfterDeath adds it, and
/// which of that class's creatures it is (SimEnemy.Spawns, in the order its code adds them): the <paramref name="Ordinal"/>th of those its add at
/// <paramref name="At"/> adds (its code offset: decision #345), or of all its source's when null (a hand-written model's).
/// </summary>
public sealed record PendingSpawn(int Dead, PowerId Source, int Ordinal, int? At = null) : PendingRaised
{
    /// <summary>The creature it is, of the dead enemy's spawns: its source's at its add (a spawn read with no add matches any), the Ordinal-th.</summary>
    public SimSpawn? Of(SimEnemy? dead) =>
        dead?.Spawns?.Where(spawn => spawn.Source == Source && (At == null || spawn.At == null || spawn.At == At)).ElementAtOrDefault(Ordinal);
}

/// <summary>
/// The rest of a pass of enemies' deaths, after one that adds creatures (SimEngine.AllyDeaths): told once those have joined, as the game tells each
/// death of a kill whole before the next (decision #835). <paramref name="MainDied"/>: a main enemy's death told before it stopped, whose Minions'
/// deaths the pass still checks.
/// </summary>
public sealed record PendingDeaths(bool MainDied) : PendingRaised;

/// <summary>How many of each card event the current play has caused for its player (Unceasing Top: nothing drawn or created). Immutable.</summary>
public sealed class CardEventCounts
{
    /// <summary>One past the largest event number (CardEvent keeps its numbers, with gaps).</summary>
    internal static readonly int Size = Enum.GetValues<CardEvent>().Max(cardEvent => (int)cardEvent) + 1;

    public static readonly CardEventCounts None = new(new int[Size]);

    private readonly int[] _counts;

    private CardEventCounts(int[] counts) => _counts = counts;

    public int this[CardEvent cardEvent] => _counts[(int)cardEvent];

    public CardEventCounts Add(CardEvent cardEvent, int count = 1)
    {
        var counts = (int[])_counts.Clone();
        counts[(int)cardEvent] += count;
        return new CardEventCounts(counts);
    }
}
